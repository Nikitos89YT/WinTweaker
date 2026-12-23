namespace WinTweaker.Services;

internal sealed record FeatureLink(string Name, string Route, string Keywords, string Filter = "", int Category = 0)
{
    public string DisplayName => L.T(Name);
    public string Section => L.T(Route switch
    {
        "Tweaks" => Category switch { 3 => "Твики · Проводник", 4 => "Твики · Персонализация", _ => "Твики" },
        "Unlocker" => "Unlocker · " + Filter,
        "Home" => "Главная", "Restore" => "Восстановление", "Power" => "Электропитание",
        "Settings" or "Appearance" => "Настройки", "Monitor" => "Мониторинг",
        "Network" => "Сеть", "Startup" => "Автозагрузка", _ => "Инструменты"
    });

    private static readonly string[] English =
    [
        "file extensions show", "show hidden files folders", "open this pc", "desktop icon this pc",
        "shortcut suffix", "frequent folders quick access", "selection checkboxes", "recent documents history",
        "delete confirmation recycle bin", "apps light dark theme", "system shell light dark theme",
        "transparency effects", "highlight color", "new folder name", "end task taskbar", "context menu delay", "gallery file explorer", "sticky keys accessibility",
        "sticky keys shortcut shift", "widgets taskbar", "task view button taskbar", "search highlights", "clipboard history"
    ];

    private static string PolicyKeywords(string id) => id switch
    {
        "POL-01" => "task manager taskmgr",
        "POL-02" => "registry editor regedit",
        "POL-03" => "command prompt console",
        "POL-04" => "management console snap-ins",
        "POL-05" => "control panel settings",
        "POL-06" => "run dialog win+r",
        "POL-07" or "POL-08" => "drive access visibility",
        "POL-09" => "start search",
        "POL-10" => "file explorer context menu",
        "POL-11" => "folder options",
        "POL-12" => "security tab",
        "POL-13" => "file menu",
        "POL-14" or "POL-24" => "shutdown power options",
        "POL-15" => "common programs",
        "POL-16" or "POL-28" => "sign out log off",
        "POL-17" => "desktop wallpaper background",
        "POL-18" => "windows key hotkeys keyboard shortcuts",
        "POL-19" or "POL-22" => "taskbar context menu",
        "POL-20" => "lock workstation",
        "POL-21" => "change password",
        "POL-23" => "group policy update",
        "POL-25" => "start menu context",
        "POL-26" or "POL-27" => "system restore configuration",
        "F401" => "blocked apps applications",
        "F402" => "image file execution options",
        _ => ""
    };

