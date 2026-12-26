using Microsoft.Win32;
using System.IO;
using WinTweaker.Services;

static class PolicyChecks
{
    private static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
        Console.WriteLine($"PASS Unlocker {label}");
    }

    private static void UnlockChecks()
    {
        var dir = Path.Combine(SettingsService.SettingsDirectory, "UnlockChecks");
        var targets = UserRestriction.All.ToDictionary(x => x.Id, x => new TestTarget
            { Id = x.Id, Value = x.Id == "POL-08" ? 5 : 1 });
        TestTarget? Resolve(string id) => targets.GetValueOrDefault(id);
        var journal = new ChangeJournal(dir, Resolve);
        List<PolicyFinding> Scan() => PolicyDiagnostics.Scan(default, (rule, scope, _) =>
            scope == PolicyScope.HKCU && targets[rule.Id].Read() is int n
                ? new(RegistryValueKind.DWord, n) : new());
        UnlockValue[] Plan() => PolicyUnlock.Plan(Scan(), Resolve);
        try
        {
            PolicyUnlock.Plan(Scan(), Resolve, new CancellationToken(true));
            throw new Exception("Cancelled plan completed");
        }
        catch (OperationCanceledException) { Check(true, "cancel before checking targets"); }
        var all = Plan();
        Check(all.Length == 18 && all.All(x => x.Id is not ("F401" or "F402" or "POL-07" or "POL-02")),
            "allowlist and diagnostic-only rules");
        var task = targets["POL-01"];
        task.Deny = true;
        Check(Plan().Length == 17, "management guard denies planning");
        Check(!journal.PrepareUnlock(Guid.NewGuid(), [new(task.Id,1)]).Success && task.Value is 1,
            "management guard denies snapshot");
        task.Deny = false;
        Check(!journal.PrepareUnlock(Guid.NewGuid(), [new("POL-02",1)]).Success &&
            !journal.PrepareUnlock(Guid.NewGuid(), [new("POL-08",0x04000000)]).Success &&
            !journal.PrepareUnlock(Guid.NewGuid(), [new("POL-01",2)]).Success, "reject unsupported rules and flags");
        task.BlockRead = true;
        Check(Plan().Length == 17, "access denied during scan");
        task.BlockRead = false;
        var machine = PolicyDiagnostics.Scan(default, (_, _, _) => new(RegistryValueKind.DWord, 1));
        Check(!PolicyUnlock.Plan(machine, Resolve).Any(x => x.Id == task.Id), "machine restriction");
        UnlockValue[] one = [all.Single(x => x.Id == task.Id)];
        var id = Guid.NewGuid();
        Check(journal.PrepareUnlock(id, one).Success && !journal.FinishUnlock(id, one, false).Success &&
            task.Value is 1 && journal.List().Entries.Count == 0, "cancel before mutation");
        Check(journal.PrepareUnlock(id, one).Success && !journal.List().Entries.Single().CanUndo,
            "protected snapshot before consent");
        task.Deny = true;
        Check(!journal.FinishUnlock(id, one, true).Success && task.Value is 1 &&
            !journal.List().Entries.Single().CanUndo, "managed after consent blocked");
        task.Deny = false;
        id = Guid.NewGuid();
        one = [new(task.Id,1)];
        Check(journal.PrepareUnlock(id, one).Success, "snapshot before read failure");
        task.ReadsLeft = 1;
        Check(!journal.FinishUnlock(id, one, true).Success && task.Value is 1 &&
            !journal.List().Entries.Single(x => x.Id == id).CanUndo, "no undo when final read fails before write");
        task.ReadsLeft = int.MaxValue;
        id = Guid.NewGuid();
        one = [new(task.Id,1)];
        Check(journal.PrepareUnlock(id, one).Success && journal.FinishUnlock(id, one, true).Success &&
            PolicyUnlock.Cleared(task.Id, Scan()) && !Plan().Any(x => x.Id == task.Id) &&
            !PolicyUnlock.Cleared(task.Id, null), "external task manager value, rescan, absent value");
        Check(!PolicyUnlock.Cleared(task.Id, Scan().Where(r => r.Scope != PolicyScope.HKLM).ToList()),
            "incomplete post-scan cannot confirm success");
        task.Value = 0;
        Check(!journal.Restore(id).Success && task.Value is 0, "restore conflict preserved");
        task.Value = null;
        Check(journal.Restore(id).Success && task.Value is 1 && !PolicyUnlock.Cleared(task.Id, Scan()),
            "individual undo and renewed restriction");
        var batch = Plan();
        id = Guid.NewGuid();
        int before = journal.List().Entries.Count;
        Check(journal.PrepareUnlock(id, batch).Success && journal.FinishUnlock(id, batch, true).Success &&
            journal.List().Entries.Count == before + 1 && Plan().Length == 0, "18 changes, one history entry");
        var restarted = new ChangeJournal(dir, Resolve);
        Check(restarted.Restore(id).Success && targets["POL-08"].Value is 5 && Plan().Length == 18 &&
            !restarted.Restore(id).Success, "batch undo after reload, exact mask, no replay");

        id = Guid.NewGuid();
        batch = Plan();
        Check(journal.PrepareUnlock(id, batch).Success, "partial batch snapshot");
        targets["POL-05"].Fail = true;
        targets["POL-06"].Value = null;
        targets["POL-09"].Ignore = true;
        Check(!journal.FinishUnlock(id, batch, true).Success && batch.Count(x => x.Status == "Записано") == 15 &&
            batch.Count(x => x.Status == "Отменено") == 1 && batch.Count(x => x.Status == "Ошибка записи") == 2 &&
            !PolicyUnlock.Cleared("POL-09", Scan()), "partial failure, skipped, verification mismatch");
        task.Deny = true;
        Check(!journal.Restore(id).Success && task.Value == null && targets["POL-08"].Value is 5 &&
            targets["POL-06"].Value == null, "partial undo, skipped missing policy untouched");
        task.Deny = false;
        Check(journal.Restore(id).Success && task.Value is 1, "retry only pending undo");
    }

    public static void Run()
    {
        const RegistryValueKind dword = RegistryValueKind.DWord;
        var rows = PolicyDiagnostics.Scan(default, (rule, scope, _) => rule.Id switch
        {
            "POL-01" when scope == PolicyScope.HKCU => new(dword, 1),
            "POL-02" => new(dword, scope == PolicyScope.HKCU ? 0 : 1),
            "POL-03" => new(dword, 2),
            "POL-04" => throw new UnauthorizedAccessException(),
            "POL-05" => new(RegistryValueKind.String),
            "POL-06" => throw new PlatformNotSupportedException(),
            "POL-07" => new(dword, 5),
            "POL-08" => new(dword, -1),
            "POL-09" => throw new System.IO.IOException(),
            "F401" when scope == PolicyScope.HKCU => new(dword, 1, ["pwsh.exe"]),
            "F402" => new(Items: ["test.exe"]),
            _ => new()
        });
        PolicyFinding Get(string id, PolicyScope source = PolicyScope.HKCU) =>
            rows.Single(r => r.Rule.Id == id && r.Scope == source);
        Check(rows.Count == 37 && Enumerable.Range(1,28).All(n => rows.Any(r => r.Rule.Id == $"POL-{n:00}")),
            "28 policy IDs and all scoped rows");
        var user = Get("POL-01");
        var machine = Get("POL-01", PolicyScope.HKLM);
        Check(user.State == PolicyState.Restricted && machine.State == PolicyState.Missing && !user.Conflict, "separate scopes");
        Check(Get("POL-02").State == PolicyState.Disabled && rows.Count(r => r.Conflict) == 2, "conflict and zero");
        Check(Get("POL-03").State == PolicyState.Restricted && Get("POL-04").State == PolicyState.Denied, "access denied");
        Check(Get("POL-05").State == PolicyState.Unknown && Get("POL-06").State == PolicyState.Unsupported &&
              Get("POL-09").State == PolicyState.Error, "type, platform, I/O failure");
        Check(Get("POL-07").Detail.Contains("A:, C:") && Get("POL-08").State == PolicyState.Unknown, "drive masks");
        Check(Get("F401").Detail.Contains("pwsh.exe") && Get("F402", PolicyScope.HKLM).State == PolicyState.Detected &&
              !PolicyDiagnostics.SafeImage("file.exe --token=x").Contains("token"), "applications and redaction");
        var partial = PolicyDiagnostics.Scan(default, (_, _, _) => new(Items: ["app.exe"], Denied: 1))
            .Single(r => r.Rule.Id == "F402");
        Check(partial.State == PolicyState.Denied && partial.Detail.Contains("app.exe"), "partial IFEO results");
        UnlockChecks();
        var owned = Guid.NewGuid();
        Check(PolicySettings.Allowed(user, machine, null) == TestAction.None &&
              PolicySettings.Allowed(user, machine, owned) == TestAction.Restore &&
              PolicySettings.Allowed(user, machine with { State = PolicyState.Denied }, owned) == TestAction.None &&
              PolicySettings.Allowed(user with { Conflict = true }, machine, owned) == TestAction.None &&
              PolicySettings.Allowed(Get("POL-02"), machine, owned) == TestAction.None, "selective restore guard");
        Check(PolicySettings.Allowed(user with { State = PolicyState.Missing, Flag = null }, machine, null) == TestAction.Start &&
              PolicySettings.Allowed(user with { State = PolicyState.Disabled, Flag = 0 }, machine, null) == TestAction.None,
            "test cannot replace a configured value");
        try
        {
            PolicyDiagnostics.Scan(new CancellationToken(true), (_, _, _) => new());
            throw new Exception("Unlocker cancellation ignored");
        }
        catch (OperationCanceledException) { Console.WriteLine("PASS Unlocker cancellation"); }
    }
}
