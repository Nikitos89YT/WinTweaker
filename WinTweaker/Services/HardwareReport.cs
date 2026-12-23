using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace WinTweaker.Services;

internal static class HardwareReport
{
    private static bool _busy;

    internal static async Task CreateAsync()
    {
        if (_busy) return;
        var dialog = new SaveFileDialog
        {
            Title = L.T("Отчёт Windows об аккумуляторе и истории использования ПК"),
            FileName = $"battery-report-{DateTime.Now:yyyyMMdd-HHmmss}.html",
            DefaultExt = ".html",
            Filter = L.T("Отчёт HTML|*.html"),
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog() != true) return;
        var destination = dialog.FileName;
        if (!string.Equals(Path.GetExtension(destination), ".html", StringComparison.OrdinalIgnoreCase) ||
            destination.StartsWith(@"\\") || destination.AsSpan(2).Contains(':'))
        {
            AppDialogs.Show(L.T("Выберите локальный файл с расширением .html."), L.T("Отчёт Windows"));
            return;
        }

        _busy = true;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await Task.Run(() => GenerateAsync(destination, timeout.Token));
            if (AppDialogs.Show(L.F($"Файл сохранён.\n{destination}\n\nОткрыть отчёт в браузере?"),
                L.T("Отчёт Windows"), MessageBoxButton.OKCancel, MessageBoxImage.Information,
                MessageBoxResult.Cancel) == MessageBoxResult.OK)
                Process.Start(new ProcessStartInfo(destination) { UseShellExecute = true })?.Dispose();
        }
        catch (OperationCanceledException) { AppDialogs.Show(L.T("Превышено время ожидания отчёта."), L.T("Отчёт Windows")); }
        catch (Exception e) { AppDialogs.Show(e.Message, L.T("Отчёт Windows"), MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { _busy = false; }
    }

    private static async Task GenerateAsync(string destination, CancellationToken token)
    {
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".battery-{Guid.NewGuid():N}.html");
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                ArgumentList = { "/batteryreport", "/output", temporary }
            };
            using var process = Process.Start(start) ?? throw new IOException(L.T("Не удалось запустить powercfg."));
            try { await process.WaitForExitAsync(token); }
            catch (OperationCanceledException)
            {
                try { process.Kill(); await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)); }
                catch { }
                throw;
            }
            if (process.ExitCode != 0 || !File.Exists(temporary) || new FileInfo(temporary).Length == 0)
                throw new IOException(L.F($"Windows не создала отчёт. Код powercfg — {process.ExitCode}. Проверьте доступ к папке и поддержку аккумулятора."));
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}