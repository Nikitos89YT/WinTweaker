using System.IO;
using System.Diagnostics;
using WinTweaker.Pages;
using System.Text;
using WinTweaker.Models;
using WinTweaker.Services;

static class InventoryChecks
{
    public static void Run()
    {
        static void Check(bool condition, string reason)
        {
            if (!condition) throw new Exception("Inventory · " + reason);
        }

        var tasks = StartupSystemService.ParseTasks("""
            [{"TaskName":"One","TaskPath":"\\Microsoft\\Test\\","Author":"Test","Enabled":true,
              "State":"Running","Action":"abc.exe","Index":2,"Last":"2026-12-23","Result":"0x00000000",
              "Description":"Description","Triggers":"Logon | Time","Next":"2027-01-01","Arguments":"HIDDEN"},
             {"TaskName":"Two","TaskPath":"\\","Author":"Test","Enabled":true,"State":"Disabled","Index":1}]
            """);
        Check(tasks.Count == 2 && tasks.All(x => !x.CanEdit), "protected tasks");
        Check(!tasks[1].Enabled && tasks[0].LogonIndex == 2, "trigger status");
        Check(tasks[0].Details.Contains("0x00000000") && !tasks[0].Details.Contains("HIDDEN"), "argument suppression");
        var task = new StartupItem { TaskDetails = tasks[0].Details, TaskState = "Running", LogonIndex = 2 };
        Check(task.Matches("TIME", 4) && !task.Matches("Time", 5), "task filter");

        Check(InventoryService.CpuSample(1, 2, 0.5, 4) == 50, "CPU normalization");
        var exited = InventoryService.Safe<double?>(() => throw new InvalidOperationException("exited"), null);
        Check(InventoryService.CpuSample(1, exited, .5, 4) == null, "process exited");
        Check(InventoryService.Safe(() => throw new System.ComponentModel.Win32Exception(5), "—") == "—", "access denied");
        Check(InventoryService.CpuSample(2, 1, .5, 4) == null, "counter reset");
        var services = InventoryService.ParseServices("""[{"Name":"Demo","State":"Running","Dependencies":null},{}]""");
        Check(services.Length == 1 && services[0].Matches("demo", 1) && !services[0].Accept(2), "partial service");
        try { InventoryService.ParseServices("[]"); throw new Exception("missing service error"); }
        catch (InvalidDataException) { }

        var package = new InventoryPackage("Demo", "1", "Publisher", "Demo_1", "Ok", "", true);
        Check(package.Matches("publisher", 2) && !package.Accept(3), "package filter");
        using var map = new MemoryStream(Encoding.UTF8.GetBytes("<BlockMap><File Size='4096'/><File Size='2'/></BlockMap>"));
        Check(WindowsAppsService.BlockMapBytes(map) == 4098, "package size");
        using var bad = new MemoryStream(Encoding.UTF8.GetBytes("<BlockMap><File/></BlockMap>"));
        Check(WindowsAppsService.BlockMapBytes(bad) == null, "missing size");
        try
        {
            InventoryQuery.ReadAsync("", new CancellationToken(true)).GetAwaiter().GetResult();
            throw new Exception("canceled query should not start");
        }
        catch (OperationCanceledException) { }
        try
        {
            NetworkService.GetAdaptersAsync(new CancellationToken(true)).GetAwaiter().GetResult();
            throw new Exception("cancelled adapter query should not start");
        }
        catch (OperationCanceledException) { Console.WriteLine("PASS adapter query cancelled before launch"); }
        var process = new InventoryProcess("Example", 42, 0, 500, @"C:\Demo\Test.exe", null, 2, "Tester", 50, true);
        Check(process.MatchesMemory(1) && process.MatchesMemory(2) && !process.MatchesMemory(3) &&
            !process.MatchesMemory(4) && !(process with { Memory = null }).MatchesMemory(4), "memory thresholds");
        Check(!ProcessInspection.Matches(process, 51, process.Path) && !ProcessInspection.Matches(process, 50, "other")
            && ProcessInspection.Matches(process, 50, process.Path), "PID reuse / image change");
        bool Eligible(bool user = true, bool session = true, bool? critical = false, uint? protection = 0xFFFFFFFE) =>
            ProcessInspection.Eligible(42, process.Path, process.Created, user, session, critical, protection);
        Check(Eligible() && !Eligible(false) && !Eligible(session:false) && !Eligible(critical:true) &&
            !Eligible(critical:null) && !Eligible(protection:null) && !Eligible(protection:1), "fail closed");
        var layout = new ProcessLayout(100, 50, 900, 600, true, true, [1,0], [120,100]);
        Check(layout.Valid(2) && !(layout with { X = double.NaN }).Valid(2) &&
            !(layout with { Order = [1,1] }).Valid(2) && !(layout with { Widths=[5,99999] }).Valid(2), "layout bounds");

        var mappings = DiagnosticsService.ParseMappings(new byte[] {
            0,0,0,0, 0,0,0,0, 3,0,0,0, 0x1d,0,0x3a,0, 0,0,0x5b,0xe0, 0,0,0,0 });
        Check(mappings.Rows.Count == 2 && mappings.Rows[0].Matches("0x003a",1) &&
            mappings.Rows[1].Matches("0xE05B",2) && !mappings.Rows[1].Matches("",1), "Scancode Map");
        Check(DiagnosticsService.ParseMappings(null).Rows.Count == 0, "missing Scancode Map");
        try { DiagnosticsService.ParseMappings(new byte[24]); throw new Exception("malformed map"); }
        catch (InvalidDataException) { }
        Check(DiagnosticsService.Executable("\"C:\\App Path\\Example.exe\" --secret") == "Example.exe" &&
            DiagnosticsService.Executable("app.exe --secret") == "app.exe" &&
            DiagnosticsService.Executable("unknown --secret") == "", "association commands");
        var library = TaskLibrary.Parse("""
            {"Failed":1,"Rows":[{"Name":"Sample","Path":"\\Sample","State":3,"Author":"Example",
            "Triggers":[{"Type":9,"Enabled":false,"Start":"2026-04-04","Interval":"PT5M"}],
            "Actions":[{"Type":0,"Path":"demo.exe","Arguments":"SECRET"},{"Type":0,"Path":"a.exe --SECRET b.exe"},
            {"Type":5,"Data":"SECRET"}],"Last":"2026-04-08","Next":"2026-04-11","Result":"0x00000000"}]}
            """);
        var sample = library.Rows.Single();
        Check(library.Incomplete == 1 && sample.Matches("example",3) && !sample.Matches("SECRET",0) &&
            sample.Matches("PT5M",0) && sample.Matches("demo.exe",0) && sample.Matches("2026-04-11",0),
            "task details, filtering, arguments suppressed");
        TestChild();
        Console.WriteLine("PASS Inventory II · memory, identity, eligibility, window, keyboard, associations, task library");
        Console.WriteLine("PASS Inventory · startup, process, service, AppX, cancellation");
    }

