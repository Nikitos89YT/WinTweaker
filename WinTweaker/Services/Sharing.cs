using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace WinTweaker.Services;

internal static class Sharing
{
    internal static string Report(IEnumerable<HardwareSection> sections) =>
        string.Join("\r\n\r\n", sections.Select(s => L.T(s.Title) + "\r\n" +
            string.Join("\r\n", s.Lines.Where(x => x.Share != "").Select(x =>
                $"  {L.T(x.Label)} — {L.T(x.Share ?? x.Value).ReplaceLineEndings("\r\n    ")}"))));

    internal static void Copy(string text)
    {
        try
        {
            Clipboard.SetText(text);
            AppDialogs.Show(L.T("Скопировано в буфер обмена."), "WinTweaker", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { Failure(ex); }
    }

    internal static async Task Export(string text, string name)
    {
        var dialog = new SaveFileDialog { FileName = name, Filter = "TXT (*.txt)|*.txt", DefaultExt = ".txt", OverwritePrompt = true };
        if (dialog.ShowDialog() != true) return;
        try
        {
            await File.WriteAllTextAsync(dialog.FileName, text, System.Text.Encoding.UTF8);
            AppDialogs.Show(L.T("Отчёт сохранён."), "WinTweaker", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { Failure(ex); }
    }

    internal static void Failure(Exception ex)
    {
        ErrorLog.Write("IO", nameof(Sharing), ex);
        AppDialogs.Show(L.T("Не удалось сохранить данные. Проверьте доступ и повторите попытку."), "WinTweaker", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}

public static partial class SystemInfoService
{
    // Query only the status of Windows licenses. Multiple SKUs may coexist.
    internal static string LicenseStatus(HardwareTable table)
    {
        var states = table.Rows.Select(row => row.Number("LicenseStatus")).Distinct().ToArray();
        if (states.Contains(1UL)) return "Лицензирована";
        return states.Length == 1 ? states[0] switch
        {
            0 => "Без лицензии", 2 or 3 or 4 or 6 => "Льготный период", 5 => "Режим уведомлений", _ => table.Missing
        } : table.Missing;
    }

    private static HardwareSection Regional(CancellationToken token)
    {
        var status = Query("SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND LicenseIsAddon=FALSE",
            "LicenseStatus", token, timeout: 5);
        var region = RegionInfo.CurrentRegion;
        return new(L.T("Регион и лицензия"), [
            new(L.T("Язык интерфейса Windows"), CultureInfo.CurrentUICulture.Name, ""),
            new(L.T("Регион"), region.TwoLetterISORegionName, ""),
            new(L.T("Часовой пояс"), TimeZoneInfo.Local.Id, ""),
            new(L.T("Лицензия Windows"), L.T(LicenseStatus(status)))
        ]);
    }
}
