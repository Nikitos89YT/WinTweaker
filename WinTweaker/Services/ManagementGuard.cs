using System.Runtime.InteropServices;

namespace WinTweaker.Services;

internal static class ManagementGuard
{
    [DllImport("netapi32.dll")] private static extern int NetGetJoinInformation(IntPtr server, out IntPtr name, out int status);
    [DllImport("netapi32.dll")] private static extern int NetApiBufferFree(IntPtr name);
    [DllImport("netapi32.dll")] private static extern int NetGetAadJoinInformation(IntPtr tenant, out IntPtr info);
    [DllImport("netapi32.dll")] private static extern void NetFreeAadJoinInformation(IntPtr info);
    [DllImport("mdmregistration.dll")] private static extern int IsDeviceRegisteredWithManagement(out bool managed, uint size, IntPtr upn);

    // Absence of these signals does not establish the origin of any policy.
    internal static void RequireLocal()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10) || !Environment.Is64BitProcess)
            throw new InvalidOperationException(L.T("Требуется 64-разрядная Windows 10 или новее."));
        var warning = L.T("Возможно управление организацией или не удалось проверить статус. Доступен только просмотр.");
        if (NetGetJoinInformation(0, out var name, out var status) != 0) throw new InvalidOperationException(warning);
        if (name != 0) NetApiBufferFree(name);
        if (status is not (1 or 2) || NetGetAadJoinInformation(0, out var info) is not (0 or 1))
            throw new InvalidOperationException(warning);
        if (info != 0)
        {
            NetFreeAadJoinInformation(info);
            throw new InvalidOperationException(warning);
        }
        if (IsDeviceRegisteredWithManagement(out var managed, 0, 0) != 0 || managed)
            throw new InvalidOperationException(warning);
    }
}