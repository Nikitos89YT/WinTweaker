using Microsoft.Win32;
using System.IO;
using System.Security.Principal;

namespace WinTweaker.Services;

internal enum TestAction { None, Start, Restore }

internal static class PolicySettings
{
    private static readonly UserRestriction TaskManager = UserRestriction.All.Single(rule => rule.Id == "POL-01");
    internal static readonly UserSetting Test = new("UNLOCK-002", "Тест блокировки Диспетчера задач",
        "Unlocker", TaskManager.Path, TaskManager.ValueName, RegistryValueKind.DWord,
        "Проверьте при следующем запуске Диспетчера задач.", Validate);

    internal static IEnumerable<IChangeTarget> All => [Test];

    // No generic policy editor. A pre-existing restriction, even DWORD 0, does not qualify.
    internal static TestAction Allowed(PolicyFinding user, PolicyFinding machine, Guid? ownTest)
    {
        if (user.Rule != TaskManager || machine.Rule != TaskManager || user.Conflict || machine.Conflict ||
            user.Scope != PolicyScope.HKCU || machine.Scope != PolicyScope.HKLM || machine.State != PolicyState.Missing)
            return TestAction.None;
        if (user.State == PolicyState.Missing && ownTest == null) return TestAction.Start;
        if (user.State == PolicyState.Restricted && user.Flag == 1 && ownTest != null) return TestAction.Restore;
        return TestAction.None;
    }

    internal static void RequireLocal()
    {
        ManagementGuard.RequireLocal();
        using var identity = WindowsIdentity.GetCurrent();
        string sid = identity.User?.Value ?? throw new InvalidOperationException(L.T("Не определён пользователь."));
        foreach (var path in new[] { @"GroupPolicy\User\Registry.pol", @"GroupPolicy\Machine\Registry.pol",
            @"GroupPolicyUsers\S-1-5-32-544\User\Registry.pol", @"GroupPolicyUsers\S-1-5-32-545\User\Registry.pol", $@"GroupPolicyUsers\{sid}\User\Registry.pol" })
        {
            try { File.GetAttributes(Path.Combine(Environment.SystemDirectory, path)); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            throw new InvalidOperationException(L.T("Найдены локальные групповые политики. Доступен только просмотр."));
        }
    }

    private static void Validate(object? value, bool restoring)
    {
        RequireLocal();
        var machine = PolicyDiagnostics.Read(TaskManager, PolicyScope.HKLM, default);
        var user = PolicyDiagnostics.Read(TaskManager, PolicyScope.HKCU, default);
        bool valid = restoring
            ? value == null && user.Flag == 1 && user.Kind == RegistryValueKind.DWord
            : value is 1 && user.Kind == null;
        if (machine.Kind != null || !valid)
            throw new InvalidOperationException(L.T("Состояние политики изменилось. Обновите диагностику."));
    }
}
