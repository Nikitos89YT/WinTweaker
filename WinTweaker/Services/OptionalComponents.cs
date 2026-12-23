using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using Microsoft.Win32;

namespace WinTweaker.Services;

internal sealed record OptionalFeature(string Name, string Caption, ulong? State)
{
    public string Status => L.T(RawStatus);
    internal string RawStatus => State switch
    {
        1 => "Включено", 2 => "Выключено", 3 => "Отсутствует", _ => "Неизвестно"
    };
    public bool CanInstall => State is 2 or 3 && OptionalComponents.Allowed(Name, Environment.OSVersion.Version.Build);
}

internal sealed record FeatureResult(string Result, string Verification, string Next)
{
    public override string ToString() => $"{L.T(Result)} · {L.T(Verification)}\n{L.T(Next)}";
}

internal static class OptionalComponents
{
    private static readonly SemaphoreSlim InstallGate = new(1, 1);
    internal static bool Allowed(string name, int build) =>
        build >= 10240 && (name == "DirectPlay" || name == "NetFx3" && build < 28000);

    internal static Task<OptionalFeature[]> ReadAsync(CancellationToken token) => Task.Run(() =>
    {
        var data = SystemInfoService.Query("Win32_OptionalFeature", "Name,Caption,InstallState", token, timeout: 15);
        if (data.Error != null) throw new IOException(data.Error);
        return data.Rows.Where(r => r.Get("Name") != null)
            .Select(r => new OptionalFeature(r.Text("Name"), r.Get("Caption") ?? r.Text("Name"), r.Number("InstallState")))
            .OrderBy(f => f.Caption).ToArray();
    }, token).WaitAsync(TimeSpan.FromSeconds(20), token);

    internal static string StandaloneState()
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
            using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5");
            return key?.GetValue("Install") is 1 ? "Установлен" : "Установка не обнаружена";
        }
        catch { return "Ошибка чтения сведений об установке"; }
    }

    internal static FeatureResult Evaluate(int code, OptionalFeature? observed)
    {
        var verification = observed == null ? "Состояние не подтверждено" : "Повторное чтение — " + observed.RawStatus;
        if (code == 3010) return new("Ожидает перезагрузки", verification, "Перезагрузите Windows вручную и обновите список.");
        if (code != 0) return new($"Ошибка DISM 0x{code:X8}", verification,
            "Проверьте источник компонентов Windows и журнал DISM.");
        if (observed?.State != 1) return new("Включение не подтверждено", verification, "Обновите список и проверьте состояние Windows.");
        return new("Включено", "Проверено", "DISM не запросил перезагрузку.");
    }

    internal static async Task<string> InstallAsync(OptionalFeature selected, IProgress<string> progress, CancellationToken token)
    {
        if (!selected.CanInstall) return "Компонент недоступен для установки.";
        if (!await InstallGate.WaitAsync(0, token)) return "Дождитесь завершения текущей установки.";
        try
        {
            var before = (await ReadAsync(token)).SingleOrDefault(f => f.Name == selected.Name);
            if (before != selected || !before.CanInstall) return "Состояние изменилось. Обновите список.";
            token.ThrowIfCancellationRequested();
            Guid id = await ChangeHistory.BeginInstallAsync(before.Name, before.RawStatus);
            FeatureResult outcome;
            try
            {
                token.ThrowIfCancellationRequested();
                progress.Report(L.F($"Установка {before.Name} · ожидание DISM. Не закрывайте приложение."));
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "dism.exe"))
                {
                    WorkingDirectory = Environment.SystemDirectory, UseShellExecute = true, Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                    Arguments = $"/Online /Enable-Feature /FeatureName:{before.Name} /All /NoRestart /Quiet"
                };
                // Once servicing has started, never kill DISM on navigation or timeout.
                using var process = await Task.Run(() => Process.Start(start), token) ?? throw new IOException();
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(30));
                progress.Report(L.T("Повторная проверка состояния…"));
                OptionalFeature? actual;
                try { actual = (await ReadAsync(default)).SingleOrDefault(f => f.Name == before.Name); }
                catch { actual = null; }
                outcome = Evaluate(process.ExitCode, actual);
            }
            catch (TimeoutException)
            {
                outcome = new("Истекло время ожидания", "Не проверено", "DISM может продолжать работу. Дождитесь завершения перед повторной попыткой.");
            }
            catch (Exception ex) when (ex is Win32Exception { NativeErrorCode: 1223 } or OperationCanceledException)
            {
                outcome = new("Отменено", "Установка не начата", "Дополнительных действий нет.");
            }
            catch (Exception ex)
            {
                outcome = new($"Ошибка 0x{ex.HResult:X8}", "Не проверено", "Обновите список и проверьте журнал DISM.");
            }
            try { await ChangeHistory.EndInstallAsync(id, outcome.Result, outcome.Verification, outcome.Next); }
            catch { return L.F($"{outcome}\nОшибка записи результата в журнал. Проверьте историю."); }
            return outcome.ToString();
        }
        finally { InstallGate.Release(); }
    }

    internal static Task<string> CrashesAsync(CancellationToken token) => Task.Run(() =>
    {
        var events = new List<string>();
        var query = new EventLogQuery("Application", PathType.LogName,
            "*[System[(Provider[@Name='Application Error'] and EventID=1000) or (Provider[@Name='Application Hang'] and EventID=1002)]]")
            { ReverseDirection = true };
        using var reader = new EventLogReader(query);
        while (events.Count < 20)
        {
            token.ThrowIfCancellationRequested();
            using var item = reader.ReadEvent(TimeSpan.FromSeconds(2));
            if (item == null) break;
            var app = item.Properties.FirstOrDefault()?.Value as string;
            // Display only the executable name. Do not copy payloads, paths or command lines.
            string label = app is { Length: <= 128 } && app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && app.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? app : L.T("Приложение");
            events.Add($"{item.TimeCreated:g} · {label} · {L.T(item.Id == 1000 ? "сбой" : "зависание")} ({item.Id})");
        }
        return events.Count == 0 ? L.T("В журнале нет доступных записей.") : string.Join("\n", events);
    }, token).WaitAsync(TimeSpan.FromSeconds(10), token);
}