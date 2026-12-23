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
            if (_infoStarted) return;
            _infoStarted = true;
            var info = await Task.Run(() => (SystemInfoService.GetCpu(), SystemInfoService.GetGpu(),
                SystemInfoService.GetRam(), SystemInfoService.GetWindows(), SystemInfoService.GetMotherboard()));
            (CpuText.Text,GpuText.Text,RamText.Text,WindowsText.Text,MotherboardText.Text) = info;
        };
        Unloaded += (_, _) =>
        {
            LiveMonitorWindow.LockChanged -= UpdateUnlockButton;
            LiveMetrics.Unsubscribe(UpdateMonitor);
        };
    }

    private bool _infoStarted;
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
