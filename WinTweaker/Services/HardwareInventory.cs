using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using Microsoft.Win32;

namespace WinTweaker.Services;

internal sealed record HardwareRow(Dictionary<string, object?> Values)
{
    internal static readonly HardwareRow Empty = new([]);
    internal string? Get(string key)
    {
        string? value = Values.GetValueOrDefault(key)?.ToString()?.Trim(' ', '\0');
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
    internal string Text(string key) => Get(key) ?? "—";
    internal ulong? Number(string key) => ulong.TryParse(Get(key), out ulong n) ? n : null;
    internal string Positive(string key, string unit = "") => Number(key) is > 0 and < uint.MaxValue
        ? Text(key) + unit : "—";
    internal string Flag(string key) => Values.GetValueOrDefault(key) switch
    {
        true => L.T("да"), false => L.T("нет"), _ => "—"
    };
}

internal sealed record HardwareTable(List<HardwareRow> Rows, string? Error = null)
{
    internal HardwareRow First => Rows.FirstOrDefault() ?? HardwareRow.Empty;
    internal string Missing => Error ?? L.T("Нет данных");
}

internal sealed record HardwareLine(string Label, string Value, string? Share = null);
internal sealed record HardwareSection(string Title, List<HardwareLine> Lines);
internal sealed record HardwareSummary(HardwareTable Processors, HardwareTable Adapters,
    HardwareTable Computer, HardwareTable Windows, HardwareTable Board)
{
    internal string Cpu => Processors.First.Get("Name") ?? Processors.Missing;
    internal string Gpu => SystemInfoService.GpuNames(Adapters);
    internal string Ram => Computer.First.Number("TotalPhysicalMemory") is > 0 and var size
        ? SystemInfoService.Size(size) : Computer.Missing;
    internal string OS => SystemInfoService.WindowsName(Windows);
    internal string Motherboard => SystemInfoService.BoardName(Board);
}

public static partial class SystemInfoService
{
    private const string Cim = @"root\cimv2";
    private const string Storage = @"root\Microsoft\Windows\Storage";
    private const string Wmi = @"root\wmi";

