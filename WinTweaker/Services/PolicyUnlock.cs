using Microsoft.Win32;
using System.IO;

namespace WinTweaker.Services;

internal sealed record UnlockValue(string Id, int Value, string Status = "Ожидается")
{
    internal bool PendingUndo => Status is "Записано" or "Начато" or "Ошибка отката" or "Ошибка проверки";
    internal string Label => $"{Id} · {L.T(PolicyUnlock.Targets[Id].Title)}";
    internal string Preview => $"{Label}\n{PolicyUnlock.Targets[Id].Scope} · DWORD {Value} → {L.T("Отсутствует")}";
}

internal static class PolicyUnlock
{
    internal const string Feature = "UNLOCK-HKCU";
    internal const string FollowUp = "Некоторые изменения вступят в силу при следующем входе в Windows.";

    // Only named HKCU shell settings. Never accept a registry path from the journal.
    internal static readonly Dictionary<string, UserSetting> Targets = UserRestriction.All
        .Where(r => r.Id is "POL-01" or "POL-05" or "POL-06" or "POL-08" or "POL-09" or "POL-10"
            or "POL-11" or "POL-13" or "POL-14" or "POL-15" or "POL-16" or "POL-17" or "POL-18"
            or "POL-19" or "POL-20" or "POL-22" or "POL-25" or "POL-28")
        .ToDictionary(r => r.Id, r => new UserSetting(r.Id, r.Title, "Unlocker", r.Path, r.ValueName,
            RegistryValueKind.DWord, FollowUp, (value, restoring) =>
            {
                PolicySettings.RequireLocal();
                if (restoring ? value is not int n || !Valid(r.Id, n) : value != null)
                    throw new InvalidDataException();
                if (PolicyDiagnostics.Read(r, PolicyScope.HKLM, default).Kind != null)
                    throw new InvalidOperationException(L.T("Системная область. Доступен только просмотр."));
                using var key = Registry.CurrentUser.OpenSubKey(r.Path, writable: true);
                if (key == null) throw new UnauthorizedAccessException();
            }));

    internal static bool Valid(string id, int value) =>
        Targets.ContainsKey(id) && (value == 1 || id == "POL-08" && value is > 0 and <= 0x03ffffff);

    internal static UnlockValue[] Plan(List<PolicyFinding> findings, Func<string,IChangeTarget?> resolve, CancellationToken token = default)
    {
        var result = new List<UnlockValue>();
        var blocked = findings.Where(x => x.Scope == PolicyScope.HKLM && x.State != PolicyState.Missing)
            .Select(x => x.Rule.Id).ToHashSet();
        foreach (var row in findings)
        {
            token.ThrowIfCancellationRequested();
            if (blocked.Contains(row.Rule.Id) || row.Scope != PolicyScope.HKCU || row.Conflict || row.State != PolicyState.Restricted ||
                row.Flag is not int flag || !Valid(row.Rule.Id, flag)) continue;
            try
            {
                var target = resolve(row.Rule.Id);
                if (target == null) continue;
                target.Validate(null, false);
                if (Equals(target.Read(), flag)) result.Add(new(row.Rule.Id, flag));
            }
            catch (Exception) { /* Unverified source, type or access: diagnostic only. */ }
        }
        return result.ToArray();
    }

    internal static bool Cleared(string id, List<PolicyFinding>? findings)
    {
        if (findings == null) return false;
        var rows = findings.Where(r => r.Rule.Id == id).ToArray();
        return rows.Any(r => r.Scope == PolicyScope.HKCU) &&
            rows.All(r => !r.Conflict && r.State == PolicyState.Missing) &&
            (rows[0].Rule.Scope != PolicyScope.Both || rows.Any(r => r.Scope == PolicyScope.HKLM));
    }
}
