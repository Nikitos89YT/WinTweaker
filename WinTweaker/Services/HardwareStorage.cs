using System.Runtime.InteropServices;

namespace WinTweaker.Services;

public static partial class SystemInfoService
{
    private static HardwareSection StorageDevices(CancellationToken token)
    {
        var disks = Query("MSFT_PhysicalDisk", "Model,FriendlyName,BusType,MediaType,Size", token, Storage);
        if (disks.Rows.Count == 0)
        {
            var fallback = Query("Win32_DiskDrive", "Model,InterfaceType,Size", token);
            if (fallback.Rows.Count > 0) disks = fallback;
        }
        var partitions = Query("Win32_DiskPartition", "DiskIndex,Index,Type,Size", token);
        var volumes = Query("MSFT_Volume", "DriveType,DriveLetter,FileSystem,Size,SizeRemaining,Path", token, Storage);
        if (volumes.Rows.Count == 0)
        {
            var fallback = Query("Win32_LogicalDisk", "DriveType,DeviceID,FileSystem,Size,FreeSpace", token);
            if (fallback.Rows.Count > 0) volumes = fallback;
        }
        return StorageDetails(disks, partitions, volumes);
    }

    internal static HardwareSection StorageDetails(HardwareTable disks, HardwareTable partitions, HardwareTable volumes)
    {
        var lines = new List<HardwareLine>();
        foreach (var disk in disks.Rows)
        {
            var bus = disk.Number("BusType") switch
            {
                1 => "SCSI", 2 => "ATAPI", 3 => "ATA", 4 => "IEEE 1394", 6 => "Fibre Channel", 7 => "USB",
                8 => "RAID", 9 => "iSCSI", 10 => "SAS", 11 => "SATA", 12 => "SD", 13 => "MMC", 14 => L.T("виртуальный"),
                15 => L.T("образ диска"), 16 => "Storage Spaces", 17 => "NVMe", 18 => "SCM", 19 => "UFS",
                _ => disk.Text("InterfaceType")
            };
            var media = disk.Number("MediaType") switch
            {
                3 => "HDD", 4 => "SSD", 5 => "SCM", _ => L.T("тип носителя неизвестен")
            };
            lines.Add(new(L.T("Накопитель"), $"{disk.Text("Model")} · {Size(disk.Number("Size"))}\n{bus} · {media}"));
        }
        if (disks.Rows.Count == 0) lines.Add(new(L.T("Накопители"), disks.Missing));

        // Storage Spaces/RAID can present a different set of numbered disks to Windows.
        // Never infer a physical device from the position of a partition in the result list.
        foreach (var group in partitions.Rows.GroupBy(p => p.Number("DiskIndex")).OrderBy(g => g.Key))
            lines.Add(new(L.F($"Разделы диска {group.Key?.ToString() ?? "—"}"),
                string.Join("\n", group.OrderBy(p => p.Number("Index")).Select(p =>
                    $"№ {p.Text("Index")} · {p.Text("Type")} · {Size(p.Number("Size"))}"))));
        if (partitions.Rows.Count == 0) lines.Add(new(L.T("Разделы"), partitions.Missing));

        var local = volumes.Rows.Where(v => v.Number("DriveType") is 2 or 3).OrderBy(v => v.Get("DriveLetter")).ToArray();
        foreach (var volume in local)
        {
            var label = volume.Get("DriveLetter") is string letter ? letter + ":" : volume.Get("DeviceID") ?? L.T("Без буквы");
            var total = volume.Number("Size");
            var free = volume.Number("SizeRemaining") ?? volume.Number("FreeSpace");
            var usage = total is > 0 && free <= total
                ? L.F($"Занято {Size(total - free)} ({100d * (total - free) / total:F1}%) · свободно {Size(free)}")
                : L.T("Заполнение неизвестно");
            lines.Add(new(L.F($"Том {label}"), $"{volume.Text("FileSystem")} · {Size(total)}\n{usage}"));
        }
        if (local.Length == 0) lines.Add(new(L.T("Локальные тома"), volumes.Missing));
        return new(L.T("Накопители и тома"), lines);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PowerStatus
    {
        internal byte Source, Flags, Percent, Saver;
        internal uint Remaining, Full;
        internal readonly bool Absent => Flags != 255 && (Flags & 128) != 0;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    private static PowerStatus ReadPower() => GetSystemPowerStatus(out var power)
        ? power : new() { Source = 255, Flags = 255, Percent = 255 };

    private static HardwareSection Battery(PowerStatus status, CancellationToken token)
    {
        HardwareTable Read(string type) => status.Absent ? new([]) : Query(type, "*", token, Wmi);
        return BatteryDetails(status, Read("BatteryStaticData"), Read("BatteryFullChargedCapacity"),
            Read("BatteryCycleCount"), Read("BatteryStatus"));
    }

    internal static double? Health(ulong? full, ulong? design) =>
        full is > 0 and < uint.MaxValue && design is > 0 and < uint.MaxValue ? full * 100d / design : null;

    internal static HardwareSection BatteryDetails(PowerStatus status, HardwareTable batteries,
        HardwareTable capacities, HardwareTable cycles, HardwareTable states)
    {
        var lines = new List<HardwareLine>
        {
            new(L.T("Питание"), status.Source switch { 1 => L.T("от сети"), 0 => L.T("автономное"), _ => L.T("неизвестно") })
        };
        if (status.Absent)
        {
            lines.Add(new(L.T("Состояние"), L.T("Аккумулятор не обнаружен")));
            return new(L.T("Аккумулятор"), lines);
        }
        string charging = status.Flags == 255 ? L.T("состояние неизвестно") :
            (status.Flags & 8) != 0 ? L.T("заряжается") : L.T("не заряжается");
        lines.Add(new(L.T("Общий заряд"), (status.Percent <= 100 ? $"{status.Percent}%" : "—") + " · " + charging));
        if (batteries.Rows.Count == 0) lines.Add(new(L.T("Характеристики"), batteries.Missing));
        foreach (var battery in batteries.Rows)
        {
            var id = battery.Get("InstanceName");
            HardwareRow Match(HardwareTable table) => id == null ? HardwareRow.Empty :
                table.Rows.FirstOrDefault(row => id.Equals(row.Get("InstanceName"), StringComparison.OrdinalIgnoreCase)) ?? HardwareRow.Empty;
            var design = battery.Number("DesignedCapacity");
            var full = Match(capacities).Number("FullChargedCapacity");
            var state = Match(states);
            string unit = battery.Number("Capabilities") is ulong flags
                ? (flags & 0x40000000) == 0 ? L.T(" мВт·ч") : L.T(" отн. ед.") : L.T(" ед.");
            string Capacity(ulong? n) => n is > 0 and < uint.MaxValue ? $"{n:N0}{unit}" : "—";
            var health = Health(full, design);
            lines.Add(new(L.T("Модель"), $"{battery.Text("ManufactureName")} · {battery.Text("DeviceName")}", ""));
            lines.Add(new(L.T("Ёмкость"), L.F($"Проектная — {Capacity(design)}\nПри полном заряде — {Capacity(full)}")));
            lines.Add(new(L.T("Состояние батареи"), health.HasValue ? L.F($"{health:F1}% от проектной ёмкости") : capacities.Missing));
            lines.Add(new(L.T("Циклы"), cycles.Error ?? Match(cycles).Positive("CycleCount")));
            if (state.Number("RemainingCapacity") is ulong left && full is > 0 and < uint.MaxValue && left <= full)
                lines.Add(new(L.T("Заряд батареи"), L.F($"{100d * left / full:F0}% · заряжается — {state.Flag("Charging")}")));
        }
        return new(L.T("Аккумулятор"), lines);
    }
}