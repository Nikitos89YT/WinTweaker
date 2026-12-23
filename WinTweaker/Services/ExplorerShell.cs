using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WinTweaker.Services;

internal static class ExplorerShell
{
    // RM_UNIQUE_PROCESS is a PID followed by a FILETIME, not a naturally aligned long.
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct ShellProcess
    {
        public uint Pid;
        public long Created;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RmStartSession(out uint handle, uint flags, StringBuilder key);
    [DllImport("rstrtmgr.dll")]
    private static extern int RmRegisterResources(uint handle, uint files, IntPtr paths, uint count,
        ref ShellProcess process, uint services, IntPtr names);
    [DllImport("rstrtmgr.dll")] private static extern int RmShutdown(uint handle, uint flags, IntPtr callback);
    [DllImport("rstrtmgr.dll")] private static extern int RmRestart(uint handle, uint flags, IntPtr callback);
    [DllImport("rstrtmgr.dll")] private static extern int RmEndSession(uint handle);

    private static ShellProcess Identify()
    {
        var window = GetShellWindow();
        if (window == 0 || GetWindowThreadProcessId(window, out var pid) == 0)
            throw new InvalidOperationException(L.T("Оболочка Windows не найдена."));
        using var shell = Process.GetProcessById((int)pid);
        using var current = Process.GetCurrentProcess();
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        if (shell.SessionId != current.SessionId ||
            !string.Equals(shell.MainModule?.FileName, file, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(L.T("Не удалось подтвердить путь и сеанс Проводника."));
        var id = new ShellProcess { Pid = pid, Created = shell.StartTime.ToFileTimeUtc() };
        if (GetShellWindow() != window || GetWindowThreadProcessId(window, out var check) == 0 || check != pid || shell.HasExited)
            throw new InvalidOperationException(L.T("Оболочка уже изменилась."));
        return id;
    }

    private static void Require(int result)
    {
        if (result != 0) throw new Win32Exception(result);
    }

    public static void Restart()
    {
        var original = Identify();
        Require(RmStartSession(out var session, 0, new StringBuilder(33)));
        try
        {
            // Ask Windows to restart only this shell and only if it registered for restart.
            // Never force a shutdown and never start explorer.exe under our elevated token.
            Require(RmRegisterResources(session, 0, 0, 1, ref original, 0, 0));
            const uint onlyRegistered = 0x10;
            int stopped = RmShutdown(session, onlyRegistered, 0);
            int restarted = RmRestart(session, 0, 0);
            Require(stopped);
            Require(restarted);
        }
        finally { RmEndSession(session); }

        for (int i = 0; i < 40; i++)
        {
            Thread.Sleep(200);
            try
            {
                var next = Identify();
                if (next.Pid != original.Pid || next.Created != original.Created) return;
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or Win32Exception) { }
        }
        throw new TimeoutException(L.T("Новый процесс оболочки не обнаружен за 8 секунд."));
    }
}
