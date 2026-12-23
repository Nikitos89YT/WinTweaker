using System.Windows;
using WinTweaker.Services;

namespace WinTweaker.Pages;

public partial class HomePage
{
    public HomePage()
    {
        InitializeComponent();
        Machine.Text = Environment.MachineName;
        Loaded += async (_, _) =>
        {
            LiveMonitorWindow.LockChanged += UpdateUnlockButton;
            UpdateUnlockButton();
            LiveMetrics.Subscribe(UpdateMonitor);
            if (_summary == null || Expanded) await LoadHardwareAsync();
        };
        Unloaded += (_, _) =>
        {
            LiveMonitorWindow.LockChanged -= UpdateUnlockButton;
            LiveMetrics.Unsubscribe(UpdateMonitor);
            _loading?.Cancel();
        };
    }

    private HardwareSummary? _summary;
    private CancellationTokenSource? _loading;
    private bool Expanded => HardwarePanel.Visibility == Visibility.Visible;

    internal void ShowDetails()
    {
        if (!Expanded) ToggleHardware(this, new RoutedEventArgs());
        HardwarePanel.BringIntoView();
    }

    private async void ToggleHardware(object sender, RoutedEventArgs e)
    {
        if (Expanded)
        {
            _loading?.Cancel();
            HardwarePanel.Visibility = Visibility.Collapsed;
            HardwareButton.Content = L.T("Сведения о системе");
            HardwareCards.ItemsSource = null;
            return;
        }
        HardwarePanel.Visibility = Visibility.Visible;
        HardwareButton.Content = L.T("Скрыть сведения");
        await LoadHardwareAsync();
    }

    private string Report() => Sharing.Report(HardwareCards.Items.OfType<HardwareSection>());
    private void CopySummary(object sender, RoutedEventArgs e) => Sharing.Copy(Report());
    private async void ExportSummary(object sender, RoutedEventArgs e) => await Sharing.Export(Report(), "WinTweaker-PC.txt");
    private void CopySection(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: HardwareSection section })
            Sharing.Copy(Sharing.Report([section]));
    }

    private async void RefreshHardware(object sender, RoutedEventArgs e) => await LoadHardwareAsync(refresh: true);

    private async void CreateReport(object sender, RoutedEventArgs e)
    {
        ReportButton.IsEnabled = false;
        ReportButton.Content = L.T("Создание отчёта…");
        try { await HardwareReport.CreateAsync(); }
        finally
        {
            ReportButton.Content = L.T("Отчёт об аккумуляторе");
            ReportButton.IsEnabled = true;
        }
    }

    private async Task LoadHardwareAsync(bool refresh = false)
    {
        _loading?.Cancel();
        using var loading = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        _loading = loading;
        var token = loading.Token;
        ShareTools.IsEnabled = RefreshButton.IsEnabled = false;
        HardwareCards.ItemsSource = null;
        HardwareStatus.Text = L.T("Чтение параметров Windows и устройств…");
        try
        {
            if (_summary == null || refresh)
            {
                var info = await Task.Run(() => SystemInfoService.Summary(token), token).WaitAsync(token);
                token.ThrowIfCancellationRequested();
                _summary = info;
                (CpuText.Text, GpuText.Text, RamText.Text, WindowsText.Text, MotherboardText.Text) =
                    (info.Cpu, info.Gpu, info.Ram, info.OS, info.Motherboard);
            }
            if (!Expanded) return;
            var snapshot = _summary;
            var details = await Task.Run(() => SystemInfoService.Details(snapshot, token), token).WaitAsync(token);
            token.ThrowIfCancellationRequested();
            HardwareCards.ItemsSource = details;
            ShareTools.IsEnabled = true;
            HardwareStatus.Text = L.F($"Обновлено в {DateTime.Now:t}. Прочерк означает отсутствие данных. Доступ зависит от прав и оборудования.");
        }
        catch (Exception ex)
        {
            if (_loading != loading || !IsLoaded) return;
            var error = ex is OperationCanceledException
                ? L.T("Время ожидания истекло. Повторите чтение.")
                : L.F($"Ошибка чтения данных (0x{ex.HResult:X8}).");
            if (_summary == null)
            {
                WindowsText.Text = error;
                CpuText.Text = GpuText.Text = RamText.Text = MotherboardText.Text = "—";
            }
            HardwareStatus.Text = error;
        }
        finally
        {
            if (_loading == loading)
            {
                _loading = null;
                HardwareButton.IsEnabled = RefreshButton.IsEnabled = true;
            }
        }
    }

    private void OpenSection(object sender, RoutedEventArgs e) =>
        ((MainWindow)Window.GetWindow(this)).Navigate((string)((System.Windows.Controls.Button)sender).Tag);
    private void UpdateMonitor(Metrics sample)
    {
        CpuUsageText.Text = Format(sample.Cpu);
        RamUsageText.Text = Format(sample.Ram);
        GpuUsageText.Text = Format(sample.Gpu);
        CpuProgress.Value = sample.Cpu ?? 0;
        RamProgress.Value = sample.Ram ?? 0;
        GpuProgress.Value = sample.Gpu ?? 0;
    }

    private static string Format(double? value) => value is double n ? $"{n:F0}%" : "—";

    private void ShowOverlay_Click(object sender, RoutedEventArgs e) => LiveMonitorWindow.Toggle();
    private void UnlockOverlay_Click(object sender, RoutedEventArgs e) => LiveMonitorWindow.Unlock();
    private void UpdateUnlockButton() => UnlockOverlayButton.Visibility =
        LiveMonitorWindow.IsLocked ? Visibility.Visible : Visibility.Collapsed;
}
