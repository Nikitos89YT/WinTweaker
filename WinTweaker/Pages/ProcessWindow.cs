using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using WinTweaker.Services;

namespace WinTweaker.Pages;

internal sealed record ProcessLayout(double X, double Y, double Width, double Height, bool Maximized,
    bool Topmost, int[] Order, double[] Widths)
{
    internal bool Valid(int count) =>
        double.IsFinite(X) && double.IsFinite(Y) && Math.Abs(X) < 100000 && Math.Abs(Y) < 100000 &&
        Width is >= 750 and <= 10000 && Height is >= 500 and <= 10000 &&
        Order?.Length == count && Widths?.Length == count && Widths.All(x => x is >= 20 and <= 5000) &&
        Order.Order().SequenceEqual(Enumerable.Range(0, count));
}

internal sealed class ProcessWindow : Window
{
    private static ProcessWindow? instance;
    private static string LayoutFile => Path.Combine(SettingsService.SettingsDirectory, "process-window.json");

    internal static void Open()
    {
        if (instance == null)
        {
            instance = new ProcessWindow();
            instance.Show();
        }
        if (instance.WindowState == WindowState.Minimized) instance.WindowState = WindowState.Normal;
        instance.Activate();
    }

    private readonly InventoryPage page = new(InventoryKind.Processes, standalone: true);
    private bool maximized;

    private ProcessWindow()
    {
        Title = "WinTweaker · " + L.T("Процессы");
        Width = 990;
        Height = 670;
        MinWidth = 750;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "ThemeWindow");
        Content = new Frame
        {
            NavigationUIVisibility = System.Windows.Navigation.NavigationUIVisibility.Hidden,
            Content = page
        };
        Loaded += (_, _) => LoadLayout();
        StateChanged += (_, _) => { if (WindowState != WindowState.Minimized) maximized = WindowState == WindowState.Maximized; };
        Closing += (_, _) => SaveLayout();
        Closed += (_, _) => instance = null;
    }

    [DllImport("user32")]
    private static extern IntPtr MonitorFromPoint(ScreenPoint pt, uint flags);
    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenPoint { public int X, Y; }

    private void LoadLayout()
    {
        try
        {
            if (!File.Exists(LayoutFile)) return;
            var state = JsonSerializer.Deserialize<ProcessLayout>(File.ReadAllText(LayoutFile));
            var columns = page.Rows.Columns;
            if (state == null || !state.Valid(columns.Count)) return;
            for (int i = 0; i < columns.Count; i++) columns[i].Width = state.Widths[i];
            foreach (int i in Enumerable.Range(0, columns.Count).OrderBy(i => state.Order[i]))
                columns[i].DisplayIndex = state.Order[i];
            Topmost = state.Topmost;
            page.Pin.IsChecked = Topmost;
            var original = new Rect(Left, Top, ActualWidth, ActualHeight);
            Width = state.Width;
            Height = state.Height;
            Left = state.X;
            Top = state.Y;
            // Validate both ends of the title bar in screen pixels after WPF applies DPI.
            bool VisibleAt(double x)
            {
                var point = PointToScreen(new Point(x, 8));
                return MonitorFromPoint(new ScreenPoint { X = (int)point.X, Y = (int)point.Y }, 0) != IntPtr.Zero;
            }
            if (!VisibleAt(32) || !VisibleAt(Width - 32))
            {
                Left = original.Left; Top = original.Top; Width = original.Width; Height = original.Height;
            }
            if (state.Maximized) WindowState = WindowState.Maximized;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { page.Notice.Text = L.T("Не удалось загрузить параметры окна."); }
    }

    private void SaveLayout()
    {
        var rect = RestoreBounds;
        var columns = page.Rows.Columns;
        var state = new ProcessLayout(rect.X, rect.Y, rect.Width, rect.Height, maximized, Topmost,
            columns.Select(x => x.DisplayIndex).ToArray(), columns.Select(x => x.ActualWidth).ToArray());
        if (!state.Valid(columns.Count)) return;
        var temp = LayoutFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(SettingsService.SettingsDirectory);
            File.WriteAllText(temp, JsonSerializer.Serialize(state));
            File.Move(temp, LayoutFile, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { System.Diagnostics.Trace.WriteLine(ex.GetType().Name); }
        finally { try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    }
}