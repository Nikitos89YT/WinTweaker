using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;

namespace WinTweaker.Services;

internal sealed record Snapshot(RegistryValueKind Kind, string Json)
{
    public bool Exists => Kind != RegistryValueKind.None;

    public static Snapshot Capture(IChangeTarget target, object? value)
    {
        var kind = value switch
        {
            null => RegistryValueKind.None,
            int => RegistryValueKind.DWord,
            long => RegistryValueKind.QWord,
            byte[] => RegistryValueKind.Binary,
            string[] => RegistryValueKind.MultiString,
            string when target is UserSetting { Kind: RegistryValueKind.ExpandString } => RegistryValueKind.ExpandString,
            string => RegistryValueKind.String,
            _ => throw new InvalidDataException("Неподдерживаемый тип.")
        };
        if (value != null && target is UserSetting key && key.Kind != kind)
            throw new InvalidDataException("Тип не совпадает с описанием настройки.");
        return new(kind, JsonSerializer.Serialize(value));
    }

    public object? Decode() => Kind switch
    {
        RegistryValueKind.None when Json == "null" => null,
        RegistryValueKind.DWord => JsonSerializer.Deserialize<int>(Json),
        RegistryValueKind.QWord => JsonSerializer.Deserialize<long>(Json),
        RegistryValueKind.String or RegistryValueKind.ExpandString => JsonSerializer.Deserialize<string>(Json),
        RegistryValueKind.Binary => JsonSerializer.Deserialize<byte[]>(Json),
        RegistryValueKind.MultiString => JsonSerializer.Deserialize<string[]>(Json),
        _ => throw new InvalidDataException()
    };

    public override string ToString() => !Exists ? L.T("Отсутствует") : $"{Kind} · " + (Decode() switch
    {
        byte[] bytes => Convert.ToHexString(bytes),
        string[] lines => string.Join(" | ", lines),
        string text => $"«{text}»",
        var number => number?.ToString()
    });
}

internal sealed record ChangeEntry(int Version, Guid Id, DateTimeOffset Time, string Feature, string Title,
    string Category, string Scope, string FollowUp, Snapshot Before, Snapshot After,
    string Apply = "Начато", string Verification = "Ожидается", string Undo = "", bool Reversible = true, long? Revision = null, DateTimeOffset? UndoTime = null,
    UnlockValue[]? Unlocks = null)
{
    [System.Text.Json.Serialization.JsonIgnore] public string DisplayTitle =>
        Feature is "DirectPlay" or "NetFx3" ? L.T("Установка ") + Feature : L.T(Title);
    [System.Text.Json.Serialization.JsonIgnore] public string DisplayCategory => L.T(Category);
    [System.Text.Json.Serialization.JsonIgnore] public string DisplayResult => L.T(Result);
    [System.Text.Json.Serialization.JsonIgnore] public string DisplayScope =>
        L.IsEnglish && Scope.StartsWith("Схема ",StringComparison.Ordinal)
        ? Scope.Replace("Схема ", "Plan ").Replace("секунды", "seconds").Replace(Title,DisplayTitle) : L.T(Scope);
    public bool CanUndo => Feature == PolicyUnlock.Feature ? Unlocks?.Any(x => x.PendingUndo) == true : Reversible && Verification != "Ошибка проверки" && Undo != "Восстановлено" && Apply != "Отменено" &&
        (Apply != "Ошибка записи" || Verification == "Значение обнаружено") &&
        (Feature != "UNLOCK-002" || Revision != null && Apply == "Записано" && Verification == "Проверено" &&
            (Undo is "" or "Ошибка отката" or "Ошибка чтения") && !Before.Exists && After.Decode() is 1);
    public string Result => Undo.Length > 0 ? Undo : Apply == "Записано" ? Verification : Apply;
}

internal sealed record HistoryList(List<ChangeEntry> Entries, int Damaged);

internal sealed partial class ChangeJournal(string directory, Func<string, IChangeTarget?> resolve)
{
    // A reader must close its file before Windows can replace or remove the snapshot.
    private static readonly Lock SnapshotGate = new();
    private string FileName(Guid id) => Path.Combine(directory, $"{id:N}.wtc");

