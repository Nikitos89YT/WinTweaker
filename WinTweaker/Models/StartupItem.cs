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

        public bool CanToggle { get; set; }

        public bool IsLegacy { get; init; }

        public System.Windows.Media.ImageSource? Icon { get; set; }

        public string DisplaySource => Source
            .Replace("Registry", "Реестр")
            .Replace("Startup Folder", "Папка")
            .Replace(" (текущий пользователь)", " · пользователь")
            .Replace(" (все пользователи)", " · все");

        public string DisplayType => ItemType switch
        {
            "Registry" when IsLegacy => "Архив WinTweaker",
            "Registry" => RegistrySubKey.EndsWith("RunOnce") ? "Однократно" : "При входе",
            "StartupFolder" => "При входе",
            _ when LogonIndex > 0 => $"Триггер №{LogonIndex}",
            _ => ItemType
        };

        public string StatusText => IsEnabled ? "Включено" : "Отключено";
    }
}
