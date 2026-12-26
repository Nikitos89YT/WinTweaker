using System.IO;

namespace WinTweaker.Services;

internal static class ChangeHistory
{
    private static IChangeTarget? Resolve(string id) =>
        PolicyUnlock.Targets.GetValueOrDefault(id) as IChangeTarget ??
        ExplorerSettings.All.Concat(PolicySettings.All).SingleOrDefault(t => t.Id == id)
        ?? PowerSettings.Resolve(id);

    private static readonly ChangeJournal Journal = new(
        Path.Combine(SettingsService.SettingsDirectory,"History"), Resolve);

    internal static Task<UnlockValue[]> PlanAsync(List<PolicyFinding> findings, CancellationToken token) =>
        Task.Run(() => PolicyUnlock.Plan(findings, Resolve, token), token);

    internal static Task<ChangeResult> PrepareAsync(Guid id, UnlockValue[] plan) =>
        Task.Run(() => Journal.PrepareUnlock(id, plan));

    internal static Task<ChangeResult> FinishAsync(Guid id, UnlockValue[] plan, bool confirmed) =>
        Task.Run(() => Journal.FinishUnlock(id, plan, confirmed));

    internal static Task<Guid> BeginInstallAsync(string feature, string currentState) =>
        Task.Run(() => Journal.BeginInstall(feature, currentState));
    internal static Task EndInstallAsync(Guid id, string result, string verification, string followUp) =>
        Task.Run(() => Journal.EndInstall(id, result, verification, followUp));

    internal static Task<ChangeResult> ApplyAsync(IChangeTarget target, object? expected, object? desired) =>
        Task.Run(() => Resolve(target.Id) is { } allowed && allowed.Scope == target.Scope
            ? Journal.Apply(allowed, expected, desired)
            : new ChangeResult(false, L.T("Параметр недоступен.")));
    internal static Task<ChangeResult> RestoreAsync(Guid id) => Task.Run(() =>
    {
        bool policy;
        try { policy = Journal.IsPolicy(id); }
        catch (Exception ex) { ErrorLog.Write("History",nameof(RestoreAsync),ex); return new ChangeResult(false, L.T("Снимок недоступен. Обновите журнал.")); }
        var result = Journal.Restore(id);
        if (!result.Success || !policy) return result;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var scan = PolicyDiagnostics.Scan(timeout.Token);
            var pair = scan.Where(r => r.Rule.Id == "POL-01").ToArray();
            if (pair.Length == 2 && pair.All(r => r.State == PolicyState.Missing))
                return result;
        }
        catch (Exception) { }
        return new ChangeResult(false, L.T("Запись изменена. Повторная диагностика не подтвердила отсутствие ограничений."));
    });
    internal static Task<HistoryList> ListAsync() => Task.Run(Journal.List);
    internal static Task<ChangeResult> ClearAsync() => Task.Run(Journal.Clear);
    internal static Task<Guid?> FindAsync(string featureId) => Task.Run<Guid?>(() =>
    {
        var candidate = Journal.List().Entries.FirstOrDefault(e => e.Feature == featureId);
        return candidate is { CanUndo:true, Revision:not null } && candidate.Revision == Resolve(featureId)?.Revision()
            ? candidate.Id : null;
    });
}
