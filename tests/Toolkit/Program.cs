using System.IO;
using Microsoft.Win32;
using WinTweaker.Services;

if (args is ["--inventory-child"]) { Thread.Sleep(15000); return; }

if (args.Length == 0)
{
    var host = Environment.ProcessPath!;
    var start = new System.Diagnostics.ProcessStartInfo(host) { UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true };
    if (Path.GetFileName(host).Equals("dotnet.exe",StringComparison.OrdinalIgnoreCase))
        start.ArgumentList.Add(typeof(PhaseChecks).Assembly.Location);
    start.ArgumentList.Add("-TestProfile");
    start.ArgumentList.Add(Guid.NewGuid().ToString("N"));
    using var child = System.Diagnostics.Process.Start(start)!;
    await Task.WhenAll(child.StandardOutput.BaseStream.CopyToAsync(Console.OpenStandardOutput()),
        child.StandardError.BaseStream.CopyToAsync(Console.OpenStandardError()), child.WaitForExitAsync());
    Environment.ExitCode = child.ExitCode;
    return;
}
if (args is not ["-TestProfile", var profile] || !Guid.TryParseExact(profile,"N",out _) ||
    Directory.Exists(SettingsService.SettingsDirectory))
    throw new Exception("Use a fresh GUID profile");

static void Check(bool ok, string label)
{
    if (!ok) throw new Exception(label);
    Console.WriteLine("PASS " + label);
}

var path = Directory.CreateTempSubdirectory("WT-journal-").FullName;
try
{
    var fake = new TestTarget();
    ChangeJournal Open() => new(path, id => id == fake.Id ? fake : null);
    var journal = Open();
    foreach (var value in new object?[] { null, 0, -1, long.MinValue, "текст", new[] { "a", "б" }, new byte[]{ 0, 255 } })
    {
        fake.Value = value;
        var result = journal.Apply(fake, value, 5);
        var restarted = Open();
        var last = restarted.List().Entries.First();
        Check(result.Success && last.Before.Exists == (value != null) && last.Verification == "Проверено" &&
            restarted.Restore(last.Id).Success && Snapshot.Capture(fake, fake.Value) == Snapshot.Capture(fake,value)
            && !restarted.Restore(last.Id).Success, $"restart + restore {last.Before.Kind}");
    }
    using (File.Open(Path.Combine(path,"journal.lock"), FileMode.Open, FileAccess.Write, FileShare.None))
        Check(!journal.Apply(fake,fake.Value,42).Success && fake.Value is byte[], "busy journal blocks provider");
    var expand = new UserSetting("test","test","test","test","test",RegistryValueKind.ExpandString,"",(_,_)=>{});
    var raw = Snapshot.Capture(expand,"%TEMP%");
    Check(raw.Kind == RegistryValueKind.ExpandString && raw.Decode() is "%TEMP%", "expandable string");
    fake.Value = 0;
    fake.Fail = true;
    Check(!journal.Apply(fake,0,4).Success && journal.List().Entries.First().Apply=="Ошибка записи", "write failure");
    fake.Fail = false;
    fake.Ignore = true;
    Check(!journal.Apply(fake,0,3).Success && journal.List().Entries.First().Verification=="Ошибка проверки","verify readback");
    Check(!journal.List().Entries.First().CanUndo,"mismatch is not an applied change");
    fake.Ignore = false;
    Check(journal.Apply(fake,0,2).Success,"apply");
    var id = journal.List().Entries.First().Id;
    fake.Value = 4;
    Check(!journal.Restore(id).Success && fake.Value is 4 && !journal.Apply(fake,2,8).Success,"conflict");
    fake.Value = 2;
    fake.BlockRead = true;
    Check(!journal.Restore(id).Success && fake.Value is 2 && journal.List().Entries.First().Undo=="Ошибка чтения","record read failure without writing");
    fake.BlockRead = false;
    fake.Deny = true;
    Check(!journal.Restore(id).Success && journal.List().Entries.First().Undo=="Ошибка отката","record validation failure");
    fake.Deny = false;
    fake.Fail = true;
    Check(!journal.Restore(id).Success && fake.Value is 2,"restore denied");
    fake.Fail = false;
    File.WriteAllText(Path.Combine(path, $"{Guid.NewGuid():N}.wtc"),"corrupt");
    Check(Open().List().Damaged==1 && journal.Restore(id).Success,"isolated corruption");
    var file = Path.Combine(path,"file");
    File.WriteAllText(file,"");
    Check(!new ChangeJournal(file, _ => fake).Apply(fake,0,1).Success && fake.Value is 0,"unavailable directory");
    // Capture the on-disk state at the exact boundary before the provider writes.
    var recovery = Path.Combine(path,"recovery");
    Directory.CreateDirectory(recovery);
    fake.BeforeWrite = () =>
    {
        var started = Open().List().Entries.First();
        if (started.Apply != "Начато") throw new Exception("missing pre-image");
        var name = $"{started.Id:N}.wtc";
        File.Copy(Path.Combine(path,name),Path.Combine(recovery,name));
    };
    Check(journal.Apply(fake,0,9).Success, "snapshot precedes provider");
    fake.BeforeWrite = null;
    var interrupted = new ChangeJournal(recovery, _ => fake);
    Check(interrupted.Restore(interrupted.List().Entries.Single().Id).Success && fake.Value is 0, "recover after interrupted final save");
    var policy = new TestTarget { Id = "UNLOCK-002", Stamp = 123 };
    var testJournal = new ChangeJournal(path, _ => policy);
    Check(testJournal.Apply(policy,null,1).Success && !testJournal.Clear().Success,"keep outstanding test");
    var operation = testJournal.List().Entries.First();
    policy.Stamp = 124;
    Check(!testJournal.Restore(operation.Id).Success && policy.Value is 1,"policy rewritten to same value");
    var install = journal.BeginInstall("DirectPlay","Выключено");
    journal.EndInstall(install, "Включено","Проверено","Без перезагрузки");
    Check(!journal.Restore(install).Success && !journal.List().Entries.First().CanUndo,"irreversible operation");
    Check(journal.Clear().Success && journal.List().Entries.Count==0,"clear");
}
finally { Directory.Delete(path, true); }

