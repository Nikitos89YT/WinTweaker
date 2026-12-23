namespace WinTweaker.Services;

internal static class Sections
{
    internal static readonly Dictionary<string,string> Optional = new()
    {
        ["Tweaks"]="Твики", ["Unlocker"]="Unlocker", ["Startup"]="Автозагрузка",
        ["Network"]="Сеть", ["Monitor"]="Мониторинг", ["Restore"]="Восстановление",
        ["Power"]="Электропитание", ["Tools"]="Инструменты", ["Appearance"]="Внешний вид"
    };
    internal static bool Visible(string key) => !SettingsService.Current.HiddenSections.Contains(key);
    internal static bool Searchable(string route) => Visible(route is "Packages" or "Processes" or "ServiceList"
        or "Apps" or "Drivers" or "Components" or "Diagnostics" ? "Tools" : route);
}
