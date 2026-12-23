using WinTweaker.Services;
using static WinTweaker.Services.SystemInfoService;

static class HardwareChecks
{
    public static void Run()
    {
        static HardwareRow Row(params (string, object)[] cells) =>
            new(cells.ToDictionary(c => c.Item1, c => (object?)c.Item2));
        static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception("Hardware · " + name);
        }

        var empty = new HardwareTable([]);
        var unavailable = new HardwareTable([], "WMI недоступен");
        var absent = BatteryDetails(new() { Source = 1, Flags = 128, Percent = 255 }, empty, empty, empty, empty);
        Check(absent.Lines.Any(l => l.Value == "Аккумулятор не обнаружен"), "battery absence");
        var unknown = BatteryDetails(new() { Source = 255, Flags = 255, Percent = 255 }, unavailable, empty, empty, empty);
        Check(unknown.Lines.Any(l => l.Value == unavailable.Error) && !unknown.Lines.Any(l => l.Value.Contains('%')), "battery unknown");
        Check(Health(45000, 50000) == 90 && Health(null, 100) == null && Health(0, 30) == null &&
            Health(45000, 0) == null && Health(uint.MaxValue, 100) == null, "battery health");
        var pairs = BatteryDetails(new() { Source = 0, Flags = 1, Percent = 35 },
            new([Row(("InstanceName", "a"), ("DesignedCapacity", 50000))]),
            new([Row(("InstanceName", "b"), ("FullChargedCapacity", 10000)),
                Row(("InstanceName", "a"), ("FullChargedCapacity", 45000))]), empty, empty);
        Check(pairs.Lines.Single(l => l.Label == "Состояние батареи").Value.StartsWith("90"), "battery match");
        var gpus = Graphics(new([Row(("PNPDeviceID", "a"), ("AdapterRAM", uint.MaxValue)), Row(("PNPDeviceID", "b"))]),
            id => id == "b" ? 16UL << 30 : null);
        Check(gpus.Lines.Count == 2 && gpus.Lines[1].Value.Contains("16") && !gpus.Lines[0].Value.Contains("ГиБ"), "VRAM");
        var storage = StorageDetails(new([Row(("MediaType", 4)), Row(("MediaType", 0))]), unavailable,
            new([Row(("DriveType", 3), ("Size", 10000), ("SizeRemaining", 2500)),
                 Row(("DriveType", 3), ("Size", 0), ("SizeRemaining", 2500))]));
        Check(storage.Lines.Count == 5 && storage.Lines[0].Value.Contains("SSD") &&
            storage.Lines[1].Value.Contains("неизвестен") && storage.Lines[3].Value.Contains("75") &&
            storage.Lines[4].Value.Contains("неизвестно"), "storage");
        Check(Memory(unavailable).Lines[0].Value == unavailable.Error, "WMI failure");
        try { Summary(new CancellationToken(true)); throw new Exception("Hardware query not cancelled"); }
        catch (OperationCanceledException) { }
        var enabled = new OptionalFeature("DirectPlay", "DirectPlay", 1);
        Check(!enabled.CanInstall && !(enabled with { State = 4 }).CanInstall &&
            !(enabled with { Name = "Other", State = 2 }).CanInstall, "optional feature allowlist");
        Check(OptionalComponents.Allowed("NetFx3", 26100) && !OptionalComponents.Allowed("NetFx3", 28000),
            ".NET Framework optional feature version");
        Check(OptionalComponents.Evaluate(0, enabled).Verification == "Проверено" &&
            OptionalComponents.Evaluate(0, null).Verification != "Проверено" &&
            OptionalComponents.Evaluate(0, enabled with { State = 2 }).Verification != "Проверено" &&
            OptionalComponents.Evaluate(3010, enabled).Result.Contains("перезагрузки") &&
            OptionalComponents.Evaluate(5, enabled).Result.Contains("Ошибка"), "DISM postcondition and reboot");
        Console.WriteLine("PASS HardwareChecks");
    }
}
