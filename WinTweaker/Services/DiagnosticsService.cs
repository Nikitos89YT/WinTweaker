using Microsoft.Win32;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace WinTweaker.Services;

internal sealed record DiagnosticEntry(string Title, string Subtitle, string Details, int Group = 0)
{
    internal bool Matches(string query, int group) => (group == 0 || Group == group) &&
        (query.Length == 0 || Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
         Subtitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
         Details.Contains(query, StringComparison.OrdinalIgnoreCase));
}

internal sealed record DiagnosticResult(List<DiagnosticEntry> Rows, string Hint, int Incomplete = 0);

internal static class DiagnosticsService
{
    internal static async Task<DiagnosticResult> ReadAsync(string section, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return section switch
        {
            "Keys" => KeyMappings(),
            "Associations" => Associations(token),
            "Tasks" => await TaskLibrary.ReadAsync(token).ConfigureAwait(false),
            _ => throw new ArgumentOutOfRangeException(nameof(section))
        };
    }

    private const string Layout = @"SYSTEM\CurrentControlSet\Control\Keyboard Layout";

    private static DiagnosticResult KeyMappings()
    {
        using var key = Registry.LocalMachine.OpenSubKey(Layout);
        if (key == null) throw new IOException(L.T("Раздел Keyboard Layout недоступен."));
        return ParseMappings(key.GetValue("Scancode Map"));
    }

    internal static DiagnosticResult ParseMappings(object? raw)
    {
        if (raw == null) return new([], L.T("Значение Scancode Map отсутствует. Другие способы переназначения не проверяются."));
        if (raw is not byte[] bytes || bytes.Length < 16 || bytes.Length % 4 != 0 ||
            BinaryPrimitives.ReadUInt64LittleEndian(bytes) != 0 ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8)) != (bytes.Length - 12) / 4 ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(bytes.Length - 4)) != 0 ||
            bytes.Length > 16384)
            throw InvalidMap();

        var rows = new List<DiagnosticEntry>();
        for (int i = 12; i < bytes.Length - 4; i += 4)
        {
            ushort from = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i + 2));
            ushort to = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i));
            if (from == 0) throw InvalidMap();
            string title = $"{KeyName(from)} → {(to == 0 ? L.T("Отключена") : KeyName(to))}";
            string codes = $"0x{from:X4} → 0x{to:X4}";
            rows.Add(new(title, codes, $@"HKLM\{Layout}\Scancode Map", to == 0 ? 2 : 1));
        }
        return new(rows, L.T("Сохранённые сопоставления Windows. Активная раскладка может отличаться."));

        static InvalidDataException InvalidMap() => new(L.T("Неверный или неподдерживаемый формат Scancode Map."));
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetKeyNameText(int code, StringBuilder name, int capacity);

    private static string KeyName(ushort scan)
    {
        var name = new StringBuilder(128);
        int param = ((scan & 0xFF) << 16) | (scan >> 8 == 0xE0 ? 1 << 24 : 0);
        return (scan >> 8 is 0 or 0xE0) && GetKeyNameText(param, name, name.Capacity) > 0
            ? name.ToString() : $"0x{scan:X4}";
    }

    private static string Value(RegistryKey? key, string? name = null) =>
        (key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string)?.Trim() ?? "";

    // Read text from the registry without resolving shell handlers, following paths or executing commands.
    internal static string Executable(string command)
    {
        var match = Regex.Match(command, @"^\s*(?:""([^""\r\n]+?\.exe)""|(\S+?\.exe))(?:\s|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        if (!match.Success) return "";
        return Path.GetFileName(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value);
    }

    private static DiagnosticResult Associations(CancellationToken token)
    {
        using var classes = Registry.ClassesRoot;
        using var user = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts");
        var extensions = classes.GetSubKeyNames().Concat(user?.GetSubKeyNames() ?? [])
            .Where(s => s.StartsWith('.') && s.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase);
        var rows = new List<DiagnosticEntry>();
        int failed = 0;
        foreach (var ext in extensions)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var registered = classes.OpenSubKey(ext);
                using var choice = user?.OpenSubKey(ext + @"\UserChoice");
                using var additional = registered?.OpenSubKey("OpenWithProgids");
                var userId = Value(choice, "ProgId");
                var defaultId = Value(registered);
                var id = userId.Length > 0 ? userId : defaultId;
                using var type = id.Length is > 0 and <= 255 && !id.StartsWith('\\') ? classes.OpenSubKey(id) : null;
                using var app = type?.OpenSubKey("Application");
                using var open = type?.OpenSubKey(@"shell\open\command");
                var program = Value(app, "ApplicationName");
                if (program.Length == 0 || program.StartsWith('@')) program = Executable(Value(open));
                string Line(string name, string value) => $"{L.T(name)} · {(value.Length > 0 ? value : "—")}";
                string summary = string.Join("  ·  ", new[] { id, program }.Where(x => x.Length != 0));
                var details = string.Join("\n", Line("Приложение", program), Line("Тип файла", Value(type)),
                    Line("Выбор пользователя", userId), Line("Зарегистрированный тип", defaultId),
                    Line("Другие типы", string.Join(", ", additional?.GetValueNames() ?? [])),
                    Line("MIME", Value(registered, "Content Type")));
                rows.Add(new(ext, summary.Length == 0 ? "—" : summary, details, userId.Length > 0 ? 1 : id.Length > 0 ? 2 : 3));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                failed++;
                rows.Add(new(ext, "—", L.T("Сведения недоступны."), 4));
            }
        }
        return new(rows, L.T("Данные реестра. Фактическое приложение может отличаться. Команды не запускаются."), failed);
    }
}
