using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using WinTweaker.Services;

internal static class PowerIIChecks
{
    internal static void Run()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            Console.WriteLine("PASS Power II " + name);
        }

        Check(PowerSettings.CpuLimit.Valid(0,100) && PowerSettings.CpuLimit.Valid(55,55)
            && !PowerSettings.CpuLimit.Valid(55,54) && !PowerSettings.CpuLimit.Valid(-1,15) &&
            !PowerSettings.CpuLimit.Valid(1,101), "CPU boundaries");
        var plan = Guid.NewGuid();
        var limits = PowerSettings.Limits(plan).ToList();
        Check(limits.Count == 4 && limits.Select(x => x.Id).Distinct().Count() == 4 &&
            limits.All(t => Equals(t,PowerSettings.Resolve(t.Id))) &&
            PowerSettings.Resolve($"F194.{plan}.min.ac.fake") == null &&
            PowerSettings.Resolve($"F194.{Guid.Empty}.min.ac") == null, "CPU destinations");
        Check(PowerSettings.HibernateState(new() { S4=1, HiberFile=1, FileType=2 }) == 1 &&
            PowerSettings.HibernateState(new() { S4=1 }) == 0 &&
            PowerSettings.Resolve("F186") == PowerSettings.Hibernate, "hibernate full and off");
        foreach (var caps in new[] { new PowerSettings.Capabilities { S4=1, HiberFile=1, FileType=1 }, new() })
        {
            try { PowerSettings.HibernateState(caps); throw new Exception("Unsafe S4 state"); }
            catch (PlatformNotSupportedException) { Check(true, "hibernate unsupported/reduced"); }
        }
        uint flags = 0x100001f2;
        Check(ExplorerSettings.SetStickyBit(flags, 1, true) == flags+1 &&
            ExplorerSettings.SetStickyBit(flags | 4, 4, false) == flags, "sticky keys preserve unrelated flags");
        Check(ShutdownWorker.TryRun(["--timer-worker","10"],out int error) && error != 0 &&
            !ShutdownWorker.TryRun([],out _), "cannot arm timer from delay argument");

        string folder = Path.Combine(Path.GetTempPath(), "WinTweaker.Timer." + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new TimerStore(folder);
            using var self = Process.GetCurrentProcess();
            TimerRecord New() => new(Guid.NewGuid(), self.Id, self.StartTime.ToFileTimeUtc(), DateTimeOffset.UtcNow);
            int calls = 0;
            Task FakeRequest() { calls++; return Task.CompletedTask; }
            var item = New();
            store.Begin(item);
            var reloaded = new TimerStore(folder);
            Check(reloaded.Read() == item, "timer reload");
            try { reloaded.Begin(New()); throw new Exception("Duplicate timer"); }
            catch (InvalidOperationException) { Check(true, "timer duplicate rejected"); }
            Check(!reloaded.Change(New(),TimerStatus.Cancelled) && reloaded.Change(item,TimerStatus.Cancelled), "cancel only owned timer");
            store.FireAsync(item,item.Deadline,FakeRequest).GetAwaiter().GetResult();
            Check(calls == 0 && reloaded.Read()?.Status == TimerStatus.Cancelled, "cancel before send");
            item = New();
            store.Begin(item);
            store.FireAsync(item,item.Deadline.AddMinutes(2),FakeRequest).GetAwaiter().GetResult();
            Check(calls == 0 && store.Read()?.Status == TimerStatus.Expired, "late resume");
            item = New();
            store.Begin(item);
            store.FireAsync(item,item.Deadline,() => throw new Win32Exception(1190)).GetAwaiter().GetResult();
            Check(store.Read()?.Status == TimerStatus.Conflict, "external shutdown conflict");
            item = New();
            store.Begin(item);
            store.FireAsync(item,item.Deadline,FakeRequest).GetAwaiter().GetResult();
            store.FireAsync(item,item.Deadline,FakeRequest).GetAwaiter().GetResult();
            Check(calls == 1 && store.Read()?.Status == TimerStatus.Requested, "single simulated request");
            store.Begin(New() with { Created = -1 });
            Check(store.Read()?.Status == TimerStatus.Interrupted, "PID reuse");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder,true); }
    }
}
