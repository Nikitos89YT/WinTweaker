using System.Text.Json;
using System.Windows.Markup;

namespace WinTweaker.Services;

// The original Russian copy is also the stable fallback. Only UI strings are localized.
// History records, registry paths, command arguments and persisted identifiers stay unchanged.
internal static class L
{
    private static readonly Lazy<Dictionary<string,string>> Strings = new(() =>
    {
        var result = new Dictionary<string,string>(StringComparer.Ordinal);
        var assembly = typeof(App).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".en.json",StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            foreach (var pair in JsonSerializer.Deserialize<Dictionary<string,string>>(stream)!)
                result[pair.Key] = pair.Value;
        }
        return result;
    });

    internal static string English(string key) => Strings.Value.GetValueOrDefault(key, key);
    internal static bool IsEnglish { get; private set; }
    internal static string T(string key) => IsEnglish ? English(key) : key;
    internal static string F(FormattableString message) =>
        string.Format(T(message.Format), message.GetArguments());

    private static bool initialized;
    internal static void Initialize()
    {
        if (initialized) return;
        initialized = true;
        IsEnglish = SettingsService.Current.Language == "en";
    }
}

[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider provider) => L.T(key);
}
