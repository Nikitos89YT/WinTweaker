using System.ComponentModel;
using System.Windows;
using WinTweaker.Services;
using Forms = System.Windows.Forms;

namespace WinTweaker;

public partial class MainWindow
{
    private Forms.NotifyIcon? tray;
    private bool exit;
    private WindowState restoreState;
    private void CloseRequested(object? sender, CancelEventArgs args)
    {
        if (exit || !SettingsService.Current.CloseToTray || Dispatcher.HasShutdownStarted) return;
        try
        {
            if (tray == null)
            {
                var menu = new Forms.ContextMenuStrip();
                menu.Items.Add(L.T("Открыть WinTweaker"), null, (_, _) => Dispatcher.InvokeAsync(ShowMain));
                menu.Items.Add(L.T("Выйти"), null, (_, _) => Dispatcher.InvokeAsync(() => { exit = true; Close(); }));
                tray = new Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Application,
                    Text = Product, ContextMenuStrip = menu };
                tray.DoubleClick += (_, _) => Dispatcher.InvokeAsync(ShowMain);
            }
            tray.Visible = true;
            restoreState = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
            Hide();
            args.Cancel = true;
        }
        catch (Exception ex) { ErrorLog.Write("UI", nameof(MainWindow), ex); DisposeTray(); }
    }

    private void ShowMain()
    {
        Show();
        WindowState = restoreState;
        Activate();
        if (tray != null) tray.Visible = false;
    }

    private void DisposeTray()
    {
        if (tray == null) return;
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Dispose();
        tray = null;
    }
}
