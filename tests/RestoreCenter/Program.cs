using System.Text.Json.Nodes;
using WinTweaker.Services;

var dir = Directory.CreateTempSubdirectory("WinTweaker-restore-test-");
try
{
    var path = Path.Combine(dir.FullName, "backup.json");
    SettingsService.Current.AccentColor = "Purple";
    SettingsService.Current.ShowNotifications = false;
    SettingsService.ExportBackup(path);
    var valid = File.ReadAllText(path);
    var imported = SettingsService.ReadBackup(path);
    if (imported.AccentColor != "Purple" || imported.ShowNotifications || ReferenceEquals(imported, SettingsService.Current))
        throw new Exception("Backup did not round-trip as an independent candidate.");

    var old = JsonNode.Parse(valid)!.AsObject();
    foreach (var key in new[] {"ThemeMode","AccentSource","Compact","Animations","NavigationCollapsed","Overlay"})
        old.Remove(key);
    old["DarkTheme"] = false;
    File.WriteAllText(path,old.ToJsonString());
    var legacy = SettingsService.ReadBackup(path);
    if (legacy.ThemeMode != "Light" || legacy.AccentSource != "Custom" || legacy.AccentColor != "Purple" || !legacy.Overlay.Cpu)
        throw new Exception("Legacy theme or overlay migration failed");
    old["Overlay"] = new JsonObject { ["Preset"]="Inline", ["Opacity"]=200, ["Ink"]="bad", ["RamInGb"]=true };
    old["AccentColor"] = "#12ABEF";
    File.WriteAllText(path,old.ToJsonString());
    var normalized=SettingsService.ReadBackup(path);
    if(normalized.Overlay.Opacity != 100 || normalized.Overlay.Preset != "Inline" || normalized.Overlay.Ink=="bad" || !normalized.Overlay.RamInGb)
        throw new Exception("Overlay normalization failed");
    Console.WriteLine("PASS legacy migration, HEX and overlay validation");

    var badAccent = JsonNode.Parse(valid)!.AsObject();
    badAccent["AccentColor"] = "Bogus";
    foreach (var invalid in new[] { "{}", "null", "{", badAccent.ToJsonString(), valid.Insert(1, "\"DarkTheme\":false,") })
    {
        File.WriteAllText(path, invalid);
        try { SettingsService.ReadBackup(path); }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException) { continue; }
        throw new Exception("Invalid backup was accepted.");
    }
    if (SettingsService.Current.AccentColor != "Purple" || SettingsService.Current.ShowNotifications)
        throw new Exception("Reading an invalid backup changed current settings.");
    Console.WriteLine("PASS settings backup round-trip and invalid-input rejection");
}
finally { dir.Delete(recursive: true); }