    internal static HardwareTable Query(string type, string fields, CancellationToken token, string scope = Cim, int timeout = 4)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            using var query = new ManagementObjectSearcher(scope, $"SELECT {fields} FROM {type}");
            query.Options.Timeout = TimeSpan.FromSeconds(timeout);
            query.Options.ReturnImmediately = true;
            query.Options.Rewindable = false;
            using var records = query.Get();
            var rows = new List<HardwareRow>();
            foreach (ManagementObject record in records)
            {
                using (record)
                {
                    token.ThrowIfCancellationRequested();
                    var properties = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (PropertyData property in record.Properties)
                        properties[property.Name] = property.Value;
                    rows.Add(new(properties));
                }
            }
            return new(rows);
        }
        catch (OperationCanceledException) { throw; }
        catch (UnauthorizedAccessException) { return new([], L.T("Нет прав для чтения WMI")); }
        catch (ManagementException e) when (e.ErrorCode == ManagementStatus.AccessDenied) { return new([], L.T("Нет прав для чтения WMI")); }
        catch (ManagementException e) { return new([], L.F($"WMI недоступен ({e.ErrorCode})")); }
        catch (Exception e) { return new([], L.F($"Ошибка чтения WMI (0x{e.HResult:X8})")); }
    }

    private static HardwareTable Processors(CancellationToken token) =>
        Query("Win32_Processor", "Name,NumberOfCores,NumberOfLogicalProcessors,Architecture,MaxClockSpeed,L2CacheSize,L3CacheSize,VMMonitorModeExtensions,VirtualizationFirmwareEnabled", token);
    private static HardwareTable Adapters(CancellationToken token) =>
        Query("Win32_VideoController", "Name,AdapterCompatibility,DriverVersion,PNPDeviceID", token);
    private static HardwareTable Computer(CancellationToken token) =>
        Query("Win32_ComputerSystem", "TotalPhysicalMemory,HypervisorPresent", token);
    private static HardwareTable Windows(CancellationToken token) =>
        Query("Win32_OperatingSystem", "Caption,Version,BuildNumber,InstallDate", token);
    private static HardwareTable Board(CancellationToken token) =>
        Query("Win32_BaseBoard", "Manufacturer,Product", token);

    internal static HardwareSummary Summary(CancellationToken token) =>
        new(Processors(token), Adapters(token), Computer(token), Windows(token), Board(token));

    // Preserve the existing summary API. Detailed cards reuse the same rows as the header.
    public static string GetCpu() => Processors(default).First.Text("Name");
    public static string GetGpu() => GpuNames(Adapters(default));
    public static string GetRam() => Size(Computer(default).First.Number("TotalPhysicalMemory"));
    public static string GetWindows() => WindowsName(Windows(default));
    public static string GetMotherboard() => BoardName(Board(default));

    internal static string GpuNames(HardwareTable table)
    {
        var physical = table.Rows.Where(r => !r.Text("PNPDeviceID").StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase)
            && !new[] { "Parsec", "Virtual", "Remote", "Microsoft Basic", "Hyper-V" }
            .Any(word => r.Text("Name").Contains(word, StringComparison.OrdinalIgnoreCase))).ToArray();
        var names = (physical.Length > 0 ? physical.AsEnumerable() : table.Rows)
            .Select(r => r.Get("Name")).Where(n => n != null).Distinct();
        return string.Join(", ", names) is { Length: > 0 } text ? text : table.Missing;
    }

    internal static string WindowsName(HardwareTable table) => table.First.Get("Caption") is string caption
        ? L.F($"{caption}\n{table.First.Text("Version")} (сборка {table.First.Text("BuildNumber")})") : table.Missing;

    internal static string BoardName(HardwareTable table) =>
        $"{table.First.Get("Manufacturer")} {table.First.Get("Product")}".Trim() is { Length: > 0 } board
            ? board : table.Missing;

    internal static string Size(ulong? size) => size switch
    {
        null => "—",
        0 => L.T("0 Б"),
        < 1048576 => L.F($"{size / 1024d:N1} КиБ"),
        < 1073741824 => L.F($"{size / 1048576d:N1} МиБ"),
        _ => L.F($"{size / 1073741824d:N1} ГиБ")
    };

    internal static List<HardwareSection> Details(HardwareSummary summary, CancellationToken token)
    {
        var result = new List<HardwareSection>();
        var power = ReadPower();
        result.Add(Battery(power, token));
        result.Add(StorageDevices(token));
        result.Add(Platform(summary, token));
        result.Add(Regional(token));
        result.Add(ProcessorDetails(summary.Processors));
        result.Add(Memory(Query("Win32_PhysicalMemory", "Capacity,Manufacturer,SMBIOSMemoryType,Speed,ConfiguredClockSpeed,DeviceLocator,BankLabel", token)));
        result.Add(Graphics(summary.Adapters, VideoMemory));
        token.ThrowIfCancellationRequested();
        result.Add(DisplayService.ReadDisplays());
        return result;
    }

    private static object? ReadMachine(string path, string name)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        }
        catch { return null; }
    }

    private static HardwareSection Platform(HardwareSummary summary, CancellationToken token)
    {
        var os = summary.Windows.First;
        var tpm = Query("Win32_Tpm", "SpecVersion,IsEnabled_InitialValue,IsActivated_InitialValue", token,
            @"root\cimv2\Security\MicrosoftTpm");
        var guard = Query("Win32_DeviceGuard", "VirtualizationBasedSecurityStatus,SecurityServicesRunning", token,
            @"root\Microsoft\Windows\DeviceGuard");
        var vbs = guard.First.Number("VirtualizationBasedSecurityStatus") switch
        {
            0 => L.T("выключена"), 1 => L.T("включена, не запущена"), 2 => L.T("работает"), _ => guard.Missing
        };
        string Protection(uint id) => guard.First.Values.GetValueOrDefault("SecurityServicesRunning") is uint[] states
            ? states.Contains(id) ? L.T("работает") : L.T("не запущена") : guard.Missing;
        var secureBoot = ReadMachine(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") switch
        {
            1 => L.T("включена"), 0 => L.T("выключена"), _ => L.T("неизвестно")
        };
        var date = "—";
        if (os.Get("InstallDate") is string raw)
        {
            try { date = ManagementDateTimeConverter.ToDateTime(raw).ToString("d"); }
            catch (ArgumentException) { }
        }
        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var release = ReadMachine(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
        return new(L.T("Windows и защита"), [
            new(L.T("Система"), $"{summary.OS} · {release ?? "—"} · {RuntimeInformation.OSArchitecture}"),
            new(L.T("Дата установки"), date, ""),
            new(L.T("Системная плата"), summary.Motherboard),
            new(L.T("Память"), summary.Ram),
            new(L.T("Время работы"), L.F($"{up.Days} дн. {up.Hours} ч {up.Minutes} мин")),
            new(L.T("Гипервизор"), summary.Computer.First.Flag("HypervisorPresent")),
            new(L.T("TPM при загрузке"), tpm.Rows.Count == 0 ? tpm.Error ?? L.T("Не обнаружен поставщиком WMI") :
                L.F($"Спецификация {tpm.First.Text("SpecVersion")} · включён — {tpm.First.Flag("IsEnabled_InitialValue")} · активен — {tpm.First.Flag("IsActivated_InitialValue")}")),
            new("Secure Boot", secureBoot),
            new(L.T("Изоляция VBS"), vbs),
            new("Credential Guard", Protection(1)),
            new(L.T("Целостность памяти"), Protection(2))
        ]);
    }

    private static HardwareSection ProcessorDetails(HardwareTable processors)
    {
        var lines = new List<HardwareLine>();
        foreach (var cpu in processors.Rows)
        {
            string arch = cpu.Number("Architecture") switch
            {
                0 => "x86", 5 => "ARM", 6 => "IA64", 9 => "x64", 12 => "ARM64", _ => "—"
            };
            // CPUID.16H gives the base frequency. SMBIOS MaxClockSpeed is a different measurement.
            int mhz = processors.Rows.Count == 1 && X86Base.IsSupported && X86Base.CpuId(0, 0).Eax >= 0x16
                ? X86Base.CpuId(0x16, 0).Eax & 0xffff : 0;
            lines.Add(new(L.T("Модель"), $"{cpu.Text("Name")} · {arch}"));
            lines.Add(new(L.T("Ядра / потоки"), $"{cpu.Positive("NumberOfCores")} / {cpu.Positive("NumberOfLogicalProcessors")}"));
            lines.Add(new(L.T("Частота"), L.F($"Базовая — {(mhz > 0 ? L.F($"{mhz} МГц") : L.T("нет данных"))} · максимум SMBIOS — {cpu.Positive("MaxClockSpeed", L.T(" МГц"))}")));
            lines.Add(new(L.T("Кэш"), $"L2 — {cpu.Positive("L2CacheSize", L.T(" КиБ"))} · L3 — {cpu.Positive("L3CacheSize", L.T(" КиБ"))}"));
            lines.Add(new(L.T("Виртуализация WMI"), L.F($"Расширения VM — {cpu.Flag("VMMonitorModeExtensions")} · включена в прошивке — {cpu.Flag("VirtualizationFirmwareEnabled")}")));
        }
        if (lines.Count == 0) lines.Add(new(L.T("Модель"), processors.Missing));
        return new(L.T("Процессор"), lines);
    }

    internal static HardwareSection Memory(HardwareTable modules)
    {
        var lines = new List<HardwareLine>();
        foreach (var module in modules.Rows)
        {
            var type = module.Number("SMBIOSMemoryType") switch
            {
                17 => "SDRAM", 18 => "SGRAM", 20 => "DDR", 21 => "DDR2", 24 => "DDR3", 26 => "DDR4",
                27 => "LPDDR", 28 => "LPDDR2", 29 => "LPDDR3", 30 => "LPDDR4", 34 => "DDR5", 35 => "LPDDR5",
                null or <= 2 => "—", var n => $"SMBIOS {n}"
            };
            lines.Add(new(module.Get("DeviceLocator") ?? module.Get("BankLabel") ?? L.F($"Модуль {lines.Count + 1}"),
                $"{Size(module.Number("Capacity"))} · {type} · {module.Text("Manufacturer")}\n" +
                L.F($"Скорость — {module.Positive("Speed")} · настроено — {module.Positive("ConfiguredClockSpeed")} МТ/с")));
        }
        if (lines.Count == 0) return new(L.T("Оперативная память"), [new(L.T("Модули"), modules.Missing)]);
        return new(L.F($"Оперативная память · модулей {lines.Count}"), lines);
    }

    private static ulong? VideoMemory(string device)
    {
        // Match the PnP instance to its own display class key. Never use the truncated WMI AdapterRAM.
        if (ReadMachine(@"SYSTEM\CurrentControlSet\Enum\" + device, "Driver") is not string driver ||
            !driver.StartsWith(@"{4d36e968-e325-11ce-bfc1-08002be10318}\", StringComparison.OrdinalIgnoreCase))
            return null;
        return ReadMachine(@"SYSTEM\CurrentControlSet\Control\Class\" + driver, "HardwareInformation.qwMemorySize")
            is long bytes and > 0 ? (ulong)bytes : null;
    }

    internal static HardwareSection Graphics(HardwareTable adapters, Func<string, ulong?> memory)
    {
        var lines = new List<HardwareLine>();
        foreach (var gpu in adapters.Rows)
        {
            var bytes = gpu.Get("PNPDeviceID") is string id ? memory(id) : null;
            var description = L.F($"{gpu.Text("AdapterCompatibility")} · драйвер {gpu.Text("DriverVersion")}\n") +
                L.F($"Видеопамять по данным драйвера — {Size(bytes)}");
            lines.Add(new(gpu.Text("Name"), $"{description}\n{gpu.Text("PNPDeviceID")}", description));
        }
        if (lines.Count == 0) lines.Add(new(L.T("Адаптеры"), adapters.Missing));
        return new(L.T("Видеоадаптеры"), lines);
    }
}