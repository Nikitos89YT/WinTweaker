using System.Runtime.InteropServices;

namespace WinTweaker.Services;

public static partial class DisplayService
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        internal int Size;
        internal System.Drawing.Rectangle Monitor, Work;
        internal int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        internal string Device;
    }

    private delegate bool MonitorVisitor(nint monitor, nint dc, nint rect, nint data);
    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorVisitor callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")]
    private static extern int GetScaleFactorForMonitor(nint monitor, out int percent);

    internal static HardwareSection ReadDisplays()
    {
        var lines = new List<HardwareLine>();
        EnumDisplayMonitors(0, 0, (handle, _, _, _) =>
        {
            try
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (!GetMonitorInfo(handle, ref info)) return true;
                string name = info.Device;
                var mode = CreateDevMode();
                string timing = L.T("Режим неизвестен");
                if (EnumDisplaySettings(name, ENUM_CURRENT_SETTINGS, ref mode))
                {
                    timing = $"{mode.dmPelsWidth} × {mode.dmPelsHeight}";
                    if (mode.dmDisplayFrequency > 1) timing += L.F($" · {mode.dmDisplayFrequency} Гц");
                }
                var scale = GetScaleFactorForMonitor(handle, out int factor) == 0 ? $"{factor}%" : "—";
                var monitors = new List<string>();
                var device = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                for (uint i = 0; EnumDisplayDevices(name, i, ref device, 0); ++i)
                    if ((device.StateFlags & 1) != 0)
                        monitors.Add($"{device.DeviceString} · {device.DeviceID}");
                lines.Add(new((info.Flags & 1) != 0 ? L.T("Основной") : L.T("Дополнительный"),
                    L.F($"{name} · {timing} · масштаб {scale}\n{string.Join("\n", monitors)}").TrimEnd(), L.F($"{timing} · масштаб {scale}")));
            }
            catch { lines.Add(new(L.T("Экран"), L.T("Ошибка чтения параметров"))); }
            return true;
        }, 0);
        if (lines.Count == 0) lines.Add(new(L.T("Экраны"), L.T("Нет данных")));
        return new(L.T("Дисплеи"), lines);
    }
}