using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WinTweaker.Services;

internal sealed record ExplorerOption(IChangeTarget Target, string Description, int Build, bool Caution,
    object? On = null, object? Off = null, string? InputHint = null)
{
    public string Versions => Build switch
    {
        17763 => "Windows 10 1809+ / 11",
        22000 => "Windows 11",
        22621 => "Windows 11 22H2+",
        22631 => "Windows 11 23H2+",
        18362 => "Windows 10 1903+ / 11",
        14393 => "Windows 10 1607+ / 11",
        _ => "Windows 10 / 11"
    };

    public string Describe(object? value)
    {
        if (value is null) return Target.Id == "F145"
            ? L.T("Включено по умолчанию") : "Не настроено";
        if (InputHint != null) return ExplorerSettings.ToInput(Target.Id, value) + (Target.Id == "F156" ? " " + L.T("мс") : "");
        if (Equals(value, On)) return "Включено";
        if (Equals(value, Off)) return "Выключено";
        if (Target.Id == "F137" && value is 3 or 4) return string.Format(L.T("Другая папка ({0})"), value);
        return "Неизвестное значение";
    }
}

internal static class ExplorerSettings
{
    public const string Explorer = "Проводник";
    public const string Personal = "Персонализация Windows";
    private const string Gallery = "{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}";
    private const string GalleryClass = @"Software\Classes\CLSID\" + Gallery;
    private const string Pinned = "System.IsPinnedToNameSpaceTree";
    private const string Shell = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
    private const string Advanced = Shell + @"\Advanced";
    private const string Templates = Shell + @"\NamingTemplates";
    private const string Themes = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string Restart = "Перезапустите Проводник";
    private const string SignIn = "Выйдите из учётной записи и войдите снова";
    private const string Refresh = "Обновите представление или откройте окно заново";

