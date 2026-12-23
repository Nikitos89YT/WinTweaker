namespace WinTweaker.Services;

[Flags]
internal enum PolicyScope { HKCU = 1, HKLM = 2, Both = HKCU | HKLM }

// Scope identifies the audited locations, not the author or effective policy.
internal sealed record UserRestriction(string Id, string ValueName, string Title, string Description,
    string Path = UserRestriction.Explorer, PolicyScope Scope = PolicyScope.HKCU)
{
    private const string Policies = @"Software\Microsoft\Windows\CurrentVersion\Policies\";
    internal const string Explorer = Policies + "Explorer";
    private const string SystemPolicy = Policies + "System";
    private const string Windows = @"Software\Policies\Microsoft\Windows\";
    private const string Restore = @"Software\Policies\Microsoft\Windows NT\SystemRestore";

    internal static readonly IReadOnlyList<UserRestriction> All =
    [
        new("POL-01", "DisableTaskMgr", "Диспетчер задач", "Может препятствовать запуску Диспетчера задач.", SystemPolicy, PolicyScope.Both),
        new("POL-02", "DisableRegistryTools", "Редактор реестра", "Может ограничивать запуск regedit.exe.", SystemPolicy, PolicyScope.Both),
        new("POL-03", "DisableCMD", "Командная строка (CMD)", "Может запрещать интерактивную консоль и обработку сценариев.", Windows + "System", PolicyScope.Both),
        new("POL-04", "RestrictToPermittedSnapins", "Оснастки MMC", "Оставляет доступными только разрешённые оснастки.", @"Software\Policies\Microsoft\MMC"),
        new("POL-05", "NoControlPanel", "Панель управления и Параметры", "Может ограничивать доступ к параметрам Windows."),
        new("POL-06", "NoRun", "Выполнить (Win+R)", "Может скрывать команду «Выполнить»."),
        new("POL-07", "NoViewOnDrive", "Доступ к дискам", "Ограничивает открытие выбранных дисков через Проводник.", Explorer, PolicyScope.Both),
        new("POL-08", "NoDrives", "Видимость дисков", "Скрывает буквы дисков в оболочке. Это не запрет доступа к файлам.", Explorer, PolicyScope.Both),
        new("POL-09", "NoFind", "Поиск в меню «Пуск»", "Может скрывать команду поиска в классической оболочке."),
        new("POL-10", "NoViewContextMenu", "Контекстные меню Проводника", "Ограничивает меню правой кнопки мыши для объектов оболочки."),
        new("POL-11", "NoFolderOptions", "Параметры папок", "Может закрывать доступ к параметрам Проводника."),
        new("POL-12", "NoSecurityTab", "Вкладка «Безопасность»", "Скрывает вкладку в свойствах файла или папки."),
        new("POL-13", "NoFileMenu", "Меню «Файл»", "Скрывает меню «Файл» в классическом Проводнике."),
        new("POL-14", "NoClose", "Завершение работы", "Может скрывать команды выключения и перезагрузки."),
        new("POL-15", "NoCommonGroups", "Общие группы меню «Пуск»", "Скрывает группы программ, общие для всех пользователей."),
        new("POL-16", "StartMenuLogOff", "Выход через меню «Пуск»", "Может скрывать пункт выхода из учётной записи."),
        new("POL-17", "NoChangingWallPaper", "Фон рабочего стола", "Может препятствовать смене обоев.", Policies + "ActiveDesktop"),
        new("POL-18", "NoWinKeys", "Сочетания с клавишей Win", "Ограничивает часть сочетаний клавиш Windows."),
        new("POL-19", "NoSetTaskbar", "Панель задач", "Может блокировать изменение параметров панели задач."),
        new("POL-20", "DisableLockWorkstation", "Блокировка компьютера", "Может запрещать блокировку сеанса через Win+L.", SystemPolicy),
        new("POL-21", "DisableChangePassword", "Смена пароля", "Может скрывать команду смены пароля.", SystemPolicy),
        new("POL-22", "NoTrayContextMenu", "Меню панели задач", "Может скрывать контекстные меню панели задач."),
        new("POL-23", "DenyUsersFromMachGP", "Обновление политик компьютера", "Ограничивает возможность обновлять машинные политики.", Windows + "System", PolicyScope.HKLM),
        new("POL-24", "HidePowerOptions", "Параметры питания", "Может скрывать команды питания в оболочке.", Explorer, PolicyScope.HKLM),
        new("POL-25", "DisableContextMenusInStart", "Контекстные меню «Пуска»", "Может скрывать меню правой кнопки мыши в «Пуске».", Windows + "Explorer", PolicyScope.Both),
        new("POL-26", "DisableSR", "Восстановление системы", "Может ограничивать использование восстановления системы.", Restore, PolicyScope.HKLM),
        new("POL-27", "DisableConfig", "Настройка защиты системы", "Может блокировать изменение параметров восстановления.", Restore, PolicyScope.HKLM),
        new("POL-28", "NoLogoff", "Выход из сеанса", "Может скрывать команду выхода из Windows."),
        new("F401", "DisallowRun", "Запрет запуска приложений", "Список ограничений Проводника, включая PowerShell (powershell.exe, pwsh.exe).", Explorer, PolicyScope.Both),
        new("F402", "Debugger", "Перенаправления IFEO", "Отладчик может перенаправлять запуск приложения. Запись может быть легитимной.",
            @"Software\Microsoft\Windows NT\CurrentVersion\Image File Execution Options", PolicyScope.HKLM)
    ];
}