    private static void TestChild()
    {
        var host = Environment.ProcessPath!;
        var start = new ProcessStartInfo(host) { UseShellExecute = false, CreateNoWindow = true };
        if (Path.GetFileName(host).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(InventoryChecks).Assembly.Location);
        else if (!Path.GetFileName(host).Equals("Toolkit.Smoke.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected smoke host");
        start.ArgumentList.Add("--inventory-child");
        using var child = Process.Start(start) ?? throw new Exception("No test child");
        var sample = ProcessInspection.Sample(child.Id);
        var row = ProcessInspection.Inspect(child, sample.Created, sample.Seconds, Stopwatch.GetTimestamp());
        if (row is not { CanEnd:true } || row.Pid != child.Id ||
            child.StartTime.ToFileTime() != row.Created || child.HasExited)
            throw new Exception("Cannot identify the dedicated test process");
        try
        {
            ProcessInspection.End(row with { Created = row.Created + 1 });
            throw new Exception("Mismatched timestamp accepted");
        }
        catch (InvalidOperationException) { }
        if (child.HasExited) throw new Exception("Unexpected exit during identity check");
        ProcessInspection.End(row);
        if (!child.WaitForExit(2000) || child.ExitCode != 1) throw new Exception("Test child still running");
        Console.WriteLine("PASS Process termination · dedicated child only, mismatch rejected");
    }
}
