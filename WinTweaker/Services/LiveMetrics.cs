using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Windows.Threading;

namespace WinTweaker.Services;

internal sealed record Metrics(double? Cpu, double? Gpu, double? Ram, double? Down, double? Up, double? TotalRamGb)
{
    public long At { get; } = Stopwatch.GetTimestamp();
    public double? Fps { get; set; }
    public double? this[MetricKind kind] => kind switch
    {
        MetricKind.Cpu => Cpu, MetricKind.Gpu => Gpu, MetricKind.Ram => Ram,
        MetricKind.Down => Down, MetricKind.Up => Up, _ => Fps
    };
}

internal static class LiveMetrics
{
    private static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private static Action<Metrics>? _listeners;
    private static bool _sampling;
    private static readonly Queue<Metrics> Samples = new(64);
    public static IReadOnlyCollection<Metrics> History => Samples;
    public static Metrics? Latest { get; private set; }
    public static Func<double?>? ReadFps { get; set; }
    public static void ClearFps()
    {
        foreach (var sample in Samples) sample.Fps = null;
    }
    private static Dictionary<string, (long Rx, long Tx)>? _network;
    private static long _timestamp;

    static LiveMetrics() => Timer.Tick += Tick;

    public static void Subscribe(Action<Metrics> listener)
    {
        _listeners -= listener;
        _listeners += listener;
        Timer.Start();
        if (Latest is { } sample) listener(sample);
    }

    public static void Unsubscribe(Action<Metrics> listener)
    {
        _listeners -= listener;
        if (_listeners is not null) return;
        Timer.Stop();
        Latest = null;
        if (!_sampling) SystemInfoService.ReleaseCounters();
    }

    private static async void Tick(object? sender, EventArgs e)
    {
        if (_sampling) return;
        _sampling = true;
        try
        {
            var sample = await Task.Run(Sample);
            if (_listeners is not { } listeners) return;
            sample.Fps = ReadFps?.Invoke();
            while (Samples.TryPeek(out var old) &&
                   (Samples.Count >= 64 || Stopwatch.GetElapsedTime(old.At, sample.At).TotalSeconds > 60))
                Samples.Dequeue();
            Samples.Enqueue(sample);
            Latest = sample;
            listeners(sample);
        }
        finally
        {
            _sampling = false;
            if (_listeners is null) SystemInfoService.ReleaseCounters();
        }
    }

    private static Metrics Sample()
    {
        double? down = null, up = null;
        try
        {
            var now = Stopwatch.GetTimestamp();
            var next = new Dictionary<string, (long Rx, long Tx)>();
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                try { var stats = nic.GetIPStatistics(); next[nic.Id] = (stats.BytesReceived, stats.BytesSent); }
                catch (NetworkInformationException) { }
            }
            var seconds = Stopwatch.GetElapsedTime(_timestamp, now).TotalSeconds;
            if (_network is { } previous && seconds is > 0 and < 5)
            {
                foreach (var (id, current) in next)
                {
                    if (!previous.TryGetValue(id, out var old) || current.Rx < old.Rx || current.Tx < old.Tx) continue;
                    down = (down ?? 0) + (current.Rx - old.Rx) * 0.000008 / seconds;
                    up = (up ?? 0) + (current.Tx - old.Tx) * 0.000008 / seconds;
                }
            }
            _network = next;
            _timestamp = now;
        }
        catch (NetworkInformationException) { _network = null; }
        return new(SystemInfoService.GetCpuUsage(), SystemInfoService.GetGpuUsage(), SystemInfoService.GetRamUsage(out var totalGb), down, up, totalGb);
    }
}

