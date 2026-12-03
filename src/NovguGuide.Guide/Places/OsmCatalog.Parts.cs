namespace NovguGuide.Guide.Places;

public sealed partial class OsmCatalog
{

    const double SamePlaceMeters = 150;

    const double InsideMeters = 40;

    public sealed record Record(CatalogItem Item, string Type, Dictionary<string, string> Tags);

    public static List<CatalogItem> MergeParts(IReadOnlyList<Record> records)
    {
        var kept = new List<Record>();

        foreach (var r in records.OrderByDescending(r => HasIdentity(r.Tags)).ThenByDescending(r => r.Type != "node").ThenByDescending(r => r.Tags.Count))
            if (!kept.Any(k => SamePlace(k, r))) kept.Add(r);
        return records.Where(kept.Contains).Select(r => r.Item).ToList();
    }

    static string? HeritageNumber(Dictionary<string, string> t) =>
        t.FirstOrDefault(kv => kv.Key.StartsWith("ref:okn", StringComparison.OrdinalIgnoreCase) || kv.Key.StartsWith("ref:egrokn", StringComparison.OrdinalIgnoreCase)
            || kv.Key.StartsWith("ref:ЕГРОКН", StringComparison.OrdinalIgnoreCase) || kv.Key == "heritage:ref").Value;

    static bool HasIdentity(Dictionary<string, string> t) => Tag(t, "building") is not null || Tag(t, "wikidata") is not null || HeritageNumber(t) is not null;

    static bool SamePlace(Record a, Record b)
    {
        if (TextNorm.Normalize(a.Item.Object.Name) != TextNorm.Normalize(b.Item.Object.Name)) return false;
        var (from, to) = (a.Item.Object.Location, b.Item.Object.Location);
        var meters = from is null || to is null ? 0 : Geo.DistanceMeters(from, to);
        if (meters > SamePlaceMeters) return false;
        string? wa = Tag(a.Tags, "wikidata"), wb = Tag(b.Tags, "wikidata");
        if (wa is not null && wb is not null) return wa == wb;
        string? ha = HeritageNumber(a.Tags), hb = HeritageNumber(b.Tags);
        if (ha is not null && hb is not null) return ha == hb;
        if (!HasIdentity(a.Tags) || !HasIdentity(b.Tags)) return true;
        return a.Type == "node" != (b.Type == "node") && meters <= InsideMeters;
    }

    public static bool IsTransport(Dictionary<string, string> t) =>
        Tag(t, "heritage") is null && Tag(t, "tourism") is not "museum"
        && (Tag(t, "public_transport") is not null || Tag(t, "station") is "subway" or "light_rail"
            || Tag(t, "railway") is "station" or "halt" or "stop" or "tram_stop" or "subway_entrance" or "platform"
            || Tag(t, "highway") is "bus_stop" or "platform" || Tag(t, "amenity") == "bus_station" || Tag(t, "building") == "train_station");
}
