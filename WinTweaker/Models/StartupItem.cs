using WinTweaker.Services;

namespace WinTweaker.Models
{
    public class StartupItem
    {
        public string Name { get; set; } = "";

        public string Command { get; set; } = "";

        public string Source { get; set; } = "";

        public string Location { get; set; } = "";

        public bool IsEnabled { get; set; }

        public string ItemType { get; set; } = "";

        public string RegistryRoot { get; set; } = "";

        public string RegistrySubKey { get; set; } = "";

        public string RegistryValueName { get; set; } = "";

        // ВАЖНО:
        // StartupService хранит здесь числовое значение
        // типа реестра.
        public int RegistryValueKind { get; set; }

        public string StartupApprovedSubKey { get; set; } = "";

        public string OriginalPath { get; set; } = "";

        public int LogonIndex { get; set; }

        public string TaskDetails { get; init; } = "";
        public string TaskState { get; init; } = "";

        internal bool Matches(string query, int status) =>
            (status switch
            {
                0 => true, 1 => KnownState && IsEnabled, 2 => KnownState && !IsEnabled,
                3 => LogonIndex > 0, 4 => TaskState == "Running", 5 => TaskState == "Disabled",
                _ => false
            }) && $"{Name} {DisplaySource} {Command} {Location} {TaskDetails}".Contains(query, StringComparison.CurrentCultureIgnoreCase);

        public bool CanToggle { get; set; }

        public bool IsLegacy { get; init; }

        public System.Windows.Media.ImageSource? Icon { get; set; }

        public string DisplaySource => L.IsEnglish ? L.T(Source) : Source
            .Replace("Registry", "Реестр")
            .Replace("Startup Folder", "Папка")
            .Replace(" (текущий пользователь)", " · пользователь")
            .Replace(" (все пользователи)", " · все");

        public string DisplayType => ItemType switch
        {
            "Registry" when IsLegacy => L.T("Архив WinTweaker"),
            "Registry" => RegistrySubKey.EndsWith("RunOnce") ? L.T("Однократно") : L.T("При входе"),
            "StartupFolder" => L.T("При входе"),
            _ when LogonIndex > 0 => L.F($"Триггер №{LogonIndex}"),
            _ => ItemType
        };

        private bool KnownState => LogonIndex == 0 || TaskState is "Ready" or "Running" or "Queued" or "Disabled";
        public string StatusText => L.T(!KnownState ? "Неизвестно" : IsEnabled ? "Включено" : "Отключено");
    }
}
