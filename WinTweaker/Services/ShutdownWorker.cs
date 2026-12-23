using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace WinTweaker.Services;

internal enum TimerStatus { Pending, Cancelled, Sending, Requested, Failed, Conflict, Expired, Interrupted }
internal sealed record TimerRecord(Guid Id, int Pid, long Created, DateTimeOffset Deadline,
    TimerStatus Status = TimerStatus.Pending, int Error = 0);

// The file is a receipt, never an instruction. Only a live, confirmed worker owns a deadline.
internal sealed class TimerStore(string directory)
{
    private readonly string path = Path.Combine(directory, "shutdown.json");

    private FileStream Lock()
    {
        Directory.CreateDirectory(directory);
        for (int attempt = 0; ; attempt++)
        {
            try { return File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
            catch (IOException) when (attempt < 20) { Thread.Sleep(20); }
        }
    }

    private void Save(TimerRecord record)
    {
        var temp = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, record);
                stream.Flush(true);
            }
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    internal TimerRecord? Read()
    {
        TimerRecord value;
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length > 4096) throw new InvalidDataException();
            value = JsonSerializer.Deserialize<TimerRecord>(stream) ?? throw new InvalidDataException();
            if (!Enum.IsDefined(value.Status) || value.Id == Guid.Empty || value.Pid <= 0) throw new InvalidDataException();
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }

        if (value.Status is TimerStatus.Pending or TimerStatus.Sending)
        {
            try
            {
                using var owner = Process.GetProcessById(value.Pid);
                if (owner.StartTime.ToFileTimeUtc() != value.Created || owner.HasExited)
                    return value with { Status = TimerStatus.Interrupted };
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            { return value with { Status = TimerStatus.Interrupted }; }
        }
        return value;
    }

    internal void Begin(TimerRecord record)
    {
        using var gate = Lock();
        if (Read()?.Status is TimerStatus.Pending or TimerStatus.Sending)
            throw new InvalidOperationException(L.T("Таймер уже запущен."));
        Save(record);
    }

    internal bool Change(TimerRecord expected, TimerStatus status, int error = 0)
    {
        using var gate = Lock();
        if (Read() != expected) return false;
        Save(expected with { Status = status, Error = error });
        return true;
    }

    internal async Task FireAsync(TimerRecord expected, DateTimeOffset now, Func<Task> request)
    {
        // A sleeping PC must not shut down unexpectedly long after the appointed time.
        if (now < expected.Deadline || now - expected.Deadline > TimeSpan.FromMinutes(1))
        {
            Change(expected, TimerStatus.Expired);
            return;
        }
        if (!Change(expected, TimerStatus.Sending)) return;
        var sending = expected with { Status = TimerStatus.Sending };
        try { await request().ConfigureAwait(false); }
        catch (Win32Exception ex)
        {
            Change(sending, ex.NativeErrorCode is 1115 or 1190 ? TimerStatus.Conflict : TimerStatus.Failed, ex.NativeErrorCode);
            return;
        }
        catch (Exception ex)
        {
            Change(sending, TimerStatus.Failed, ex.HResult);
            return;
        }
        Change(sending, TimerStatus.Requested);
    }
}

internal static class ShutdownWorker
{
    private const string Switch = "--timer-worker";
    private static readonly TimerStore Store = new(SettingsService.SettingsDirectory);
    private static string Pipe(Guid id) => "WinTweaker.Timer." + id.ToString("N");
    private static string Signal(Guid id) => @"Local\WinTweaker.Cancel." + id.ToString("N");

