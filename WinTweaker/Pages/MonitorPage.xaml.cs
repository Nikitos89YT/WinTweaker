using System.Windows;
using WinTweaker.Services;

namespace WinTweaker.Pages;

public partial class MonitorPage
{
    public MonitorPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            LiveMonitorWindow.LockChanged += UpdateUnlockButton;
            UpdateUnlockButton();
            LiveMetrics.Subscribe(UpdateMonitor);
        };
        Unloaded += (_, _) =>
        {
            LiveMonitorWindow.LockChanged -= UpdateUnlockButton;
            LiveMetrics.Unsubscribe(UpdateMonitor);
        };
    }

    private void UpdateMonitor(Metrics sample)
    {
        CpuUsageText.Text = Format(sample.Cpu);
        RamUsageText.Text = Format(sample.Ram);
        GpuUsageText.Text = Format(sample.Gpu);
        DownUsageText.Text = sample.Down is double d ? L.F($"{d:F1} Мбит/с") : "—";
        UpUsageText.Text = sample.Up is double u ? L.F($"{u:F1} Мбит/с") : "—";
        FpsUsageText.Text = sample.Fps?.ToString("F0") ?? "—";
    }

    private static string Format(double? value) => value is double n ? $"{n:F0}%" : "—";

    private void ShowOverlay_Click(object sender, RoutedEventArgs e) => LiveMonitorWindow.Toggle();
    private void UnlockOverlay_Click(object sender, RoutedEventArgs e) => LiveMonitorWindow.Unlock();
    private void UpdateUnlockButton() => UnlockOverlayButton.Visibility =
        LiveMonitorWindow.IsLocked ? Visibility.Visible : Visibility.Collapsed;
}
