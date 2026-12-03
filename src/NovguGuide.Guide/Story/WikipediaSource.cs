using System.Text.RegularExpressions;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Story;

public sealed record SourceDocument(Source Source, string Text, int Tier = 3);

public sealed class WikipediaSource(HttpClient http, GuideOptions options)
{
    public string Name => "wikipedia";

    public async Task<IReadOnlyList<SourceDocument>> FindAsync(ObjectRef obj, string language, CancellationToken ct)
    {
        var lang = LangOf(language);
        string? title = null;
        var tagged = obj.SourceRefs.FirstOrDefault(r => r.StartsWith("wikipedia:", StringComparison.Ordinal));
        if (tagged is not null)
        {
            var parts = tagged["wikipedia:".Length..].Split(':', 2);
            if (parts.Length == 2) { lang = parts[0]; title = parts[1]; }
        }
        var api = $"https://{lang}.wikipedia.org/w/api.php";
        if (title is null)
        {
            var q = $"{api}?action=query&list=search&srlimit=3&format=json&formatversion=2&srsearch={HttpJson.Q(obj.Name + " Новгород")}";
            var s = await HttpJson.GetAsync(http, Name, q, options.Sources.TimeoutSeconds, ct);
            title = s["query"]?["search"]?.AsArray()
                .Select(x => x!["title"]!.GetValue<string>())
                .FirstOrDefault(t => new[] { obj.Name }.Concat(obj.Aliases).Any(n => TextNorm.MatchScore(n, t) >= 0.6));
            if (title is null) return [];
        }

        var url = $"{api}?action=query&prop=extracts|info&inprop=url&explaintext=1&exsectionformat=plain&redirects=1&format=json&formatversion=2&titles={HttpJson.Q(title)}";
        var root = await HttpJson.GetAsync(http, Name, url, options.Sources.TimeoutSeconds, ct);
        var page = root["query"]?["pages"]?.AsArray().FirstOrDefault();
        var text = page?["extract"]?.GetValue<string>();
        var pageUrl = page?["fullurl"]?.GetValue<string>();
        if (page?["missing"] is not null || string.IsNullOrWhiteSpace(text) || pageUrl is null) return [];
        return
        [
            new SourceDocument(new Source
            {
                Url = pageUrl, Title = page!["title"]!.GetValue<string>(), Publisher = $"Википедия ({lang}), CC BY-SA 4.0",
                RetrievedAt = DateTimeOffset.UtcNow,
            }, Regex.Replace(text, @"\n{3,}", "\n\n"), Tier: 2),
        ];
    }

    internal static string LangOf(string bcp47) => bcp47.Split('-')[0].ToLowerInvariant() is { Length: >= 2 and <= 3 } l ? l : "ru";
}