PowerIIChecks.Run();
var caps = new PowerSettings.Capabilities { S3=1, Modern=1 };
Check(!caps.ClassicSleep, "Modern Standby");
foreach (var t in PowerSettings.Timeouts(Guid.NewGuid()))
    Check(Equals(PowerSettings.Resolve(t.Id), t), "power destination");
Check(PowerSettings.Resolve("F192.invalid") == null, "unknown plan");
Check(FeatureLink.Find("task manager").Any(x=>x.Filter=="POL-01") &&
    FeatureLink.Find("extensions").First().Filter == "TWEAK-001" &&
    FeatureLink.Find("скрытые").First().Filter == "TWEAK-002" &&
    FeatureLink.Find("DisallowRun").Any(x=>x.Filter == "F401") &&
    FeatureLink.Find("restore center").Any(x => x.Route=="Restore"),"RU + EN search");
InventoryChecks.Run();
PolicyChecks.Run();
HardwareChecks.Run();
ExplorerChecks.Run();
await PhaseChecks.Run();

sealed class TestTarget : IChangeTarget
{
    public object? Value;
    public bool Fail, Ignore, Deny, BlockRead;
    public Action? BeforeWrite;
    public string Id {get;init;} = "test";
    public long? Stamp;
    public long? Revision() => Stamp;
    public string Title => "test";
    public string Category => "test";
    public string Scope => "memory";
    public string FollowUp => "";
    public int ReadsLeft = int.MaxValue;
    public object? Read() => BlockRead || ReadsLeft-- <= 0 ? throw new UnauthorizedAccessException() : Value;
    public void Validate(object? value, bool restoring) { if (Deny) throw new UnauthorizedAccessException(); }
    public void Write(object? value)
    {
        BeforeWrite?.Invoke();
        if (Fail) throw new UnauthorizedAccessException();
        if (!Ignore) Value = value;
    }
}