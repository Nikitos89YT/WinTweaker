using Microsoft.Win32;
using System.IO;
using System.Text.Json;

namespace WinTweaker.Services;

internal sealed partial class ChangeJournal
{
    internal ChangeResult PrepareUnlock(Guid id, UnlockValue[] plan) => Exclusive(() =>
    {
        if (plan.Length == 0 || plan.DistinctBy(x => x.Id).Count() != plan.Length || File.Exists(FileName(id)))
            return Conflict;
        foreach (var item in plan)
        {
            if (!PolicyUnlock.Valid(item.Id, item.Value) || item.Status != "Ожидается" ||
                resolve(item.Id) is not { } target) return Conflict;
            try
            {
                target.Validate(null, false);
                if (!Equals(target.Read(), item.Value)) return Conflict;
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Unlocker", "Prepare", ex);
                return new(false, L.T("Права или источник изменились. Обновите диагностику."));
            }
        }
        var values = plan.Select(x => $"{x.Id} · {PolicyUnlock.Targets[x.Id].Name} = DWORD {x.Value}").ToArray();
        Save(new ChangeEntry(1, id, DateTimeOffset.Now, PolicyUnlock.Feature,
            plan.Length == 1 ? PolicyUnlock.Targets[plan[0].Id].Title : "Разблокировка ограничений",
            "Unlocker", "HKCU", PolicyUnlock.FollowUp,
            new(RegistryValueKind.MultiString, JsonSerializer.Serialize(values)),
            new(RegistryValueKind.None, "null"), Apply:"Ожидается", Unlocks:plan));
        return new(true, "");
    });

    internal ChangeResult FinishUnlock(Guid id, UnlockValue[] plan, bool confirmed) => Exclusive(() =>
    {
        var row = Load(id);
        if (row.Feature != PolicyUnlock.Feature || row.Apply != "Ожидается" ||
            !row.Unlocks!.SequenceEqual(plan) || plan.Any(x => x.Status != "Ожидается")) return Conflict;
        if (!confirmed)
        {
            lock (SnapshotGate) File.Delete(FileName(id));
            return new(false, "");
        }

        row = row with { Apply = "Начато" };
        var items = row.Unlocks!;
        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            var target = resolve(item.Id) ?? throw new InvalidDataException();
            string status;
            try
            {
                target.Validate(null, false);
                status = Equals(target.Read(), item.Value) ? "Начато" : "Отменено";
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Unlocker", "Validate", ex);
                status = "Ошибка чтения";
            }
            if (status == "Начато")
            {
                // A crash after deletion must leave a recoverable record for this item only.
                items[i] = item with { Status = status };
                Save(row);
                bool attempted = false;
                try
                {
                    if (!Equals(target.Read(), item.Value)) status = "Отменено";
                    else
                    {
                        attempted = true;
                        target.Write(null);
                        target.Validate(null, false);
                        status = target.Read() == null ? "Записано" : "Ошибка записи";
                    }
                }
                catch (Exception ex) when (!attempted)
                {
                    ErrorLog.Write("Unlocker", "Read", ex);
                    status = "Ошибка чтения";
                }
                catch (Exception ex)
                {
                    ErrorLog.Write("Unlocker", "Write", ex);
                    status = "Ошибка проверки";
                    try { if (target.Read() != null) status = "Ошибка записи"; }
                    catch { /* Leave the uncertain item available for guarded recovery. */ }
                }
            }
            items[i] = plan[i] = item with { Status = status };
            Save(row);
        }
        bool ok = items.All(x => x.Status == "Записано");
        Save(row with { Apply = ok ? "Записано" : "Есть пропуски или ошибки",
            Verification = ok ? "Проверено" : "Не проверено" });
        return new(ok, "");
    });

    private ChangeResult RestoreUnlocks(ChangeEntry row)
    {
        if (!row.CanUndo) return new(false, L.T("Откат недоступен для этой записи."));
        var items = row.Unlocks!;
        int restored = 0, failed = 0;
        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            if (!item.PendingUndo) continue;
            try
            {
                var target = resolve(item.Id) ?? throw new InvalidDataException();
                target.Validate(item.Value, true);
                if (target.Read() != null) throw new InvalidOperationException(L.T("Конфликт"));
                target.Write(item.Value);
                if (!Equals(target.Read(), item.Value)) throw new IOException();
                items[i] = item with { Status = "Восстановлено" };
                restored++;
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Unlocker", "Restore", ex);
                items[i] = item with { Status = "Ошибка отката" };
                failed++;
            }
            Save(row);
        }
        Save(row with { Undo = failed == 0 ? "Восстановлено" : "Ошибка отката", UndoTime = DateTimeOffset.Now });
        return new(failed == 0, L.F($"Восстановлено: {restored}. Ошибок или конфликтов: {failed}. ") + L.T(row.FollowUp));
    }
}
