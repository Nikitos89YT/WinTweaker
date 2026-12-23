using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using WinTweaker.Services;

namespace WinTweaker.Pages;

public partial class WindowsAppsPage : Page
{
    private bool busy;
    private CancellationTokenSource? pendingRead;

    public WindowsAppsPage()
    {
        InitializeComponent();
        Unloaded += (_, _) => pendingRead?.Cancel();
    }

    private void Packages_Click(object sender, RoutedEventArgs e) =>
        NavigationService?.Navigate(new InventoryPage(InventoryKind.Packages));

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (NavigationService?.CanGoBack == true) NavigationService.GoBack();
        else NavigationService?.Navigate(new ToolsPage());
    }

    private async void Page_Loaded(object sender, RoutedEventArgs e) => await RefreshAsync();
    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();
    private void Selection_Changed(object sender, SelectionChangedEventArgs e) => UpdateControls();

    private void UpdateControls()
    {
        var row = Apps.SelectedItem as WindowsAppRow;
        Apps.IsEnabled = RefreshButton.IsEnabled = !busy;
        ChangeButton.IsEnabled = !busy && row != null;
        ChangeButton.Content = row?.Installed == false ? L.T("Восстановить") : L.T("Удалить");
        StoreButton.Visibility = !busy && row?.Installed == false ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task RefreshAsync(WindowsAppRow? change = null)
    {
        if (busy) return;
        busy = true;
        UpdateControls();
        var selection = Apps.SelectedItem as WindowsAppRow;
        string? actionError = null;
        try
        {
            if (change != null)
            {
                Notice.Text = change.Installed ? L.T("Удаление…") : L.T("Восстановление из локального пакета…");
                try { await WindowsAppsService.ChangeAsync(change.App, !change.Installed); }
                catch (Exception ex) { actionError = ex.Message; }
            }
            Notice.Text = L.T("Проверка установленных приложений…");
            if (!IsLoaded) return;
            using var read = pendingRead = new CancellationTokenSource();
            var rows = await WindowsAppsService.ListAsync(read.Token);
            read.Token.ThrowIfCancellationRequested();
            Apps.ItemsSource = rows;
            Apps.SelectedItem = rows.FirstOrDefault(row => row.App == selection?.App);
            Notice.Text = L.F($"Установлено {rows.Count(row => row.Installed)} из {rows.Count} приложений каталога.");
            if (change != null)
            {
                var current = rows.First(row => row.App == change.App);
                Notice.Text = current.Installed != change.Installed
                    ? $"{current.Title} — {current.Status.ToLowerInvariant()}."
                    : (change.Installed ? L.T("Не удалось удалить приложение. ") : L.T("Для установки откройте Microsoft Store. ")) + actionError;
            }
        }
        catch (OperationCanceledException) when (pendingRead?.IsCancellationRequested == true)
        {
            Notice.Text = L.T("Чтение прервано.");
        }
        catch (Exception ex)
        {
            Apps.ItemsSource = null;
            Notice.Text = L.F($"Не удалось проверить список приложений. {ex.Message} {actionError}");
        }
        finally
        {
            bool retry = pendingRead?.IsCancellationRequested == true && IsLoaded;
            pendingRead = null;
            busy = false;
            UpdateControls();
            if (retry) await RefreshAsync();
        }
    }

    private async void Change_Click(object sender, RoutedEventArgs e)
    {
        if (Apps.SelectedItem is not WindowsAppRow row) return;
        if (row.Installed && AppDialogs.Show(Window.GetWindow(this),
            L.F($"Удалить «{row.Title}» для текущего пользователя? Локальные данные приложения могут быть потеряны."),
            L.T("Приложения Windows"), MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        await RefreshAsync(row);
    }

    private void Store_Click(object sender, RoutedEventArgs e)
    {
        if (Apps.SelectedItem is not WindowsAppRow row || row.Installed) return;
        try
        {
            Process.Start(new ProcessStartInfo($"ms-windows-store://pdp/?ProductId={row.App.StoreId}") { UseShellExecute = true });
            Notice.Text = L.T("Завершите установку в Microsoft Store, затем обновите список.");
        }
        catch (Exception ex) { Notice.Text = L.F($"Не удалось открыть Microsoft Store. {ex.Message}"); }
    }
}
