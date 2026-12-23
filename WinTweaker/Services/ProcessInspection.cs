using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace WinTweaker.Services;

// Read only the identity and times of the OS object. Process names are not identities.
internal static class ProcessInspection
{
    private const uint Query = 0x1000, Terminate = 1, Synchronize = 0x100000;
    private const int ProtectionLevelInfo = 7;
    private const uint NoProtection = 0xFFFFFFFE;
    private static readonly string? User = CurrentSid();
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\";
    private static readonly int Session = GetSession();
    private static int GetSession() => ProcessIdToSessionId(Environment.ProcessId, out var own) ? own : -1;

    private static string? CurrentSid()
    {
        using var id = WindowsIdentity.GetCurrent();
        return id.User?.Value;
    }

    private static string? Owner(SafeProcessHandle handle)
    {
        if (!OpenProcessToken(handle, 8, out var token)) return null; // TOKEN_QUERY
        using (token)
        {
            using var identity = new WindowsIdentity(token.DangerousGetHandle());
            return identity.User?.Value;
        }
    }

    private static string OwnerLabel(string? sid) => sid switch
    {
        null => "—", "S-1-5-18" => "SYSTEM", "S-1-5-19" => "LOCAL SERVICE", "S-1-5-20" => "NETWORK SERVICE",
        _ => sid == User ? Environment.UserName : sid
    };

    private static string Image(SafeProcessHandle handle)
    {
        int length = 1024;
        var path = new StringBuilder(length);
        return QueryFullProcessImageName(handle, 0, path, ref length) ? path.ToString() : "—";
    }

    internal static bool Eligible(int pid, string path, long created, bool sameUser, bool sameSession,
        bool? critical, uint? protection) =>
        pid > 4 && pid != Environment.ProcessId && sameUser && sameSession && created > 0 &&
        critical == false && protection == NoProtection &&
        Path.IsPathFullyQualified(path) && !path.StartsWith('\\') &&
        !path.StartsWith(Windows, StringComparison.OrdinalIgnoreCase) &&
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        !Path.GetFileName(path).Equals("WinTweaker.exe", StringComparison.OrdinalIgnoreCase) &&
        !Path.GetFileName(path).Equals("PresentMon.exe", StringComparison.OrdinalIgnoreCase);

    private static bool CanEnd(SafeProcessHandle handle, int pid, string path, long created, string? sid) =>
        Eligible(pid, path, created, sid != null && sid == User,
            Session > 0 && ProcessIdToSessionId(pid, out var current) && current == Session,
            IsProcessCritical(handle, out bool critical) ? critical : null,
            GetProcessInformation(handle, ProtectionLevelInfo, out uint protection, sizeof(uint)) ? protection : null);

    internal static (long Created, double? Seconds) Sample(int pid)
    {
        using var h = OpenProcess(Query, false, pid);
        if (h.IsInvalid || !GetProcessTimes(h, out long created, out long exited, out long kernel, out long user) || exited != 0)
            return (0, null);
        return (created, (kernel + user) / (double)TimeSpan.TicksPerSecond);
    }

    internal static InventoryProcess? Inspect(Process p, long firstCreated, double? initial, long at, string? cachedPath = null)
    {
        var name = InventoryService.Safe(() => p.ProcessName, "—");
        var memory = InventoryService.Safe<double?>(() => p.WorkingSet64 / 1048576d, null);
        var threads = InventoryService.Safe<int?>(() => p.Threads.Count, null);
        using var h = OpenProcess(Query, false, p.Id);
        if (h.IsInvalid || !GetProcessTimes(h, out long created, out long exited, out long kernel, out long user))
            return firstCreated == 0 ? new InventoryProcess(name, p.Id, null, memory, "—", null, threads) : null;
        if (exited != 0 || firstCreated != created) return null;
        var cpu = InventoryService.CpuSample(initial, (kernel + user) / (double)TimeSpan.TicksPerSecond,
            Stopwatch.GetElapsedTime(at).TotalSeconds, Environment.ProcessorCount);
        var path = cachedPath ?? Image(h);
        if (path != "—") name = Path.GetFileNameWithoutExtension(path);
        var sid = InventoryService.Safe(() => Owner(h), null);
        var allowed = InventoryService.Safe(() => CanEnd(h, p.Id, path, created, sid), false);
        return new InventoryProcess(name, p.Id, cpu, memory, path, DateTime.FromFileTime(created),
            threads, OwnerLabel(sid), created, allowed);
    }

    internal static bool Matches(InventoryProcess row, long created, string path) =>
        row.CanEnd && created > 0 && row.Created == created &&
        string.Equals(row.Path, path, StringComparison.OrdinalIgnoreCase);

    // Requery after the confirmation dialog. All checks and the single-process action
    // use one handle, so a recycled PID cannot redirect the operation.
    internal static void End(InventoryProcess row)
    {
        if (!row.CanEnd || row.Pid == Environment.ProcessId || row.Pid <= 4)
            throw new InvalidOperationException(L.T("Завершение этого процесса недоступно."));
        using var h = OpenProcess(Query | Terminate | Synchronize, false, row.Pid);
        if (h.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (!GetProcessTimes(h, out long created, out long exited, out _, out _) || exited != 0 ||
            !Matches(row, created, Image(h)) || !CanEnd(h, row.Pid, row.Path, created, Owner(h)))
            throw new InvalidOperationException(L.T("Процесс изменился или недоступен. Обновите список."));
        if (!TerminateProcess(h, 1)) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (WaitForSingleObject(h, 4000) != 0)
            throw new TimeoutException(L.T("Не удалось подтвердить завершение процесса."));
    }

    [DllImport("kernel32", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int size);
    [DllImport("kernel32")]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited, out long kernel, out long user);
    [DllImport("advapi32")]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
    [DllImport("kernel32")]
    private static extern bool ProcessIdToSessionId(int pid, out int session);
    [DllImport("kernel32")]
    private static extern bool IsProcessCritical(SafeProcessHandle handle, out bool critical);
    [DllImport("kernel32")]
    private static extern bool GetProcessInformation(SafeProcessHandle handle, int kind, out uint protection, int size);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool TerminateProcess(SafeProcessHandle handle, uint code);
    [DllImport("kernel32")]
    private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
}