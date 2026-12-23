using System.Windows;
using WinTweaker.Services;

namespace WinTweaker.Pages;

internal static class ExplorerRestart
{
    private static bool running;

    public static async Task ConfirmAsync()
    {
        if (running)
        {
            AppDialogs.Show(L.T("Дождитесь завершения перезапуска."), L.T("Проводник"));
            return;
        }
        if (AppDialogs.Show(L.T("Рабочий стол и панель задач временно исчезнут. Окна Проводника могут закрыться. " +
            "Дождитесь окончания копирования, перемещения и удаления файлов, иначе эти операции могут прерваться.\n\n" +
            "Перезапустить Проводник в текущем сеансе?"), L.T("Перезапуск Проводника"), MessageBoxButton.OKCancel,
            MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        running = true;
        try
        {
            await Task.Run(SystemTweaksService.RestartExplorer);
            AppDialogs.Show(L.T("Перезапуск Проводника подтверждён."), L.T("Проводник"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppDialogs.Show(string.Format(L.T("Не удалось подтвердить перезапуск. {0}" +
                "\n\nЕсли рабочий стол не вернулся, откройте Диспетчер задач (Ctrl+Shift+Esc) и запустите explorer.exe через «Запустить новую задачу»."), L.T(ex.Message)),
                L.T("Проводник"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { running = false; }
    }
}
