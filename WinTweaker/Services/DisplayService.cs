using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace WinTweaker.Services
{
    public class DisplayModeInfo
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public int RefreshRate { get; set; }

        public string DisplayName =>
            L.F($"{Width} × {Height} @ {RefreshRate} Гц");
    }

    public sealed record OriginalDisplayMode
    {
        public required string DeviceName { get; init; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int RefreshRate { get; set; }
        public int BitsPerPixel { get; set; }
    }

    public static partial class DisplayService
    {
        private const int ENUM_CURRENT_SETTINGS = -1;

        private const uint CDS_UPDATEREGISTRY = 0x00000001;
        private const uint CDS_TEST = 0x00000002;

        private const int DISP_CHANGE_SUCCESSFUL = 0;
        private const int DISP_CHANGE_RESTART = 1;

        private const int DM_BITSPERPEL = 0x00040000;
        private const int DM_PELSWIDTH = 0x00080000;
        private const int DM_PELSHEIGHT = 0x00100000;
        private const int DM_DISPLAYFREQUENCY = 0x00400000;

        private const int DISPLAY_DEVICE_ATTACHED_TO_DESKTOP = 0x00000001;
        private const int DISPLAY_DEVICE_PRIMARY_DEVICE = 0x00000004;

        private static OriginalDisplayMode? _originalMode;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplayDevices(
            string? lpDevice,
            uint iDevNum,
            ref DISPLAY_DEVICE lpDisplayDevice,
            uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettings(
            string lpszDeviceName,
            int iModeNum,
            ref DEVMODE lpDevMode);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettingsEx(
            string? lpszDeviceName,
            ref DEVMODE lpDevMode,
            IntPtr hwnd,
            uint dwflags,
            IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAY_DEVICE
        {
            public int cb;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceString;

            public int StateFlags;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceID;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;

            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;

            public int dmFields;

            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;

            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;

            public short dmLogPixels;

            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;

            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        /// <summary>
        /// Возвращает имя основного монитора Windows.
        /// Обычно это \\.\DISPLAY1.
        /// </summary>
        public static string? GetPrimaryMonitorDeviceName()
        {
            for (uint i = 0; ; i++)
            {
                DISPLAY_DEVICE device = new DISPLAY_DEVICE
                {
                    cb = Marshal.SizeOf<DISPLAY_DEVICE>()
                };

                if (!EnumDisplayDevices(null, i, ref device, 0))
                    break;

                if ((device.StateFlags & DISPLAY_DEVICE_ATTACHED_TO_DESKTOP) == 0)
                    continue;

                if ((device.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE) != 0)
                    return device.DeviceName;
            }

            return null;
        }

        /// <summary>
        /// Возвращает текущее разрешение основного монитора.
        /// </summary>
        public static DisplayModeInfo? GetCurrentMode()
        {
            string? deviceName = GetPrimaryMonitorDeviceName();

            if (string.IsNullOrWhiteSpace(deviceName))
                return null;

            DEVMODE mode = CreateDevMode();

            if (!EnumDisplaySettings(
                    deviceName,
                    ENUM_CURRENT_SETTINGS,
                    ref mode))
            {
                return null;
            }

            return new DisplayModeInfo
            {
                Width = mode.dmPelsWidth,
                Height = mode.dmPelsHeight,
                RefreshRate = mode.dmDisplayFrequency
            };
        }

        /// <summary>
        /// Возвращает все доступные режимы основного монитора.
        /// </summary>
        public static List<DisplayModeInfo> GetAvailableModes()
        {
            var result = new List<DisplayModeInfo>();

            string? deviceName = GetPrimaryMonitorDeviceName();

            if (string.IsNullOrWhiteSpace(deviceName))
                return result;

            for (int modeIndex = 0; ; modeIndex++)
            {
                DEVMODE mode = CreateDevMode();

                if (!EnumDisplaySettings(
                        deviceName,
                        modeIndex,
                        ref mode))
                {
                    break;
                }

                if (mode.dmPelsWidth <= 0 ||
                    mode.dmPelsHeight <= 0 ||
                    mode.dmDisplayFrequency <= 0)
                {
                    continue;
                }

                bool exists = result.Exists(x =>
                    x.Width == mode.dmPelsWidth &&
                    x.Height == mode.dmPelsHeight &&
                    x.RefreshRate == mode.dmDisplayFrequency);

                if (!exists)
                {
                    result.Add(new DisplayModeInfo
                    {
                        Width = mode.dmPelsWidth,
                        Height = mode.dmPelsHeight,
                        RefreshRate = mode.dmDisplayFrequency
                    });
                }
            }

            result.Sort((a, b) =>
            {
                int widthCompare = b.Width.CompareTo(a.Width);

                if (widthCompare != 0)
                    return widthCompare;

                int heightCompare = b.Height.CompareTo(a.Height);

                if (heightCompare != 0)
                    return heightCompare;

                return b.RefreshRate.CompareTo(a.RefreshRate);
            });

            return result;
        }

        /// <summary>
        /// Сохраняет исходный режим основного монитора.
        /// </summary>
        public static bool SaveOriginalMode()
        {
            var device = GetPrimaryMonitorDeviceName();
            if (string.IsNullOrEmpty(device) || _originalMode != null) return false;
            var active = ReadMode(device, ENUM_CURRENT_SETTINGS);
            // Do not overwrite another application's pending mode.
            if (active == null || ReadMode(device, RegistrySettings) != active) return false;
            _originalMode = active;
            return true;
        }

        internal static string ResultWarning => RestartPending
            ? L.T("Windows сохранила режим. Для применения требуется перезагрузка.")
            : L.T("Режим экрана не подтверждён. Проверьте монитор, внешние изменения и наличие снимка.");
        private const int RegistrySettings = -2;
        private static OriginalDisplayMode? expectedActive, expectedSaved;
        internal static bool RestartPending { get; private set; }

        private static OriginalDisplayMode? ReadMode(string device, int source)
        {
            var mode = CreateDevMode();
            return !EnumDisplaySettings(device,source,ref mode) ? null : new OriginalDisplayMode
            {
                DeviceName = device, Width = mode.dmPelsWidth, Height = mode.dmPelsHeight,
                RefreshRate = mode.dmDisplayFrequency, BitsPerPixel = mode.dmBitsPerPel
            };
        }

        internal static bool Matches(OriginalDisplayMode? active, OriginalDisplayMode? saved,
            OriginalDisplayMode? wantedActive, OriginalDisplayMode? wantedSaved) =>
            active != null && saved != null && active == wantedActive && saved == wantedSaved;

        public static bool SetResolution(int width, int height, int refreshRate)
        {
            RestartPending = false;
            if (_originalMode == null && !SaveOriginalMode()) return false;
            var result = Apply(_originalMode! with { Width = width, Height = height, RefreshRate = refreshRate });
            if (expectedSaved == null) ClearSavedOriginalMode();
            return result;
        }

        public static bool RestoreOriginalMode()
        {
            RestartPending = false;
            return HasSavedOriginalMode() && Apply(_originalMode!);
        }

        private static bool Apply(OriginalDisplayMode desired)
        {
            RestartPending = false;
            var name = desired.DeviceName;
            bool Unchanged() => GetPrimaryMonitorDeviceName() == name &&
                Matches(ReadMode(name, ENUM_CURRENT_SETTINGS), ReadMode(name, RegistrySettings),
                    expectedActive ?? _originalMode, expectedSaved ?? _originalMode);
            if (!Unchanged()) return false;
            var mode = CreateDevMode();
            if (!EnumDisplaySettings(name, ENUM_CURRENT_SETTINGS, ref mode)) return false;
            mode.dmPelsWidth = desired.Width;
            mode.dmPelsHeight = desired.Height;
            mode.dmDisplayFrequency = desired.RefreshRate;
            mode.dmBitsPerPel = desired.BitsPerPixel;
            mode.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY | DM_BITSPERPEL;
            if (ChangeDisplaySettingsEx(name,ref mode,IntPtr.Zero,CDS_TEST,IntPtr.Zero) != DISP_CHANGE_SUCCESSFUL
                || !Unchanged()) return false;
            int result = ChangeDisplaySettingsEx(name,ref mode,IntPtr.Zero,CDS_UPDATEREGISTRY,IntPtr.Zero);
            if (result != DISP_CHANGE_SUCCESSFUL && result != DISP_CHANGE_RESTART) return false;
            expectedSaved = desired;
            expectedActive = result == DISP_CHANGE_RESTART ? expectedActive ?? _originalMode : desired;
            if (!Unchanged()) return false;
            RestartPending = result == DISP_CHANGE_RESTART;
            if (desired == _originalMode && expectedActive == desired) ClearSavedOriginalMode();
            return !RestartPending;
        }

        public static bool HasSavedOriginalMode() => _originalMode != null && expectedSaved != null;
        public static void ClearSavedOriginalMode() => _originalMode = expectedActive = expectedSaved = null;

        private static DEVMODE CreateDevMode()
        {
            return new DEVMODE
            {
                dmDeviceName = string.Empty,
                dmFormName = string.Empty,
                dmSize = (short)Marshal.SizeOf<DEVMODE>()
            };
        }
    }
}