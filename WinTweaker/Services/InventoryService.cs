using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace WinTweaker.Services;

internal enum InventoryKind { Processes, Services, Packages }

internal abstract record InventoryRow(string Name, string Path)
{
    public abstract string Details { get; }
    public abstract bool Accept(int filter);

    internal bool Matches(string query, int filter) =>
        Accept(filter) && (query.Length == 0 || Details.Contains(query, StringComparison.CurrentCultureIgnoreCase));
}

internal sealed record InventoryProcess(string Name, int Pid, double? Cpu, double? Memory,
    string Path, DateTime? Start, int? Threads, string Owner = "—", long Created = 0, bool CanEnd = false) : InventoryRow(Name, Path)
{
    public string Status => Created > 0 ? L.T("Выполняется") : L.T("Неизвестно");

    public bool MatchesMemory(int index) => index switch
    {
        0 => true, 1 => Memory >= 100, 2 => Memory >= 500, 3 => Memory >= 1024, 4 => Memory < 100,
        _ => false
    };

    public override string Details =>
        $"{Name}  ·  PID {Pid}  ·  CPU {Cpu?.ToString("N1") ?? "—"} %  ·  RAM {Memory?.ToString("N1") ?? "—"} {L.T("МиБ")}\n" +
        $"{Status} · {Owner}    {L.T("Запуск")} · {Start?.ToString("g") ?? "—"}    {L.T("Потоки")} · {Threads?.ToString() ?? "—"}\n{Path}";
    public override bool Accept(int filter) => filter == 0 || (filter == 1) == (Path != "—");
}

internal sealed record InventoryServiceRow(string Name, string DisplayName, string State,
    string StartMode, string Description, string Dependencies, string Path) : InventoryRow(Name, Path)
{
    public string Status => L.T(State switch
    {
        "Running" => "Работает", "Stopped" => "Остановлена", "Paused" => "Приостановлена",
        _ => State
    });

    public string Startup => L.T(StartMode switch
    {
        "Auto" => "Автоматически", "Manual" => "Вручную", "Disabled" => "Отключена",
        _ => StartMode
    });

    public override string Details =>
        $"{DisplayName} ({Name})  ·  {Status} ({State})  ·  {Startup} ({StartMode})\n{Description}\n{L.T("Зависимости")} · {Dependencies}\n{Path}";

    public override bool Accept(int filter) => filter switch
    {
        0 => true, 1 => State == "Running", 2 => State == "Stopped", 3 => StartMode == "Disabled", _ => false
    };
}

