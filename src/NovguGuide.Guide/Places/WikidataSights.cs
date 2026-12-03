using System.Globalization;
using System.Text.Json.Nodes;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Places;

public static class WikidataSights
{
    public const int MinSitelinks = 3;

    const string Classes = "wd:Q41176 wd:Q16970 wd:Q44613 wd:Q12518 wd:Q4989906 wd:Q839954 wd:Q109607 wd:Q57821";

    public static string Query(GeoPoint center, int radiusMeters) => $$"""
        SELECT ?item ?itemLabel ?coord ?links (SAMPLE(?cls) AS ?class) WHERE {
          SERVICE wikibase:around { ?item wdt:P625 ?coord. bd:serviceParam wikibase:center "Point({{center.Longitude.ToString(CultureInfo.InvariantCulture)}} {{center.Latitude.ToString(CultureInfo.InvariantCulture)}})"^^geo:wktLiteral; wikibase:radius "{{radiusMeters / 1000}}". }
          ?item wikibase:sitelinks ?links. FILTER(?links >= {{MinSitelinks}})
          VALUES ?cls { {{Classes}} }
          ?item wdt:P31/wdt:P279* ?cls.
          FILTER NOT EXISTS { ?item wdt:P276 ?host. ?host wdt:P31/wdt:P279* wd:Q41176. }
          MINUS { VALUES ?notSight { wd:Q12284 wd:Q159719 } ?item wdt:P31/wdt:P279* ?notSight. }
          FILTER(EXISTS { ?item wdt:P1435 ?protection. } || NOT EXISTS { VALUES ?transport { wd:Q55488 wd:Q928830 wd:Q953806 } ?item wdt:P31/wdt:P279* ?transport. })
          ?item rdfs:label ?itemLabel. FILTER(LANG(?itemLabel) = "ru")
        } GROUP BY ?item ?itemLabel ?coord ?links
        """;

    public static List<CatalogItem> Missing(JsonNode answer, IReadOnlyList<CatalogItem> have)
    {
        var knownIds = have.SelectMany(i => i.Object.SourceRefs).Where(r => r.StartsWith("wikidata:")).Select(r => r["wikidata:".Length..]).ToHashSet();
        var knownNames = have.SelectMany(i => i.Object.Aliases.Append(i.Object.Name)).Select(TextNorm.Normalize).ToHashSet();
        var result = new List<CatalogItem>();
        foreach (var row in answer["results"]?["bindings"]?.AsArray() ?? [])
        {
            string Value(string name) => row?[name]?["value"]?.GetValue<string>() ?? "";
            var qid = Value("item").Split('/').Last();
            var name = Value("itemLabel");
            var point = Value("coord").Replace("Point(", "").TrimEnd(')').Split(' ');
            if (qid.Length == 0 || point.Length != 2 || knownIds.Contains(qid) || knownNames.Contains(TextNorm.Normalize(name))) continue;
            var at = new GeoPoint(double.Parse(point[1], CultureInfo.InvariantCulture), double.Parse(point[0], CultureInfo.InvariantCulture));
            if (have.Any(i => SamePlace(i.Object, name, at))) continue;
            var type = Value("class").Split('/').Last();
            int links = int.TryParse(Value("links"), out var n) ? n : MinSitelinks;
            result.Add(new CatalogItem(new ObjectRef
            {
                Id = "wd:" + qid, Name = name, Location = at, Sitelinks = links,
                Categories = [type is "Q16970" or "Q44613" ? ObjectCategory.Temple : type == "Q4989906" ? ObjectCategory.Monument : ObjectCategory.Architecture],
                KindHint = type == "Q44613" ? "monastery" : type == "Q12518" ? "building" : null,
                SourceRefs = [$"https://www.wikidata.org/wiki/{qid}", "wikidata:" + qid],
            }, Significance: 0.55));
        }
        return result.DistinctBy(i => i.Object.Id).ToList();
    }

    static bool SamePlace(ObjectRef known, string name, GeoPoint at)
    {
        if (known.Location is null || Geo.DistanceMeters(known.Location, at) > 100) return false;
        static IEnumerable<string> Words(string text) => TextNorm.Normalize(text).Split(' ')
            .Where(w => w.Length >= 5 && !w.StartsWith("церк") && !w.StartsWith("собор") && !w.StartsWith("монаст") && !w.StartsWith("новгород")).Select(w => w[..5]);
        var mine = Words(name).ToHashSet();
        return Words(known.Name).Any(mine.Contains);
    }
}
