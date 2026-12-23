using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace WinTweaker.Services;

internal sealed record WindowsApp(string Title, string Package, string StoreId)
{
    public string Family => Package + "_8wekyb3d8bbwe";
}

internal static class WindowsAppsService
{
    internal static IEnumerable<WindowsApp> Entries => Catalog;
    private static readonly WindowsApp[] Catalog =
    [
        new("Блокнот", "Microsoft.WindowsNotepad", "9MSMLRH6LZF3"),
        new("Диктофон", "Microsoft.WindowsSoundRecorder", "9WZDNCRFHWKN"),
        new("Калькулятор", "Microsoft.WindowsCalculator", "9WZDNCRFHVN5"),
        new("Камера", "Microsoft.WindowsCamera", "9WZDNCRFJBBG"),
        new("Пасьянсы Microsoft", "Microsoft.MicrosoftSolitaireCollection", "9WZDNCRFHWD2"),
        new("Погода", "Microsoft.BingWeather", "9WZDNCRFJ3Q2"),
        new("Фотографии", "Microsoft.Windows.Photos", "9WZDNCRFJBH4"),
        new("Часы", "Microsoft.WindowsAlarms", "9WZDNCRFJ3PR")
    ];

    internal static async Task<InventoryRow[]> PackagesAsync(CancellationToken token)
    {
        const string script = """
            $rows = foreach ($p in Get-AppxPackage) {
                [PSCustomObject]@{
                    Name=[string]$p.Name; Version=[string]$p.Version; Publisher=[string]$p.Publisher
                    FullName=[string]$p.PackageFullName; Status=[string]$p.Status
                    Path=[string]$p.InstallLocation; Framework=[bool]$p.IsFramework
                }
            }
            ConvertTo-Json -InputObject @($rows) -Compress
            """;
        var output = await InventoryQuery.ReadAsync(script, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<InventoryPackage[]>(output) ?? [];
    }

    // Logical uncompressed payload from the block map. No directory walk or disk allocation estimate.
    internal static long? BlockMapBytes(Stream input)
    {
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8 * 1024 * 1024
        });
        long? total = null;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "File" || reader.Depth != 1) continue;
            if (!long.TryParse(reader.GetAttribute("Size"), out var size) || size < 0) return null;
            total = checked((total ?? 0L) + size);
        }
        return total;
    }

    internal static string PackageSize(string path)
    {
        try
        {
            if (Path.IsPathFullyQualified(path) && !path.StartsWith('\\') &&
                new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Fixed)
            {
                using var stream = File.OpenRead(Path.Combine(path, "AppxBlockMap.xml"));
                if (BlockMapBytes(stream) is long bytes) return L.F($"{bytes:N0} байт (без сжатия, по карте пакета)");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or OverflowException
                                   or ArgumentException or NotSupportedException) { }
        return L.T("нет данных");
    }

    internal static async Task<IReadOnlyList<WindowsAppRow>> ListAsync(CancellationToken token = default)
    {
        var output = await InventoryQuery.ReadAsync(
            "ConvertTo-Json -InputObject @(Get-AppxPackage -PackageTypeFilter Main | Select-Object -ExpandProperty PackageFamilyName) -Compress", token);
        var installed = (JsonSerializer.Deserialize<string[]>(output) ?? [])
                              .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Catalog.Select(app => new WindowsAppRow(app, installed.Contains(app.Family))).ToArray();
    }

    internal static async Task ChangeAsync(WindowsApp app, bool install)
    {
        if (!Catalog.Contains(app)) throw new ArgumentException(L.T("Неизвестное приложение."));
        const string lookup = "Get-AppxPackage -Name $env:WT_PACKAGE | Where-Object PackageFamilyName -eq $env:WT_FAMILY";
        string action = install
            ? $"if (!({lookup})) {{ Add-AppxPackage -RegisterByFamilyName -MainPackage $env:WT_FAMILY }}"
            : $"{lookup} | Remove-AppxPackage";
        await RunAsync(action, app);
    }

    private static async Task<string> RunAsync(string command, WindowsApp? app = null)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-Command",
            "$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); " + command })
            start.ArgumentList.Add(arg);
        if (app != null)
        {
            start.Environment["WT_PACKAGE"] = app.Package;
            start.Environment["WT_FAMILY"] = app.Family;
        }
        using var process = Process.Start(start) ?? throw new InvalidOperationException(L.T("Не удалось запустить Windows PowerShell."));
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await Task.WhenAll(output, error, process.WaitForExitAsync());
        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error.Result)
                ? L.F($"Windows PowerShell завершился с кодом {process.ExitCode}.") : error.Result.Trim());
        return output.Result;
    }
}

internal sealed record WindowsAppRow(WindowsApp App, bool Installed)
{
    public string Title => L.T(App.Title);
    public string Status => Installed ? L.T("Установлено") : L.T("Отсутствует");
}

internal sealed record InventoryPackage(string Name, string Version, string Publisher, string FullName,
    string Status, string Path, bool Framework) : InventoryRow(Name, Path)
{
    public override string Details =>
        $"{Name}  ·  {Version}  ·  {(Framework ? L.T("Платформа") : L.T("Пакет"))}  ·  {Status}\n" +
        L.F($"{FullName}\nИздатель · {Publisher}\n{(Path.Length > 0 ? Path : L.T("Путь недоступен"))}");

    public override bool Accept(int filter) => filter switch
    {
        0 => true, 1 => !Framework, 2 => Framework, 3 => Status != "Ok" && Status != "OK", _ => false
    };
}