internal static class InventoryService
{
    internal static async Task<InventoryRow[]> ReadAsync(InventoryKind kind, CancellationToken token) =>
        kind switch
        {
            InventoryKind.Processes => await ProcessesAsync(token),
            InventoryKind.Services => await ServicesAsync(token),
            InventoryKind.Packages => await WindowsAppsService.PackagesAsync(token),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

    internal static T Safe<T>(Func<T> getter, T fallback)
    {
        try { return getter(); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException
                                   or UnauthorizedAccessException or ArgumentException or IOException or System.Security.SecurityException)
        {
            return fallback;
        }
    }

    internal static double? CpuSample(double? first, double? second, double elapsed, int processors)
    {
        if (!first.HasValue || !second.HasValue || second < first || elapsed <= 0 || processors < 1)
            return null;
        return Math.Clamp(100 * (second.Value - first.Value) / elapsed / processors, 0, 100);
    }

    internal static async Task<InventoryProcess[]> ProcessesAsync(CancellationToken token, InventoryProcess[]? previous = null)
    {
        token.ThrowIfCancellationRequested();
        // Short samples. ProcessInspection separately binds actions to the exact creation timestamp.
        var paths = previous?.Where(p => p.Created > 0 && p.Path != "—").ToDictionary(p => (p.Pid, p.Created), p => p.Path);
        var processes = Process.GetProcesses();
        var samples = new List<(Process Process, long Created, long At, double? Time)>(processes.Length);
        var rows = new List<InventoryProcess>(processes.Length);
        try
        {
            foreach (var p in processes)
            {
                token.ThrowIfCancellationRequested();
                if (p.Id == 0) continue; // Idle is not a user workload.
                var sample = ProcessInspection.Sample(p.Id);
                samples.Add((p, sample.Created, Stopwatch.GetTimestamp(), sample.Seconds));
            }
            await Task.Delay(450, token).ConfigureAwait(false);
            foreach (var (p, created, at, initial) in samples)
            {
                token.ThrowIfCancellationRequested();
                var row = ProcessInspection.Inspect(p, created, initial, at, paths?.GetValueOrDefault((p.Id, created)));
                if (row != null) rows.Add(row);
            }
            return rows.OrderBy(x => x.Name).ThenBy(x => x.Pid).ToArray();
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    private static async Task<InventoryRow[]> ServicesAsync(CancellationToken token)
    {
        const string script = """
            $rows = foreach ($s in Get-CimInstance -ClassName Win32_Service -Property Name,DisplayName,Description,State,StartMode,PathName) {
                $dependencies = $null
                $key = $null
                try {
                    $key = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SYSTEM\CurrentControlSet\Services\' + $s.Name)
                    if ($key) {
                        $dependencies = @($key.GetValue('DependOnService')) + @($key.GetValue('DependOnGroup'))
                        $dependencies = ($dependencies | Where-Object { $_ }) -join ', '
                    }
                } catch { } finally { if ($key) { $key.Dispose() } }
                $binary = $null
                if ($s.PathName -match '^\s*"([^"]+)"') { $binary = $Matches[1] }
                elseif ($s.PathName -match '^\s*(.+?\.exe)(?:\s|$)') { $binary = $Matches[1] }
                [PSCustomObject]@{
                    Name=$s.Name; DisplayName=$s.DisplayName; Description=$s.Description
                    State=$s.State; StartMode=$s.StartMode; Path=$binary; Dependencies=$dependencies
                }
            }
            ConvertTo-Json -InputObject @($rows) -Compress
            """;
        return ParseServices(await InventoryQuery.ReadAsync(script, token).ConfigureAwait(false));
    }

    internal static InventoryRow[] ParseServices(string json)
    {
        using var document = JsonDocument.Parse(json);
        var result = new List<InventoryRow>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            string Field(string field) => item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()! : "—";
            if (Field("Name") == "—") continue;
            result.Add(new InventoryServiceRow(Field("Name"), Field("DisplayName"), Field("State"),
                Field("StartMode"), Field("Description"), Field("Dependencies"), Field("Path")));
        }
        if (result.Count == 0) throw new InvalidDataException(L.T("Сведения о службах недоступны."));
        return result.ToArray();
    }

    private static string LocalFile(InventoryProcess process)
    {
        string path = process.Path;
        if (!Path.IsPathFullyQualified(path) || path.StartsWith('\\') || path.Contains('"') ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed || !File.Exists(path))
            throw new FileNotFoundException(L.T("Локальный файл недоступен. Обновите список."));
        return path;
    }

    internal static void OpenLocation(InventoryProcess process)
    {
        var path = LocalFile(process);
        using var explorer = Process.Start(new ProcessStartInfo(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
            { UseShellExecute = false, Arguments = $"/select,\"{path}\"" });
    }

    internal static string FileDetails(InventoryProcess process)
    {
        var path = LocalFile(process);
        var file = new FileInfo(path);
        var info = FileVersionInfo.GetVersionInfo(path);
        return $"{file.FullName}\n\n{L.T("Описание")} · {info.FileDescription ?? "—"}\n" +
            $"{L.T("Версия")} · {info.FileVersion ?? "—"}\n{L.T("Издатель в метаданных")} · {info.CompanyName ?? "—"}\n" +
            $"{L.T("Размер")} · {file.Length:N0} {L.T("байт")}\n{L.T("Изменён")} · {file.LastWriteTime:g}\n\n{L.T("Цифровая подпись не проверялась.")}";
    }
}