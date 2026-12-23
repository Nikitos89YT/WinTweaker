using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinTweaker.Services
{
    public static partial class SystemInfoService
    {
        private static PerformanceCounter? _cpuCounter;

        private static void EnsureCpuCounter()
        {
            if (_cpuCounter != null)
                return;

            _cpuCounter = new PerformanceCounter(
                "Processor",
                "% Processor Time",
                "_Total",
                true);

            // Первый замер PerformanceCounter может вернуть 0.
            _cpuCounter.NextValue();
        }

        // =========================
        // LIVE MONITORING
        // =========================

        public static double? GetCpuUsage()
        {
            try
            {
                if (_cpuCounter == null) { EnsureCpuCounter(); return null; }

                double value = _cpuCounter.NextValue();

                return double.IsFinite(value) ? Math.Clamp(value, 0, 100) : null;
            }
            catch
            {
                return null;
            }
        }

        public static double? GetRamUsage() => GetRamUsage(out _);

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public uint Length, Load;
            public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile,
                TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        internal static double? GetRamUsage(out double? totalGb)
        {
            totalGb = null;
            var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            if (!GlobalMemoryStatusEx(ref status) || status.TotalPhysical == 0) return null;
            totalGb = status.TotalPhysical / 1073741824d;
            return Math.Clamp(100 * (1 - status.AvailablePhysical / (double)status.TotalPhysical), 0, 100);
        }

        private static Dictionary<string, CounterSample> gpuSamples = new();

        internal static void ReleaseCounters()
        {
            _cpuCounter?.Dispose();
            _cpuCounter = null;
            gpuSamples.Clear();
        }

        public static double? GetGpuUsage()
        {
            try
            {
                // One category snapshot per tick. New engines need two samples for a rate.
                var engines = new PerformanceCounterCategory("GPU Engine").ReadCategory()["Utilization Percentage"];
                var next = new Dictionary<string, CounterSample>();
                double? max = null;
                if (engines == null) return null;
                foreach (InstanceData engine in engines.Values)
                {
                    var name = engine.InstanceName;
                    if (!name.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase)) continue;
                    next[name] = engine.Sample;
                    if (!gpuSamples.TryGetValue(name, out var previous)) continue;
                    try
                    {
                        var value = CounterSample.Calculate(previous, engine.Sample);
                        if (float.IsFinite(value)) max = Math.Max(max ?? 0, value);
                    }
                    catch { next.Remove(name); }
                }
                gpuSamples = next;
                return max is double value3D ? Math.Clamp(value3D, 0, 100) : null;
            }
            catch { return null; }
        }
    }
}
