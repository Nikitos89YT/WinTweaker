using System.Windows.Threading;

namespace WinTweaker.Services;

// One dispatcher, one worker at a time for every visible and unpaused view.
internal static class ProcessFeed
{
    internal delegate void Listener(InventoryProcess[]? rows, string? error);
    private static readonly HashSet<Listener> Listeners = [];
    private static readonly DispatcherTimer Timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
    private static CancellationTokenSource? active;
    private static bool restarting;
    private static InventoryProcess[]? latest;
    internal static int Count => Listeners.Count;
    internal static bool Running => Timer.IsEnabled;

    static ProcessFeed() => Timer.Tick += (_, _) => Refresh();

    internal static void Subscribe(Listener listener)
    {
        if (!Listeners.Add(listener)) return;
        Timer.Start();
        if (latest != null) listener(latest, null);
        else Refresh();
    }

    internal static void Unsubscribe(Listener listener)
    {
        Listeners.Remove(listener);
        if (Listeners.Count != 0) return;
        Timer.Stop();
        latest = null;
        if (active != null)
        {
            restarting = true;
            active.Cancel();
        }
    }

    internal static async void Refresh()
    {
        if (active != null || Count == 0) return;
        using var request = active = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = request.Token;
        InventoryProcess[]? result = null;
        string? error = null;
        try
        {
            var previous = latest;
            result = await Task.Run(() => InventoryService.ProcessesAsync(token, previous), token);
            token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) { result = null; error = L.T("Опрос процессов прерван."); }
        catch (Exception ex) { ErrorLog.Write("Processes", "Refresh", ex); error = ex.Message; }
        finally { active = null; }
        if (restarting)
        {
            restarting = false;
            if (Count > 0) Refresh();
            return;
        }
        latest = result;
        foreach (var listener in Listeners.ToArray())
            if (Listeners.Contains(listener)) listener(result, error);
    }
}