    [DllImport("kernel32.dll")] private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out int id);
    [DllImport("kernel32.dll")] private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out int id);

    internal static TimerRecord? Read() => Store.Read();

    internal static void Cancel(TimerRecord expected)
    {
        if (expected.Status != TimerStatus.Pending || !Store.Change(expected, TimerStatus.Cancelled))
            throw new InvalidOperationException(L.T("Таймер изменился. Обновите сведения."));
        // Notification is an optimization. Even if it fails, FireAsync always checks the receipt.
        try { using var signal = EventWaitHandle.OpenExisting(Signal(expected.Id)); signal.Set(); }
        catch (WaitHandleCannotBeOpenedException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void CheckHost()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException(L.T("Для таймера запустите WinTweaker без прав администратора."));
        if (!string.Equals(Path.GetFileName(Environment.ProcessPath), "WinTweaker.exe", StringComparison.OrdinalIgnoreCase)
            || Environment.GetCommandLineArgs().Contains("-TestProfile"))
            throw new InvalidOperationException(L.T("Таймер недоступен в тестовом профиле или вне WinTweaker.exe."));
    }

    internal static async Task StartAsync(int minutes)
    {
        CheckHost();
        if (minutes is < 1 or > 1440) throw new ArgumentOutOfRangeException(nameof(minutes));
        var id = Guid.NewGuid();
        using var pipe = new NamedPipeServerStream(Pipe(id), PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(Switch);
        start.ArgumentList.Add(id.ToString("N"));
        using var worker = Process.Start(start) ?? throw new IOException(L.T("Не удалось запустить таймер."));
        await pipe.WaitForConnectionAsync(timeout.Token).ConfigureAwait(false);
        if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out int pid) || pid != worker.Id || worker.HasExited)
            throw new UnauthorizedAccessException();
        await pipe.WriteAsync(BitConverter.GetBytes(minutes), timeout.Token).ConfigureAwait(false);
        var result = new byte[1];
        await pipe.ReadExactlyAsync(result, timeout.Token).ConfigureAwait(false);
        if (result[0] != 1 || Read()?.Id != id) throw new IOException(L.T("Не удалось запустить таймер."));
    }

    internal static bool TryRun(string[] args, out int code)
    {
        code = 1;
        if (args.Length == 0 || args[0] != Switch) return false;
        if (args.Length != 2 || !Guid.TryParseExact(args[1], "N", out var id)) return true;
        try
        {
            CheckHost();
            // The UI's Dispatcher is not running. All continuations execute on the thread pool.
            Task.Run(() => RunAsync(id)).GetAwaiter().GetResult();
            code = 0;
        }
        catch (Exception) { /* The UI reports failed startup / interrupted worker from its receipt. */ }
        return true;
    }

    private static async Task RunAsync(Guid id)
    {
        TimerRecord state;
        using var signal = new EventWaitHandle(false, EventResetMode.ManualReset, Signal(id), out bool created);
        if (!created) throw new IOException();
        using (var pipe = new NamedPipeClientStream(".", Pipe(id), PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification))
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await pipe.ConnectAsync(timeout.Token);
            if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out int pid)) throw new UnauthorizedAccessException();
            using var parent = Process.GetProcessById(pid);
            using var self = Process.GetCurrentProcess();
            if (!string.Equals(parent.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)
                || parent.SessionId != self.SessionId || parent.StartTime >= self.StartTime || parent.HasExited)
                throw new UnauthorizedAccessException();
            byte[] data = new byte[4];
            await pipe.ReadExactlyAsync(data, timeout.Token);
            int minutes = BitConverter.ToInt32(data);
            if (minutes is < 1 or > 1440 || parent.HasExited) throw new InvalidDataException();
            state = new(id, self.Id, self.StartTime.ToFileTimeUtc(), DateTimeOffset.UtcNow.AddMinutes(minutes));
            Store.Begin(state);
            await pipe.WriteAsync(new byte[] { 1 }, timeout.Token);
        }

        // Re-evaluate the deadline after sleep/resume. Do not keep a GUI, timer or handle in the main app.
        while (state.Deadline - DateTimeOffset.UtcNow is var remaining && remaining > TimeSpan.Zero)
        {
            if (signal.WaitOne(remaining > TimeSpan.FromSeconds(5) ? TimeSpan.FromSeconds(5) : remaining)) return;
            if (Store.Read() != state) return;
        }
        await Store.FireAsync(state, DateTimeOffset.UtcNow, ShutdownTimer.RequestAsync);
    }
}
