using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WinTweaker.Services;

internal sealed record Release(string Tag, Version Number, string Suffix, bool Preview) : IComparable<Release>
{
    internal string Url => "https://github.com/Nikitos89YT/WinTweaker/releases/tag/" + Uri.EscapeDataString(Tag);
    internal static Release? Parse(string tag, bool preview)
    {
        if (tag.Length > 120) return null;
        var match = Regex.Match(tag, @"\A[vV]?([0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?)(?:-([0-9a-zA-Z-]+(?:\.[0-9a-zA-Z-]+)*))?(?:\+[0-9a-zA-Z.-]+)?\z");
        if (!match.Success || !Version.TryParse(match.Groups[1].Value, out var v)) return null;
        string suffix = match.Groups[2].Value;
        return new(tag, new(v.Major,v.Minor,v.Build,Math.Max(v.Revision,0)), suffix, preview || suffix.Length > 0);
    }

    public int CompareTo(Release? other)
    {
        if (other == null) return 1;
        int n = Number.CompareTo(other.Number);
        if (n != 0) return n;
        if (Preview != other.Preview) return Preview ? -1 : 1;
        var a = Suffix.Split('.');
        var b = other.Suffix.Split('.');
        for (int i = 0; i < Math.Min(a.Length,b.Length); i++)
        {
            bool x = a[i].Length != 0 && a[i].All(char.IsAsciiDigit);
            bool y = b[i].Length != 0 && b[i].All(char.IsAsciiDigit);
            if (x != y) return x ? -1 : 1;
            if (x && a[i].Length != b[i].Length) return a[i].Length.CompareTo(b[i].Length);
            int c = string.CompareOrdinal(a[i], b[i]);
            if (c != 0) return c;
        }
        return a.Length.CompareTo(b.Length);
    }
}

internal static class Releases
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 4 * 1024 * 1024 };

    internal static async Task<Release[]> CheckAsync(HttpClient? client = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var list = new List<Release>();
        for (int page = 1; page <= 10; page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"https://api.github.com/repos/Nikitos89YT/WinTweaker/releases?per_page=100&page={page}");
            request.Headers.UserAgent.ParseAdd("WinTweaker/" + typeof(App).Assembly.GetName().Version!.ToString(3));
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await (client ?? Client).SendAsync(request, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                throw new HttpRequestException("GitHub", null, response.StatusCode);
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array) throw new InvalidDataException();
            foreach (var item in root.EnumerateArray())
            {
                if (item.GetProperty("draft").GetBoolean()) continue;
                var tag = item.GetProperty("tag_name").GetString();
                if (string.IsNullOrWhiteSpace(tag)) throw new InvalidDataException();
                // Older GitHub releases may have a non-version tag such as "WinTweaker".
                if (Release.Parse(tag, item.GetProperty("prerelease").GetBoolean()) is Release release)
                    list.Add(release);
            }
            if (root.GetArrayLength() < 100)
            {
                var current = Release.Parse(typeof(App).Assembly.GetName().Version!.ToString(), false)!;
                return list.Where(r => r.CompareTo(current) > 0).GroupBy(r => r.Preview)
                    .Select(g => g.Max()!).OrderBy(r => r.Preview).ToArray();
            }
        }
        throw new InvalidDataException();
    }
}
