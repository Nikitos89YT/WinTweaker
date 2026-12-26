using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using WinTweaker.Services;


namespace WinTweaker;

public partial class LiveMonitorWindow : Window
{
    private static LiveMonitorWindow? _open;
    internal static event Action? LockChanged;
    internal static bool IsLocked => _open is { _lockStyles: not 0 };
    private int _lockStyles;
    internal static bool Capturing => _open?._fps == true;
    private PresentMonCapture? _capture;
    private ProcessFrameCounter? _frameCounter;
    private bool _graphs, _fps;
    private string _gameTitle = "";

    private LiveMonitorWindow()
    {
        InitializeComponent();
        View.SurfaceHost = Surface;
        SizeChanged+=(_,_)=>Position();
        FpsStatus.Visibility = Visibility.Collapsed;
        ApplyMetricVisibility();
    }

    private OverlayOptions Options => SettingsService.Current.Overlay ??= new();

    private void ApplyMetricVisibility()
    {
        View.Refresh();
        DragTitle.Foreground = FpsStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Options.Ink));
        _graphs=Options.Graphs;
        GraphButton.ToolTip=_graphs?L.T("Скрыть графики"):L.T("Показать графики");
        GraphButton.Tag=_graphs?"Active":null;
    }

    internal static void Refresh()
    {
        _open?.ApplyMetricVisibility();
        _open?.Position();
    }

    private void Position()
    {
        if(!IsLoaded)return;
        var area=SystemParameters.WorkArea;
        if(Options.Position=="Custom"){
            Left=Math.Clamp(Options.X,SystemParameters.VirtualScreenLeft,Math.Max(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth-ActualWidth));
            Top=Math.Clamp(Options.Y,SystemParameters.VirtualScreenTop,Math.Max(SystemParameters.VirtualScreenTop,SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight-ActualHeight));
            return;
        }
        Left=Options.Position.EndsWith("Right")?Math.Max(area.Left,area.Right-ActualWidth-16):area.Left+16;
        Top=Options.Position.StartsWith("Bottom")?Math.Max(area.Top,area.Bottom-ActualHeight-16):area.Top+16;
    }

    private void Metrics_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { Style = (Style)Resources["MetricsMenu"], PlacementTarget = MetricsButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Option(string title, bool enabled, Action<bool> set)
        {
            var item = new MenuItem { Style = (Style)Resources["MetricsOption"], Header = title, IsCheckable = true, IsChecked = enabled, StaysOpenOnClick = true };
            item.Click += (_, _) =>
            {
                set(item.IsChecked);
                ApplyMetricVisibility();
                if (!SettingsService.Save())
                    MessageBox.Show(this, L.T("Не удалось сохранить настройки оверлея."), "WinTweaker");
            };
            menu.Items.Add(item);
        }
        Option("CPU", Options.Cpu, value => Options.Cpu = value);
        Option("GPU", Options.Gpu, value => Options.Gpu = value);
        Option(L.T("Оперативная память"), Options.Ram, value => Options.Ram = value);
        Option(L.T("Сеть ↓ (приём)"), Options.Download, value => Options.Download = value);
        Option(L.T("Сеть ↑ (передача)"), Options.Upload, value => Options.Upload = value);
        menu.Items.Add(new Separator { Style = (Style)Resources["MetricsDivider"] });
        Option(L.T("Память в ГБ (занято / всего)"), Options.RamInGb, value => Options.RamInGb = value);
        menu.IsOpen = true;
    }

    internal static void Toggle()
    {
        if (_open is { } open) { open.Close(); return; }
        var window = new LiveMonitorWindow();
        window.Show();
        _open = window;
        window.Position();
        LiveMetrics.ReadFps=window.ReadFps;
        LiveMetrics.Subscribe(window.UpdateMetrics);
    }

    protected override void OnClosed(EventArgs e)
    {
        UnlockPopup.IsOpen = false;
        LiveMetrics.ReadFps=null;
        LiveMetrics.Unsubscribe(UpdateMetrics);
        StopCapture();
        if (_open == this)
        {
            _open = null;
            LockChanged?.Invoke();
        }
        base.OnClosed(e);
    }

    private void UpdateMetrics(Metrics sample)
    {
        if (_fps && sample.Fps is not null) FpsStatus.Text=_gameTitle;
    }

    private double? ReadFps()
    {
        if (!_fps) return null;
        var fps = _frameCounter?.TakeFps();
        if (_capture is { Exited: true } && _frameCounter is { HasFrames: true, IsRunning: true })
        {
            _capture.Dispose();
            _capture = null;
        }
        if (_capture is { Exited: true } || (_capture == null && _frameCounter is { IsRunning: false }))
        {
            FpsStatus.Text = _capture?.ExitMessage ?? L.T("Игра закрыта.");
            StopCapture();
            _fps = false;
            View.Refresh();
            FpsButton.Tag = null;
            FpsButton.ToolTip = L.T("Включить измерение FPS");
            return null;
        }
        var presentMonFps = _capture?.TakeFps();
        fps ??= presentMonFps;

        FpsStatus.Text = fps is not null ? _gameTitle : L.F($"{_gameTitle} — ожидание новых кадров.");
        return fps;
    }

    private void Graphs_Click(object sender, RoutedEventArgs e)
    {
        _graphs = !_graphs;
        GraphButton.Tag = _graphs ? "Active" : null;
        GraphButton.ToolTip = _graphs ? L.T("Скрыть графики") : L.T("Показать графики");
        Options.Graphs=_graphs;
        View.Refresh();
        ((MainWindow)Application.Current.MainWindow).ScheduleSave();
    }

    private void Fps_Click(object sender, RoutedEventArgs e)
    {
        if (_fps)
        {
            StopCapture();
            _fps = false;
            View.Refresh();
            FpsStatus.Visibility = Visibility.Collapsed;
            FpsButton.Tag = null;
            FpsButton.ToolTip = L.T("Включить измерение FPS");
            return;
        }

        Process[] processes;
        try { processes = Process.GetProcesses(); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            FpsStatus.Text = L.F($"Не удалось запустить захват FPS: {ex.Message}");
            FpsStatus.Visibility = Visibility.Visible;
            return;
        }
        var games = processes.Select(process =>
        {
            using (process)
            {
                return InventoryService.Safe(() => process.MainWindowHandle != IntPtr.Zero && process.Id != Environment.ProcessId
                    ? new GameChoice(process.Id, process.MainWindowTitle, process.StartTime) : null, null);
            }
        }).OfType<GameChoice>().OrderBy(x => x.Title).ToArray();
        var list = new ListBox { ItemsSource = games, DisplayMemberPath = nameof(GameChoice.Label), MinHeight = 110, MaxHeight = 280 };
        if (games.Length > 0) list.SelectedIndex = 0;
        var dialog = new Window { Owner = this, Title = L.T("Игра для замера FPS"), Width = 460, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize };
        dialog.SetResourceReference(BackgroundProperty,"ThemeWindow");
        dialog.SetResourceReference(ForegroundProperty,"ThemeText");
        var content = new StackPanel { Margin = new Thickness(16) };
        content.Children.Add(new TextBlock { Text = games.Length > 0 ? L.T("Выберите уже запущенную игру.") : L.T("Откройте игру и попробуйте снова."), Margin = new Thickness(0,0,0,8) });
        content.Children.Add(list);
        var confirm = new Button { Content = L.T("Выбрать"), IsDefault = true, IsEnabled = games.Length > 0, Margin = new Thickness(0,8,0,0), Padding = new Thickness(12,4,12,4) };
        confirm.Click += (_, _) => { if (list.SelectedItem is GameChoice) dialog.DialogResult = true; };
        content.Children.Add(confirm);
        dialog.Content = content;
        if (dialog.ShowDialog() != true || list.SelectedItem is not GameChoice game) return;

        try
        {
            using var process = Process.GetProcessById(game.Id);
            if (process.StartTime != game.Started || process.HasExited) throw new InvalidOperationException(L.T("Игра уже закрылась."));
            _frameCounter = new ProcessFrameCounter(game.Id);
            if (!_frameCounter.HasFrames) _capture = new PresentMonCapture(game.Id);
            _gameTitle = game.Title;
            FpsStatus.Text = L.F($"{_gameTitle} — ожидание кадров.");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException or System.IO.IOException or UnauthorizedAccessException or NotSupportedException)
        {
            StopCapture();
            FpsStatus.Text = L.F($"Не удалось запустить захват FPS: {ex.Message}");
            FpsStatus.Visibility = Visibility.Visible;
            return;
        }
        _fps = true;
        View.Refresh();
        FpsStatus.Visibility = Visibility.Visible;
        FpsButton.Tag = "Active";
        FpsButton.ToolTip = L.T("Выключить измерение FPS");
    }

    private void StopCapture()
    {
        LiveMetrics.ClearFps();
        _capture?.Dispose();
        _capture = null;
        _frameCounter?.Dispose();
        _frameCounter = null;
    }

    private void Drag_Header(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        DragMove();
        Options.Position="Custom"; Options.X=(int)Left; Options.Y=(int)Top;
        ((MainWindow)Application.Current.MainWindow).ScheduleSave();
    }

    private void Lock_Click(object sender, RoutedEventArgs e)
    {
        if (IsLocked) return;
        const int extendedStyle = -20, transparent = 0x20, noActivate = 0x08000000;
        var handle = new WindowInteropHelper(this).Handle;
        var style = GetWindowLong(handle, extendedStyle);
        var added = (transparent | noActivate) & ~style;
        if (!TrySetStyle(handle, style | added)) return;
        _lockStyles = added;
        Toolbar.Visibility=Visibility.Collapsed;
        // The popup has its own HWND, so only the padlock receives mouse clicks.
        UnlockPopup.PlacementTarget=View;
        UnlockPopup.HorizontalOffset=Math.Max(0, View.ActualWidth-28);
        UnlockPopup.VerticalOffset=View.ActualHeight;
        UnlockPopup.IsOpen = true;
        LockChanged?.Invoke();
    }

    private void Unlock_Click(object sender, RoutedEventArgs e) => Unlock();

    internal static void Unlock()
    {
        if (_open is not { } window || !IsLocked) return;
        var handle = new WindowInteropHelper(window).Handle;
        if (!TrySetStyle(handle, GetWindowLong(handle, -20) & ~window._lockStyles)) return;
        window._lockStyles = 0;
        window.UnlockPopup.IsOpen = false;
        window.Toolbar.Visibility=Visibility.Visible;
        LockChanged?.Invoke();
    }

    private static bool TrySetStyle(IntPtr handle, int style)
    {
        if (SetWindowLong(handle, -20, style) != 0 || Marshal.GetLastPInvokeError() == 0) return true;
        MessageBox.Show(L.T("Не удалось изменить режим оверлея. ") + new Win32Exception(Marshal.GetLastPInvokeError()).Message,
            "Live Monitor", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    private sealed record GameChoice(int Id, string Title, DateTime Started)
    {
        public string Label => $"{Title} ({Id})";
    }

}

