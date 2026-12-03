using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;
using NovguGuide.Sdk.Yandex;

namespace NovguGuide.Guide.Recognition;

public sealed record ExternalPlace(string Id, string Name, string Kind, GeoPoint Location, string? Photo, double Score);

public sealed class ExternalPlaceFinder(HttpClient http, ILogger<ExternalPlaceFinder> log)
{
    const int Queries = 5;

    const double MinScore = 0.9;

    static readonly Regex SightType = new(
        "church|cathedral|chapel|monastery|mosque|synagogue|temple|museum|gallery|monument|memorial|statue|sculpture|tower|castle|palace|fortress|kremlin|bridge|square|park|garden|" +
        "building|architectural|stair|fountain|theatre|theater|opera|library|ruins|archaeological|landmark|tourist attraction|arch|gate|mausoleum|obelisk|complex",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task<IReadOnlyList<ExternalPlace>> FindAsync(IReadOnlyList<ImageSearchHit> hits, CancellationToken ct)
    {
        var found = new Dictionary<string, (string Title, GeoPoint At, double Score)>();
        try
        {
            foreach (var (name, language) in Names(hits).Take(Queries))
                foreach (var page in await SearchPagesAsync(name, language, ct))
                {
                    var score = Support(page.Title, hits);
                    if (score >= MinScore && (!found.TryGetValue(page.Qid, out var old) || old.Score < score))
                        found[page.Qid] = (page.Title, page.At, score);
                }
            if (found.Count == 0) return [];
            var best = found.OrderByDescending(f => f.Value.Score).Take(6).ToList();
            return await KeepSightsAsync(best.Select(b => (b.Key, b.Value.Title, b.Value.At, b.Value.Score)).ToList(), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning("Photo search: external place lookup failed ({Kind})", ex.GetType().Name);
            return [];
        }
    }

    public static List<(string Name, string Language)> Names(IReadOnlyList<ImageSearchHit> hits)
    {
        var weights = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        for (int rank = 0; rank < Math.Min(hits.Count, 20); rank++)
        {
            var title = hits[rank].PageTitle ?? "";
            title = Regex.Replace(title, @"^(File|Category|Файл|Категория):|\.(jpe?g|png)\b", " ", RegexOptions.IgnoreCase);
            var part = Regex.Split(title, @"\s+[-—–|:]\s+|[|(,.!?«»""]").Select(p => p.Trim()).FirstOrDefault(p => p.Length >= 5);
            if (part is null || part.Length > 80 || part.Split(' ').Length > 8) continue;
            weights[part] = weights.GetValueOrDefault(part) + YandexPhotoMatcher.HostWeight(hits[rank].Host) / (1 + 0.15 * rank);
        }
        return weights.OrderByDescending(w => w.Value).Select(w => (w.Key, Regex.IsMatch(w.Key, "[а-яА-ЯёЁ]") ? "ru" : "en")).ToList();
    }

    public static double Support(string pageTitle, IReadOnlyList<ImageSearchHit> hits)
    {
        var words = YandexPhotoMatcher.Distinctive(Regex.Replace(pageTitle, @"\s*\(.*?\)", ""));
        if (words.Count == 0) return 0;
        double sum = 0;
        for (int rank = 0; rank < Math.Min(hits.Count, 40); rank++)
        {
            var text = TextNorm.Normalize(hits[rank].PageTitle + " " + hits[rank].Passage).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(YandexPhotoMatcher.Key).ToHashSet();
            if (words.All(text.Contains)) sum += YandexPhotoMatcher.HostWeight(hits[rank].Host) / (1 + 0.15 * rank);
        }

        return words.Count == 1 ? sum / 2 : sum;
    }

    async Task<List<(string Qid, string Title, GeoPoint At)>> SearchPagesAsync(string name, string language, CancellationToken ct)
    {
        var url = $"https://{language}.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&generator=search&gsrlimit=4&prop=coordinates|pageprops&ppprop=wikibase_item&colimit=max&gsrsearch={Uri.EscapeDataString(name)}";
        var root = JsonNode.Parse(await http.GetStringAsync(url, ct));
        var result = new List<(string, string, GeoPoint)>();
        foreach (var page in root?["query"]?["pages"]?.AsArray() ?? [])
        {
            var qid = page?["pageprops"]?["wikibase_item"]?.GetValue<string>();
            var at = page?["coordinates"]?[0];
            if (qid is not null && at is not null)
                result.Add((qid, page!["title"]!.GetValue<string>(), new GeoPoint(at["lat"]!.GetValue<double>(), at["lon"]!.GetValue<double>())));
        }
        return result;
    }

    async Task<IReadOnlyList<ExternalPlace>> KeepSightsAsync(List<(string Qid, string Title, GeoPoint At, double Score)> places, CancellationToken ct)
    {
        var entities = await EntitiesAsync(places.Select(p => p.Qid), "claims|labels", ct);
        var typeIds = places.SelectMany(p => Types(entities?[p.Qid])).Distinct().Take(40).ToList();
        var types = typeIds.Count == 0 ? null : await EntitiesAsync(typeIds, "labels", ct);
        var result = new List<ExternalPlace>();
        foreach (var p in places)
        {
            var entity = entities?[p.Qid];
            var labels = Types(entity).Select(t => types?[t]?["labels"]?["en"]?["value"]?.GetValue<string>()).OfType<string>().ToList();
            bool heritage = entity?["claims"]?["P1435"] is not null;
            if (!heritage && !labels.Any(SightType.IsMatch)) continue;
            var name = entity?["labels"]?["ru"]?["value"]?.GetValue<string>() ?? p.Title;
            var image = entity?["claims"]?["P18"]?[0]?["mainsnak"]?["datavalue"]?["value"]?.GetValue<string>();
            var photo = image is null ? null : "https://commons.wikimedia.org/wiki/Special:FilePath/" + Uri.EscapeDataString(image) + "?width=500";
            result.Add(new ExternalPlace("wd:" + p.Qid, name, Kind(labels), p.At, photo, p.Score));
        }
        return result.OrderByDescending(r => r.Score).Take(3).ToList();
    }

    async Task<JsonNode?> EntitiesAsync(IEnumerable<string> ids, string props, CancellationToken ct)
    {
        var url = $"https://www.wikidata.org/w/api.php?action=wbgetentities&format=json&props={props}&languages=ru|en&ids={string.Join("|", ids)}";
        return JsonNode.Parse(await http.GetStringAsync(url, ct))?["entities"];
    }

    static IEnumerable<string> Types(JsonNode? entity) => (entity?["claims"]?["P31"]?.AsArray() ?? [])
        .Select(c => c?["mainsnak"]?["datavalue"]?["value"]?["id"]?.GetValue<string>()).OfType<string>();

    static string Kind(List<string> types)
    {
        var all = string.Join(' ', types).ToLowerInvariant();
        if (Regex.IsMatch(all, "church|cathedral|chapel|mosque|temple|synagogue")) return "temple";
        if (all.Contains("monastery")) return "monastery";
        if (all.Contains("museum")) return "museum";
        if (Regex.IsMatch(all, "monument|memorial|statue|sculpture|obelisk")) return "monument";
        return "place";
    }
}
