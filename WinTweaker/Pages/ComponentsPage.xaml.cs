using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using WinTweaker.Services;

namespace WinTweaker.Pages;

public partial class ComponentsPage : Page
{
    private CancellationTokenSource? _lifetime;
    private OptionalFeature[] _features = [];
    private bool _busy;
    private static bool Standalone => Environment.OSVersion.Version.Build >= 28000;

    public ComponentsPage()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            _lifetime = new();
            if (Standalone) NetButton.Content = "Microsoft Learn";
            await Reload();
        };
        Unloaded += (_, _) =>
        {
            _lifetime?.Cancel();
            _lifetime?.Dispose();
            _lifetime = null;
        };
    }

    private void Back(object sender, RoutedEventArgs e)
    {
        if (NavigationService?.CanGoBack == true) NavigationService.GoBack();
        else (Window.GetWindow(this) as MainWindow)?.Navigate("Tools");
    }

    private static void Open(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { AppDialogs.Show(ex.Message, L.T("Не удалось открыть")); }
    }

    private void Keyboard(object sender, RoutedEventArgs e) => Open("ms-settings:easeofaccess-keyboard");
    private async void Refresh(object sender, RoutedEventArgs e) => await Reload();
    private void FilterChanged(object sender, TextChangedEventArgs e) => FilterRows();

    private void FilterRows()
    {
        if (Catalog == null) return;
        var rows = _features.Where(row => $"{row.Name} {row.Caption} {row.Status}"
            .Contains(Filter.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        Counter.Text = L.F($"Показано {rows.Length} из {_features.Length}");
        Catalog.ItemsSource = rows;
    }

    private OptionalFeature? Find(string name) => _features.FirstOrDefault(f => f.Name == name);

    private void SetBusy(bool busy)
    {
        _busy = busy;
        RefreshButton.IsEnabled = !busy;
        PlayButton.IsEnabled = !busy && Find("DirectPlay")?.CanInstall == true;
        NetButton.IsEnabled = !busy && (Standalone || Find("NetFx3")?.CanInstall == true);
        Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        Progress.IsIndeterminate = busy;
    }

    private async Task Reload()
    {
        if (_busy || _lifetime == null) return;
        var token = _lifetime.Token;
        SetBusy(true);
        Status.Text = L.T("Чтение состояния компонентов…");
        _features = [];
        FilterRows();
        PlayStatus.Text = NetStatus.Text = L.T("Проверка…");
        try
        {
            _features = await OptionalComponents.ReadAsync(token);
            PlayStatus.Text = Find("DirectPlay")?.Status ?? L.T("Нет в списке Windows");
            NetStatus.Text = Find("NetFx3")?.Status ?? L.T("Нет в списке Windows");
            Status.Text = _features.Length == 0 ? L.T("Список компонентов пуст.") : L.F($"Обновлено в {DateTime.Now:t}");
            FilterRows();
        }
        catch (OperationCanceledException) { Status.Text = L.T("Чтение отменено."); }
        catch (Exception ex)
        {
            PlayStatus.Text = NetStatus.Text = L.T("Неизвестно");
            Status.Text = L.F($"Ошибка чтения компонентов. {ex.Message}");
        }
        finally
        {
            if (Standalone) NetStatus.Text = L.T(OptionalComponents.StandaloneState()) + L.T(". Сборка 28000 и выше требует отдельного установщика Microsoft.");
            SetBusy(false);
        }
    }

    private async void Install(object sender, RoutedEventArgs e)
    {
        if (_busy || _lifetime == null) return;
        var name = (string)((Button)sender).Tag;
        if (name == "NetFx3" && Standalone)
        {
            Open("https://learn.microsoft.com/dotnet/framework/install/dotnet-35-windows-11");
            return;
        }
        var feature = Find(name);
        if (feature?.CanInstall != true) return;
        var token = _lifetime.Token;
        if (AppDialogs.Show(L.F($"{feature.Caption}\nСейчас — {feature.Status}. Включить компонент и его зависимости?\n\n") +
            L.T("DISM запросит права администратора. Windows может загрузить файлы из Центра обновления. ") +
            L.T("Может потребоваться перезагрузка. Автоматический откат недоступен. После запуска не прерывайте обслуживание."),
            L.T("Установка компонента Windows"), MessageBoxButton.OKCancel, MessageBoxImage.Warning,
            MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        SetBusy(true);
        Status.Text = L.T("Повторная проверка перед установкой…");
        Result.Text = "";
        try
        {
            Result.Text = L.T(await OptionalComponents.InstallAsync(feature, new Progress<string>(p => Status.Text = p), token));
        }
        catch (OperationCanceledException) { Result.Text = L.T("Отменено"); }
        catch (Exception ex) { Result.Text = L.F($"Не удалось установить компонент. {ex.Message}"); }
        finally { SetBusy(false); }
        if (IsLoaded) await Reload();
    }

    private async void Crashes(object sender, RoutedEventArgs e)
    {
        if (_lifetime == null) return;
        CrashButton.IsEnabled = false;
        Events.Text = L.T("Чтение журнала приложений…");
        try { Events.Text = await OptionalComponents.CrashesAsync(_lifetime.Token); }
        catch (OperationCanceledException) { Events.Text = ""; }
        catch (Exception ex) { Events.Text = L.F($"Ошибка чтения журнала. {ex.Message}"); }
        finally { CrashButton.IsEnabled = true; }
    }
}