    public static readonly ExplorerOption[] Options =
    [
        Option("TWEAK-001", "Расширения файлов", "Показывать суффиксы известных типов файлов.",
            Advanced, "HideFileExt", on: 0, off: 1),
        Option("TWEAK-002", "Скрытые файлы и папки", "Показывать скрытые элементы. Защищённые системные файлы не затрагиваются.",
            Advanced, "Hidden", off: 2),
        Option("F137", "Открывать «Этот компьютер»", "При отключении новым окнам вернётся раздел «Главная» или «Быстрый доступ».",
            Advanced, "LaunchTo", off: 2, followUp: Refresh),
        Option("F138", "«Этот компьютер» на рабочем столе", "Значок виден, если разрешён показ значков рабочего стола.",
            Shell + @"\HideDesktopIcons\NewStartPanel", "{20D04FE0-3AEA-1069-A2D8-08002B30309D}", on: 0, off: 1, followUp: Refresh),
        new(new UserSetting("F139", "Убрать окончание «Ярлык»", Explorer, Templates, "ShortcutNameTemplate",
                RegistryValueKind.String, Restart, (value, _) => Validate("F139", 10240, value is null or "%s.lnk")),
            "Только новые ярлыки. Отключение убирает шаблон и возвращает именование Windows.", 10240, false, "%s.lnk"),
        Option("F140", "Часто используемые папки", "Показывать их в быстром доступе. Закреплённые папки останутся.",
            Shell, "ShowFrequent"),
        Option("F141", "Флажки выбора", "Отмечать файлы и папки флажками. В режиме планшета флажки могут оставаться включёнными.",
            Advanced, "AutoCheckSelect"),
        Option("F142", "История недавних документов", "Влияет на Проводник, «Пуск» и списки переходов. Откат настройки не вернёт утраченную историю.",
            Advanced, "Start_TrackDocs", caution: true),
        new(new DeleteConfirmation(), "Просить подтверждение при перемещении в корзину. Отключение увеличивает риск случайного удаления.",
            10240, true, 1, 0),
        Option("F152.Apps", "Тёмная тема приложений", "Отключите для светлой темы. Учитывается приложениями, использующими тему Windows.",
            Themes, "AppsUseLightTheme", on: 0, off: 1, build: 14393, followUp: "Откройте приложения заново или войдите в Windows повторно"),
        Option("F152.System", "Тёмная тема оболочки", "Меняет оформление панели задач и меню «Пуск». Отключите для светлой темы.",
            Themes, "SystemUsesLightTheme", on: 0, off: 1, build: 18362),
        Option("F151", "Эффекты прозрачности", "Прозрачность поддерживаемых поверхностей Windows. Энергосбережение может ограничить эффект.",
            Themes, "EnableTransparency"),
        Input("F148", "Цвет выделения", "Для классических элементов Windows. Современные приложения могут использовать собственные цвета. Проверьте контраст текста.",
            @"Control Panel\Colors", "Hilight", "#RRGGBB", SignIn),
        Input("F147", "Имя новых папок", "Шаблон Проводника также может влиять на новые файлы. Существующие имена сохранятся.",
            Templates, "RenameNameTemplate", "Имя без расширения", Restart),
        Option("F154", "«Завершить задачу» на панели задач", "Добавляет команду в меню приложения. Использование команды может привести к потере несохранённых данных.",
            Advanced + @"\TaskbarDeveloperSettings", "TaskbarEndTask", build: 22631, caution: true),
        Input("F156", "Задержка открытия подменю", "Время наведения в классических меню. Не влияет на скорость первого открытия контекстного меню.",
            @"Control Panel\Desktop", "MenuShowDelay", "0–5000 мс", SignIn),
        Option("F145", "Галерея Проводника", "Показывать раздел на панели навигации. Фотографии и папки сохраняются.",
            GalleryClass, Pinned, build: 22631),
        new(new StickyKeys(1, "Залипание клавиш"), "Нажимать клавиши сочетаний по очереди. Остальные параметры специальных возможностей сохраняются.", 10240, true, 1, 0),
        new(new StickyKeys(4, "Залипание клавиш по Shift"), "Разрешить переключение пятикратным нажатием Shift.", 10240, true, 1, 0),
        Option("F200.Widgets", "Виджеты на панели задач", "Показывать кнопку виджетов. На новых сборках Windows может блокировать запись.",
            Advanced, "TaskbarDa", build: 22000),
        Option("F200.TaskView", "Представление задач", "Показывать кнопку на панели задач. Сочетание Win+Tab остаётся доступным.",
            Advanced, "ShowTaskViewButton"),
        Option("F201", "Динамический контент поиска", "Подборки и подсказки Windows Search. Не меняет локальный индекс.",
            @"Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsDynamicSearchBoxEnabled", build: 22621, followUp: SignIn),
        Option("F202", "История буфера обмена", "Windows может хранить скопированные данные. При отключении история может быть утрачена. Откат вернёт только настройку.",
            @"Software\Microsoft\Clipboard", "EnableClipboardHistory", build: 17763, followUp: SignIn, caution: true)
    ];

    public static IEnumerable<IChangeTarget> All => Options.Select(x => x.Target);

    internal sealed record State(object? Value, string Text, bool Enabled);