    // Each record is independently protected for this Windows profile. No history import.
    private void Save(ChangeEntry entry)
    {
        var bytes = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(entry), entry.Id.ToByteArray(), DataProtectionScope.CurrentUser);
        if (bytes.Length > 1024 * 1024) throw new IOException("Слишком большой снимок.");
        var temp = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            lock (SnapshotGate) File.Move(temp, FileName(entry.Id), true);
        }
        finally { File.Delete(temp); }
    }

    private ChangeEntry Load(Guid id)
    {
        byte[] bytes;
        lock (SnapshotGate)
        {
            using var file = File.OpenRead(FileName(id));
            if (file.Length > 1024 * 1024) throw new InvalidDataException();
            bytes = new byte[file.Length];
            file.ReadExactly(bytes);
        }
        var row = JsonSerializer.Deserialize<ChangeEntry>(
            ProtectedData.Unprotect(bytes, id.ToByteArray(), DataProtectionScope.CurrentUser));
        if (row is not { Version: 1, Before: not null, After: not null, Feature: not null, Undo: not null }
            || row.Id != id) throw new InvalidDataException();
        if (string.IsNullOrEmpty(row.Title) || string.IsNullOrEmpty(row.Category) || row.FollowUp == null || row.Scope == null || row.Verification == null || row.Apply == null) throw new InvalidDataException();
        if (row.Feature != PolicyUnlock.Feature && row.Unlocks != null) throw new InvalidDataException();
        if (row.Feature == PolicyUnlock.Feature && (row.Unlocks is not { Length: > 0 } items ||
            items.Any(x => !PolicyUnlock.Valid(x.Id, x.Value)) || items.DistinctBy(x => x.Id).Count() != items.Length))
            throw new InvalidDataException();
        row.Before.Decode();
        row.After.Decode();
        return row;
    }

    public HistoryList List()
    {
        var rows = new List<ChangeEntry>();
        int damaged = 0;
        try
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.wtc"))
            {
                try { rows.Add(Load(Guid.ParseExact(Path.GetFileNameWithoutExtension(path), "N"))); }
                catch (Exception) { damaged++; }
            }
        }
        catch (DirectoryNotFoundException) { }
        rows.Sort((x, y) => y.Time.CompareTo(x.Time));
        return new(rows, damaged);
    }

    private ChangeResult Exclusive(Func<ChangeResult> action)
    {
        try
        {
            Directory.CreateDirectory(directory);
            using var gate = File.Open(Path.Combine(directory, "journal.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            return action();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("History", nameof(ChangeJournal), ex);
            return new(false, L.F($"Операция не подтверждена. Проверьте состояние и доступ к журналу. {ex.Message}"));
        }
    }

    public Guid BeginInstall(string feature, string state)
    {
        if (feature is not ("DirectPlay" or "NetFx3")) throw new ArgumentException(nameof(feature));
        var id = Guid.NewGuid();
        var result = Exclusive(() =>
        {
            Save(new ChangeEntry(1, id, DateTimeOffset.Now, feature, "Установка " + feature,
                "Компоненты", "Windows", "Автоматический откат недоступен",
                new(RegistryValueKind.String, JsonSerializer.Serialize(state)),
                new(RegistryValueKind.String, JsonSerializer.Serialize("Включено")), Reversible:false));
            return new(true,"");
        });
        if (!result.Success) throw new IOException(result.Message);
        return id;
    }

    public void EndInstall(Guid id, string result, string verification, string followUp)
    {
        var saved = Exclusive(() =>
        {
            var row = Load(id);
            if (row.Reversible) throw new InvalidDataException();
            Save(row with { Apply = result, Verification = verification, FollowUp = followUp });
            return new(true,"");
        });
        if (!saved.Success) throw new IOException(saved.Message);
    }

    public ChangeResult Clear() => Exclusive(() =>
    {
        var rows = List();
        if (rows.Entries.Any(r => r.Feature == "UNLOCK-002" && r.Undo != "Восстановлено" && r.Undo != "Конфликт")
            && resolve("UNLOCK-002")?.Read() is 1)
            return new(false, "Сначала восстановите свою тестовую блокировку Диспетчера задач.");
        foreach (var path in Directory.EnumerateFiles(directory, "*.wtc"))
            if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _)) lock (SnapshotGate) File.Delete(path);
        return new(true, "История очищена.");
    });

    public ChangeResult Apply(IChangeTarget target, object? expected, object? desired) => Exclusive(() =>
    {
        if (PolicyUnlock.Targets.ContainsKey(target.Id)) return Conflict;
        var before = Snapshot.Capture(target, target.Read());
        if (before != Snapshot.Capture(target, expected)) return Conflict;
        var after = Snapshot.Capture(target, desired);
        if (after == before) return new(false, "Изменение не требуется.");
        if (target is UserSetting && target.Id != "UNLOCK-002")
            target.Validate(before.Decode(), true);
        target.Validate(desired, false);
        var row = new ChangeEntry(1, Guid.NewGuid(), DateTimeOffset.Now, target.Id, target.Title,
            target.Category, target.Scope, target.FollowUp, before, after);
        Save(row);
        return Execute(target, row, false);
    });

    public bool IsPolicy(Guid id) => Load(id).Feature == "UNLOCK-002";

    public ChangeResult Restore(Guid id) => Exclusive(() =>
    {
        var row = Load(id);
        if (row.Feature == PolicyUnlock.Feature) return RestoreUnlocks(row);
        var target = resolve(row.Feature);
        if (PolicyUnlock.Targets.ContainsKey(row.Feature) || !row.CanUndo || target == null || target.Scope != row.Scope ||
            Snapshot.Capture(target, row.Before.Decode()) != row.Before ||
            Snapshot.Capture(target, row.After.Decode()) != row.After)
            return new(false, "Откат недоступен для этой записи.");
        bool conflict;
        try { conflict = Snapshot.Capture(target, target.Read()) != row.After || target.Revision() != row.Revision; }
        catch (Exception ex)
        {
            Save(row with { Undo = "Ошибка чтения" });
            return new(false, L.T("Не удалось проверить текущее состояние. ") + ex.Message);
        }
        if (conflict)
        {
            Save(row with { Undo = "Конфликт" });
            return Conflict;
        }
        try { target.Validate(row.Before.Decode(), true); }
        catch (Exception ex)
        {
            Save(row with { Undo = "Ошибка отката" });
            return new(false, L.T("Откат заблокирован. ") + ex.Message);
        }
        row = row with { Undo = "Откат начат" };
        Save(row);
        return Execute(target, row, true);
    });

    private static ChangeResult Conflict => new(false,
        "Конфликт. Параметр изменился. Запись отменена. Обновите страницу и проверьте текущее значение вручную.");

    private ChangeResult Execute(IChangeTarget target, ChangeEntry row, bool restoring)
    {
        var expected = restoring ? row.After : row.Before;
        var desired = restoring ? row.Before : row.After;
        var written = false;
        var attempted = false;
        ChangeResult result;
        try
        {
            if (Snapshot.Capture(target, target.Read()) != expected || restoring && target.Revision() != row.Revision)
            {
                row = restoring ? row with { Undo = "Конфликт" } : row with { Apply = "Отменено" };
                result = Conflict;
            }
            else
            {
                attempted = true;
                target.Write(desired.Decode());
                written = true;
                if (Snapshot.Capture(target, target.Read()) != desired)
                    throw new IOException("Прочитанное значение отличается от ожидаемого.");
                var revision = target.Revision();
                if (target.Id == "UNLOCK-002" && !restoring && revision == null)
                    throw new IOException("Не удалось подтвердить происхождение тестовой записи.");
                row = restoring ? row with { Undo = "Восстановлено", UndoTime = DateTimeOffset.Now }
                    : row with { Apply = "Записано", Verification = "Проверено", Revision = revision };
                result = new(true, L.T(restoring ? "Восстановлено. " : "Применено и проверено. ") + L.T(target.FollowUp));
            }
        }
        catch (Exception ex)
        {
            bool observed = false;
            if (attempted && !written && !restoring)
            {
                try { observed = Snapshot.Capture(target, target.Read()) == desired; }
                catch { /* Preserve the original write error. */ }
            }
            row = restoring ? row with { Undo = "Ошибка отката" } :
                row with { Apply = written ? "Записано" : attempted ? "Ошибка записи" : "Отменено",
                    Verification = written ? "Ошибка проверки" : observed ? "Значение обнаружено" : "Не проверено" };
            ErrorLog.Write("History", nameof(Execute), ex);
            result = new(false, $"{row.DisplayResult}. {L.T(ex.Message)}");
        }
        Save(row);
        return result;
    }
}