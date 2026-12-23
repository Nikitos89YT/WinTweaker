namespace WinTweaker.Services;

internal sealed record PendingAction(ChangeEntry Entry)
{
    public string Description => $"{Entry.UndoTime ?? Entry.Time:g} · {L.T(Entry.FollowUp)} · {Entry.DisplayTitle} ({Entry.Feature})";

    // The v1 journal stores instructions in Russian. Do not clear on app restart:
    // uptime and a new Explorer process alone do not prove that the effect took hold.
    internal static IEnumerable<PendingAction> From(IEnumerable<ChangeEntry> rows) =>
        rows.Where(r => (r.Undo == "Восстановлено" || r.Apply == "Записано" && r.Verification == "Проверено" ||
                !r.Reversible && r.Apply == "Ожидает перезагрузки") &&
                (r.FollowUp.StartsWith("Перезапустите Проводник", StringComparison.Ordinal) ||
                 r.FollowUp.StartsWith("Выйдите из учётной записи", StringComparison.Ordinal) ||
                 r.FollowUp.Contains("войдите в Windows повторно", StringComparison.Ordinal) ||
                 r.FollowUp.StartsWith("Перезагрузите Windows", StringComparison.Ordinal)))
            .OrderByDescending(r => r.UndoTime ?? r.Time).Select(r => new PendingAction(r));
}