    public static List<State> ReadStates(CancellationToken token)
    {
        var states = new List<State>();
        foreach (var option in Options)
        {
            token.ThrowIfCancellationRequested();
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, option.Build))
            {
                states.Add(new(null, string.Format(L.T("Не поддерживается. Требуется {0}"),option.Versions), false));
                continue;
            }
            object? value;
            try { value = option.Target.Read(); }
            catch (Exception ex)
            {
                states.Add(new(null, L.T("Ошибка чтения.") + " " + L.T(ex.Message), false));
                continue;
            }
            // Reject unrecognised values before they could become a non-restorable history entry.
            try
            {
                option.Target.Validate(value, restoring: true);
                states.Add(new(value, option.Describe(value), true));
            }
            catch (Exception ex)
            {
                string description = ex is InvalidDataException ? "Неизвестно" : option.Describe(value);
                states.Add(new(value, L.T(description) + " · " + L.T("Только чтение.") + " " + L.T(ex.Message), false));
            }
        }
        return states;
    }

    private static ExplorerOption Option(string id, string title, string description, string path, string name,
        int on = 1, int off = 0, int build = 10240, string followUp = Restart, bool caution = false)
    {
        var category = path == Themes || id is "F154" or "F200.Widgets" or "F200.TaskView" or "F201" or "F202" ? Personal : Explorer;
        return new(new UserSetting(id, title, category, path, name, RegistryValueKind.DWord, followUp,
            (value, restoring) => Validate(id, build, Equals(value, on) || Equals(value, off) ||
                restoring && (value is null || id == "F137" && value is 3 or 4 && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)))),
            description, build, caution, on, off);
    }

    private static ExplorerOption Input(string id, string title, string description, string path, string name, string hint, string followUp) =>
        new(new UserSetting(id, title, Personal, path, name, RegistryValueKind.String, followUp,
            (value, restoring) => Validate(id, 10240, value is null && restoring || value is string s && IsValid(id, s))),
            description, 10240, true, InputHint: hint);

    internal static bool IsValid(string id, string s) => id switch
    {
        "F147" => s.Length is > 0 and <= 80 && s.Trim() == s && !s.EndsWith('.') &&
                  s.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !s.Contains('%') &&
                  !s.Any(c => char.GetUnicodeCategory(c) == UnicodeCategory.Format || char.IsSurrogate(c)) &&
                  !Regex.IsMatch(s, @"^(CON|PRN|AUX|NUL|CLOCK\$|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *(?:\.|$)",
                      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        "F148" => s.Length <= 11 && s.Split(' ') is { Length: 3 } channels &&
                  channels.All(c => byte.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out _)),
        "F156" => s.Length <= 4 && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var delay) && delay <= 5000,
        _ => false
    };

    public static string ToInput(string id, object? value)
    {
        if (value is not string s || !IsValid(id, s)) return "";
        return id == "F148" ? "#" + string.Concat(s.Split(' ').Select(c => byte.Parse(c).ToString("X2"))) : s;
    }

    public static string ParseInput(string id, string text)
    {
        if (id == "F148" && OverlayOptions.IsColor(text))
            return string.Join(" ", Convert.FromHexString(text.AsSpan(1)));
        if (id != "F148" && IsValid(id, text)) return text;
        throw new ArgumentException(L.T(id switch
        {
            "F148" => "Введите цвет в формате #RRGGBB.",
            "F156" => "Введите целое число от 0 до 5000.",
            _ => "Введите допустимое имя Windows до 80 символов без %, конечной точки и пробелов по краям."
        }));
    }

    private static void Validate(string id, int build, bool supported)
    {
        if (!supported) throw new InvalidDataException(L.T("Значение вне поддерживаемого диапазона."));
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, build) || !Environment.Is64BitProcess ||
            !File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")))
            throw new PlatformNotSupportedException(L.T("Для настройки нужна поддерживаемая настольная Windows x64 с Проводником."));
        ManagementGuard.RequireLocal();
        CheckPolicies(id);
        if (id == "F145")
        {
            using var registration = Registry.LocalMachine.OpenSubKey(GalleryClass);
            using var folder = Registry.LocalMachine.OpenSubKey(Shell + @"\Desktop\NameSpace\" + Gallery);
            if (registration?.GetValue(Pinned) is not 1 || folder == null || folder.GetValue("HiddenByDefault") is not (null or 0))
                throw new InvalidOperationException(L.T("Регистрация Галереи в Windows не подтверждена."));
        }
    }

    // Read-only guard. Even an explicitly disabled policy belongs to its administrator.
    private static void CheckPolicies(string id)
    {
        string[] names = id switch
        {
            "TWEAK-003" => ["ConfirmFileDelete", "NoRecycleFiles", "NoPropertiesRecycleBin"],
            "F138" => ["NoDesktop", "NoDispDesktopPage", "NoDispCPL"],
            "F140" or "F142" => ["NoRecentDocsHistory", "NoRecentDocsMenu", "NoInstrumentation", "ClearRecentDocsOnExit", "NoFolderOptions"],
            "F152.Apps" or "F152.System" or "F151" or "F148" =>
                ["NoThemesTab", "NoChangingTheme", "NoChangingColor", "NoDispAppearancePage", "NoDispCPL", "ThemeFile"],
            "F145" => [Gallery, "NoFolderOptions"],
            "F200.Widgets" => ["AllowNewsAndInterests", "DisableWidgetsBoard", "NoSetTaskbar", "TaskbarLockAll"],
            "F200.TaskView" => ["HideTaskViewButton", "NoSetTaskbar", "TaskbarLockAll"],
            "F201" => ["EnableDynamicContentInWSB", "DisableSearchBoxSuggestions", "DisableWebSearch", "ConnectedSearchUseWeb"],
            "F202" => ["AllowClipboardHistory", "AllowCrossDeviceClipboard"],
            "F154" => ["NoSetTaskbar", "NoTrayContextMenu", "NoTaskGrouping", "DisableTaskMgr"],
            _ => ["NoFolderOptions"]
        };
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        foreach (var path in new[] { @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer",
            @"Software\Microsoft\Windows\CurrentVersion\Policies\System", @"Software\Policies\Microsoft\Windows\Explorer",
            @"Software\Policies\Microsoft\Windows\Personalization", @"Software\Policies\Microsoft\Windows\System",
            @"Software\Policies\Microsoft\Windows\Control Panel\Desktop",
            @"Software\Microsoft\Windows\CurrentVersion\Policies\NonEnum",
            @"Software\Policies\Microsoft\Dsh", @"Software\Policies\Microsoft\Windows\Windows Search" })
        {
            using var key = hive.OpenSubKey(path);
            if (key?.GetValueNames().Intersect(names, StringComparer.OrdinalIgnoreCase).FirstOrDefault() is string policy)
                throw new InvalidOperationException(string.Format(L.T("Обнаружена политика {0}. Изменение заблокировано."), policy));
        }
    }

    // Change only the selected bit. Never persist transient modifier states in the journal.
    internal static uint SetStickyBit(uint flags, uint bit, bool enabled) =>
        enabled ? flags | bit : flags & ~bit;

    private sealed record StickyKeys(uint Bit, string Title) : IChangeTarget
    {
        public string Id => Bit == 1 ? "F182" : "F182.Shortcut";
        public string Category => Personal;
        public string Scope => "HKCU · STICKYKEYS · " + (Bit == 1 ? "SKF_STICKYKEYSON" : "SKF_HOTKEYACTIVE");
        public string FollowUp => "Без перезагрузки";

        [StructLayout(LayoutKind.Sequential)]
        private struct StickyState { public uint Size, Flags; }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool Parameters(uint action, uint size, ref StickyState state, uint options);

        private static StickyState Get()
        {
            var state = new StickyState { Size = (uint)Marshal.SizeOf<StickyState>() };
            if (!Parameters(0x003A, state.Size, ref state, 0))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            if ((state.Flags & 2) == 0) throw new PlatformNotSupportedException(L.T("Залипание клавиш недоступно."));
            return state;
        }

        public object Read() => (Get().Flags & Bit) == 0 ? 0 : 1;
        public void Validate(object? value, bool restoring)
        {
            if (value is not (0 or 1)) throw new InvalidDataException();
            ManagementGuard.RequireLocal();
        }
        public void Write(object? value)
        {
            var state = Get();
            state.Flags = SetStickyBit(state.Flags, Bit, value is 1);
            // SPI_SETSTICKYKEYS, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE
            if (!Parameters(0x003B, state.Size, ref state, 3))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    // Work with the shell preference, never with the ConfirmFileDelete policy or the entire ShellState blob.
    private sealed class DeleteConfirmation : IChangeTarget
    {
        public string Id => "TWEAK-003";
        public string Title => "Подтверждение удаления";
        public string Category => Explorer;
        public string Scope => "Текущий пользователь · Корзина · SSF_NOCONFIRMRECYCLE";
        public string FollowUp => "Применяется при следующем удалении";
        private const uint NoConfirm = 1 << 2;
        private const uint Mask = 0x8000;

        [StructLayout(LayoutKind.Sequential, Size = 32)]
        private struct ShellState { public uint Flags; }

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern void SHGetSetSettings(ref ShellState state, uint mask, bool write);

        public object Read()
        {
            // The API has no error return. Reject inconsistent / untouched output.
            ShellState first = default, second = new() { Flags = NoConfirm };
            SHGetSetSettings(ref first, Mask, false);
            SHGetSetSettings(ref second, Mask, false);
            if (((first.Flags ^ second.Flags) & NoConfirm) != 0)
                throw new IOException(L.T("Не удалось прочитать настройку корзины."));
            return (first.Flags & NoConfirm) == 0 ? 1 : 0;
        }

        public void Validate(object? value, bool restoring) => ExplorerSettings.Validate(Id, 10240, value is 0 or 1);
        public void Write(object? value)
        {
            var state = new ShellState { Flags = value is 0 ? NoConfirm : 0 };
            SHGetSetSettings(ref state, Mask, true);
        }
    }
}