    internal static readonly FeatureLink[] All =
    [
        new("Главная · сведения о компьютере","Home","home system information hardware cpu ram gpu processor memory motherboard windows display дисплей память процессор видеокарта материнская системная плата монитор tpm secure boot виртуализация vbs изоляция защита целостность памяти credential guard дата установки разрядность сборка install date build security hypervisor ядра потоки модули cores threads modules uptime время работы"),
        new("Аккумулятор и накопители","Home","battery report health storage disks ssd hdd volumes free space partitions разделы тома диски заряд батарея отчёт износ ёмкость циклы свободное место powercfg"),
        new("Твики Windows","Tweaks","tweaks filter reset search категории фильтр поиск сбросить"),
        new("Игровой режим Windows","Tweaks","game mode","",1),
        new("Экран и разрешение","Tweaks","monitor stretch resolution hz частота растяжение","",2),
        new("Проводник · перезапуск оболочки","Tweaks","restart explorer", "",3),
        new("Персонализация Windows","Tweaks","personalization appearance","",4),
        .. ExplorerSettings.Options.Select((o,i) => new FeatureLink(o.Target.Title,"Tweaks",
            $"{o.Target.Id} {o.Description} {o.Target.Scope} {English.ElementAtOrDefault(i)}",
            o.Target.Id, o.Target.Category == ExplorerSettings.Explorer ? 3 : 4)),
        new("Диагностика ограничений","Unlocker","unlocker restrictions policies политики hkcu hklm диспетчер задач test restore block тест блокировка восстановление проверить все фильтр источник конфликт"),
        .. UserRestriction.All.Select(r => new FeatureLink(r.Title,"Unlocker",$"{r.Id} {r.Description} {r.ValueName} {r.Scope} {PolicyKeywords(r.Id)}",r.Id)),
        new("Автозагрузка и задания планировщика","Startup","startup tasks triggers scheduler logon run runonce shell userinit winlogon migration migrate legacy перенос старой записи автозапуск задания триггеры входа системные записи"),
        new("Сеть и DNS","Network","network ethernet wifi адаптер кэш tcp ip winsock"),
        new("Мониторинг · Live Monitor","Monitor","fps overlay cpu gpu ram network charts usage history нагрузка процессор видеокарта память сеть оверлей графики история загрузка"),
        new("История изменений и откат","Restore","restore center undo history conflict export clear json журнал конфликт экспорт восстановить очистить фильтр"),
        new("Точки восстановления Windows","Restore","restore point мастер"),
        new("Копия настроек WinTweaker","Restore","backup export import импорт экспорт"),
        new("Электропитание и схемы","Power","power plan sleep display timeout сон таймаут гибернация экран"),
        new("Таймер выключения","Power","F195 F196 shutdown timer cancel отменить отмена"),
        new("Инструменты Windows","Tools","tools обслуживание проводник панель управления журнал событий task manager"),
        new("Проверка диска и системных файлов","Tools","repair sfc dism chkdsk восстановление"),
        new("Очистка временных файлов","Tools","cleanup temp cache корзина эскизы кэш"),
        new("Драйверы","Drivers","device manager devmgmt диспетчер устройств проблемы driver manager экспорт"),
        new("Приложения Windows","Apps","installed apps каталог"),
        new("Пакеты AppX","Packages","uwp packages текущий пользователь"),
        new("Диспетчер процессов","Processes","process manager pid ram cpu"),
        new("Службы Windows","ServiceList","services зависимости тип запуска"),
        new("Дополнительные компоненты","Components","optional features netfx3 directplay .net framework 3.5 сбои ошибки клавиши accessibility crashes"),
        new("Внешний вид и оформление оверлея","Appearance","appearance accent color theme overlay compact panel inline dark light тема акцент плотность цвет"),
        new("Настройки WinTweaker","Settings","settings administrator startup подтверждения уведомления администратор"),
        new("Переназначение клавиш","Diagnostics","F405 keyboard remap scancode map раскладка","Keys"),
        new("Ассоциации файлов","Diagnostics","F409 file associations registered extensions типы расширения","Associations"),
        new("Библиотека планировщика заданий","Diagnostics","F413 F414 task scheduler library trigger action arguments author команды аргументы действия триггеры автор","Tasks"),
        new("Гибернация и быстрый запуск","Power","F186 hibernate hibernation fast startup"),
        new("Пределы процессора","Power","F194 cpu processor minimum maximum state ac dc минимум максимум аккумулятор от сети"),
        new("Язык Windows, регион и часовой пояс","Home","F216 region time zone language"),
        new("Активация Windows","Home","F257 activation license status лицензия"),
        new("Копирование и экспорт отчёта о ПК","Home","F223 F224 export copy pc report txt сводка характеристики отчёт копировать"),
        new("Приватность и копирование данных сети","Network","F244 F245 privacy hide copy adapter скрыть сведения копировать"),
        new("Сетевой адаптер","Network","enable disable включить отключить"),
        new("Пресеты и очистка кэша DNS","Network","flush dns cache servers preset google cloudflare automatic очистить серверы"),
        new("Сброс Winsock и TCP/IP","Network","network reset tcp ip"),
        new("Язык интерфейса","Settings","F206 language russian english русский английский"),
        new("Видимость разделов","Settings","F207 navigation hidden sections show hide меню скрыть навигация"),
        new("Проверить обновления","Settings","F213 github check updates version версия релиз"),
        new("Журнал ошибок WinTweaker","Settings","F214 error log export clear txt экспорт очистить"),
        new("Закрытие в трей","Settings","F430 close minimize tray exit выход сворачивать"),
        new("Подтверждения и уведомления","Settings","confirm dangerous actions notifications admin права администратора запуск"),
        new("Резервная копия и защита настроек","Settings","backup before changes restore point точка восстановления безопасность"),
        new("Настройки таблицы автозагрузки","Settings","startup columns order width system items колонки столбцы ширина порядок системные записи"),
        new("Сброс и файл настроек","Settings","reset defaults open settings file json about о программе"),
        new("Ожидающие действия","Restore","F255 pending restart explorer reboot sign out выход перезапуск перезагрузка"),
        new("Возврат игрового режима и разрешения","Restore","rollback game mode resolution restore оригинал экран"),
        new("Копировать команду и открыть расположение","Startup","copy command open location startup folder папка автозагрузки winlogon runonce"),
        new("Управление автозагрузкой","Startup","enable disable startup entries filter включить отключить записи фильтр"),
        new("Пауза и фильтры процессов","Processes","F228 F229 F230 pause resume refresh filter memory ram память обновление владелец owner"),
        new("Завершить процесс","Processes","F232 terminate end process task"),
        new("Отдельное окно поверх остальных","Processes","F236 F237 F254 processes window topmost pin columns layout процессы столбцы"),
        new("Свойства и расположение файла","Processes","processes file properties open folder copy путь копировать папка"),
        new("Службы и зависимости","ServiceList","service dependencies startup type status path copy путь состояние запуск копировать оснастка служб"),
        new("Удаление и восстановление приложений","Apps","store restore register remove uninstall appx магазин регистрация каталог"),
        .. WindowsAppsService.Entries.Select(app => new FeatureLink(app.Title,"Apps",app.Package)),
        new("Размер и издатель AppX","Packages","publisher version size package family location framework версия расположение"),
        new("Экспорт драйверов","Drivers","export backup drivers devices inf provider устройства поставщик"),
        new("Установка компонентов Windows","Components","install .net 3.5 directplay netfx3 optional features 2.0 3.0 установка старые приложения"),
        new("Журнал сбоев приложений","Components","crash events application errors 1000 1002 ошибки события"),
        new("Восстановление Windows","Tools","полное исправление repair sfc scannow dism checkhealth scanhealth restorehealth образ chkdsk"),
        new("Предпросмотр безопасной очистки","Tools","safe cleanup preview корзина recycle bin user windows temp временные файлы пользователя"),
        new("Очистка кэша шейдеров DirectX","Tools","directx shader cache cleanup"),
        new("Кэш значков и эскизов","Tools","icon thumbnail cache cleanup очистка иконки миниатюр миниатюры"),
        new("Оптимизация доставки","Tools","delivery optimization cache cleanup очистка кэша обновлений"),
        new("Перезапустить Проводник","Tools","restart windows explorer"),
        new("Диспетчер задач Windows","Tools","task manager taskmgr"),
        new("Управление дисками","Tools","disk management diskmgmt"),
        new("Просмотр событий","Tools","event viewer eventvwr"),
        new("Монитор ресурсов","Tools","resource monitor resmon"),
        new("Свойства системы","Tools","system properties sysdm свойства системы"),
        new("Панель управления","Tools","control panel"),
        new("Сетевые подключения","Tools","network connections ncpa"),
        new("Настройки Live Monitor","Appearance","overlay metrics graphs labels size color position click through opacity padding spacing radius ram gb compact panel inline preset угол положение подписи метрики графики клики порядок размер фон прозрачность отступ интервал радиус пресет пропуск гб"),
        new("Оформление приложения","Appearance","custom accent hex system theme density animations reset системная тема анимации акцент сброс компактная плотность"),
        new("Показать и разблокировать оверлей","Home","live monitor overlay unlock show hide click through"),
        new("Выбор игры для FPS","Monitor","presentmon game select process процесс игра оверлей")
    ];

    internal static IEnumerable<FeatureLink> Find(string query)
    {
        string[] words = query.Trim().Replace('ё','е').Split(' ',StringSplitOptions.RemoveEmptyEntries);
        return All.Where(link =>
        {
            if (!Sections.Searchable(link.Route)) return false;
            string data = $"{L.English(link.Name)} {link.Name} {link.Section} {link.Route} {link.Keywords}".Replace('ё','е');
            return words.All(word => data.Contains(word,StringComparison.OrdinalIgnoreCase));
        }).OrderByDescending(link => link.Name.StartsWith(query.Trim(),StringComparison.OrdinalIgnoreCase) || L.English(link.Name).StartsWith(query.Trim(),StringComparison.OrdinalIgnoreCase));
    }
}