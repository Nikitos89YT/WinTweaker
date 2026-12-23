using Microsoft.Win32;
using System.IO;
using System.Security;

namespace WinTweaker.Services;

internal enum PolicyState { Missing, Disabled, Restricted, Detected, Unknown, Denied, Unsupported, Error }

internal sealed record PolicyReading(RegistryValueKind? Kind = null, int? Flag = null, string[]? Items = null,
    int Denied = 0, int Failed = 0);

internal sealed record PolicyFinding(UserRestriction Rule, PolicyScope Scope, PolicyState State, string Detail,
    int? Flag = null, bool Conflict = false)
{
    internal bool Uncertain => State is PolicyState.Unknown or PolicyState.Denied or PolicyState.Unsupported or PolicyState.Error;
    internal bool Attention => Conflict || Uncertain || State is PolicyState.Restricted or PolicyState.Detected;
    internal string Location => $@"{Scope}\{Rule.Path} · {Rule.ValueName}";
}

internal static class PolicyDiagnostics
{
    internal static List<PolicyFinding> Scan(CancellationToken token,
        Func<UserRestriction, PolicyScope, CancellationToken, PolicyReading>? read = null)
    {
        read ??= Read;
        var rows = new List<PolicyFinding>();
        foreach (var rule in UserRestriction.All)
        {
            int start = rows.Count;
            foreach (var scope in new[] { PolicyScope.HKCU, PolicyScope.HKLM })
            {
                token.ThrowIfCancellationRequested();
                if (!rule.Scope.HasFlag(scope)) continue;
                try
                {
                    rows.Add(Interpret(rule, scope, read(rule, scope, token)));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    var state = ex switch
                    {
                        UnauthorizedAccessException or SecurityException => PolicyState.Denied,
                        NotSupportedException => PolicyState.Unsupported,
                        _ => PolicyState.Error
                    };
                    rows.Add(new(rule, scope, state, ex.Message));
                }
            }
            if (rows.Count == start + 2 && rows[start].Flag.HasValue && rows[start+1].Flag.HasValue &&
                (rows[start].Flag != rows[start+1].Flag ||
                 rule.Id == "F401" && rows[start].Flag == 1 && rows[start].Detail != rows[start+1].Detail))
            {
                for (int index = start; index < rows.Count; index++)
                    rows[index] = rows[index] with { Conflict = true };
            }
        }
        return rows;
    }

    private static PolicyFinding Interpret(UserRestriction rule, PolicyScope scope, PolicyReading reading)
    {
        string[] items = reading.Items ?? [];
        if (rule.Id == "F402")
        {
            string debuggerDetail = L.F($"Обнаружено записей Debugger — {items.Length}. Команды не считываются.\n") + string.Join("\n", items);
            if (reading.Denied > 0 || reading.Failed > 0)
                return new(rule, scope, reading.Denied > 0 ? PolicyState.Denied : PolicyState.Error,
                    L.F($"Проверка неполная. Нет доступа — {reading.Denied}, ошибок — {reading.Failed}.\n") + debuggerDetail);
            return items.Length == 0
                ? new(rule, scope, PolicyState.Missing, L.T("Параметр Debugger не найден."))
                : new(rule, scope, PolicyState.Detected, debuggerDetail);
        }

        string list = rule.Id == "F401"
            ? L.F($"\nЗаписей в списке — {items.Length}. Аргументы и нестандартные значения скрыты.\n") + string.Join("\n", items)
            : "";
        if (reading.Kind == null)
            return new(rule, scope, PolicyState.Missing, L.T("Значение отсутствует.") + list);
        if (reading.Kind != RegistryValueKind.DWord || reading.Flag is not int flag)
            return new(rule, scope, PolicyState.Unknown, L.F($"Ожидался DWORD, получен {reading.Kind}.") + list);

        string detail = $"DWORD = {flag}";
        if (flag == 0)
            return new(rule, scope, PolicyState.Disabled, detail + list, flag);
        if (rule.Id is "POL-07" or "POL-08" && flag is > 0 and <= 0x03ffffff)
        {
            var letters = Enumerable.Range(0, 26).Where(i => (flag & 1 << i) != 0).Select(i => $"{(char)('A' + i)}:");
            detail += L.T("\nДиски — ") + string.Join(", ", letters);
        }
        else if (flag != 1 && !(flag == 2 && rule.Id is "POL-02" or "POL-03"))
            return new(rule, scope, PolicyState.Unknown, detail + L.T(". Нестандартное значение.") + list, flag);
        if (rule.Id == "F401" && (items.Length == 0 || items.All(i => i == Hidden)))
            return new(rule, scope, PolicyState.Unknown, detail + L.T(". Нет подтверждённых имён приложений.") + list, flag);
        return new(rule, scope, PolicyState.Restricted, detail + list, flag);
    }

    private static string Hidden => L.T("[скрыто]");
    internal static string SafeImage(object? value) =>
        value is string { Length: > 4 and <= 255 } name && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '_' or '(' or ')')
            ? name : Hidden;

    internal static PolicyReading Read(UserRestriction rule, PolicyScope scope, CancellationToken token)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10))
            throw new PlatformNotSupportedException(L.T("Поддерживается чтение в Windows 10 и новее."));
        var hive = scope == PolicyScope.HKCU ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
        var view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32;
        using var root = RegistryKey.OpenBaseKey(hive, view);
        using var key = root.OpenSubKey(rule.Path, writable: false);
        if (key == null) return new();
        if (rule.Id == "F402") return Debuggers(key, token);

        string[]? items = null;
        if (rule.Id == "F401")
        {
            using var list = key.OpenSubKey(rule.ValueName, writable: false);
            if (list != null)
            {
                var names = new List<string>();
                foreach (var name in list.GetValueNames())
                {
                    token.ThrowIfCancellationRequested();
                    names.Add(list.GetValueKind(name) == RegistryValueKind.String
                        ? SafeImage(list.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)) : Hidden);
                }
                items = names.Order(StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }
        if (!Has(key, rule.ValueName)) return new(Items: items);
        var kind = key.GetValueKind(rule.ValueName);
        if (kind != RegistryValueKind.DWord) return new(kind, Items: items);
        if (key.GetValue(rule.ValueName) is not int flag) throw new IOException(L.T("Параметр изменился во время проверки."));
        return new(kind, flag, items);
    }

    private static bool Has(RegistryKey key, string name) =>
        key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase);

    private static PolicyReading Debuggers(RegistryKey root, CancellationToken token)
    {
        var names = new List<string>();
        int denied = 0, failed = 0;
        foreach (var image in root.GetSubKeyNames())
        {
            token.ThrowIfCancellationRequested();
            // Protected IFEO entries are common. Keep the other results, but never report a complete scan.
            try
            {
                using var entry = root.OpenSubKey(image, writable: false);
                if (entry == null) { failed++; continue; }
                if (Has(entry, "Debugger")) names.Add(SafeImage(image));
                foreach (var filter in entry.GetSubKeyNames())
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        using var child = entry.OpenSubKey(filter, writable: false);
                        if (child == null) { failed++; continue; }
                        if (Has(child, "Debugger")) names.Add(SafeImage(image) + L.T(" · фильтр"));
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException) { denied++; }
                    catch (IOException) { failed++; }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException) { denied++; }
            catch (IOException) { failed++; }
        }
        return new(Items: names.ToArray(), Denied: denied, Failed: failed);
    }
}
