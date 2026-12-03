using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Places;

public sealed class PlaceHints(GuideOptions options, IObjectCatalog catalog, IMemoryCache cache)
{

    const double InsideMeters = 600;
    const double NearbyMeters = 1000;

    public async Task FillAsync(IEnumerable<PlaceV1> places, CancellationToken ct)
    {
        var list = places.ToList();
        if (list.Count == 0) return;
        var city = await CityAsync(ct);
        var names = city.GroupBy(i => TextNorm.Normalize(i.Object.Name)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        foreach (var repeated in list.GroupBy(p => TextNorm.Normalize(p.Name)))
            if (repeated.Select(p => p.Id).Distinct().Count() > 1) names.Add(repeated.Key);
        foreach (var place in list.Where(p => names.Contains(TextNorm.Normalize(p.Name))))
            place.Hint = Hint(place, city, ExtraAliases());
    }

    public static string? Hint(PlaceV1 place, IReadOnlyList<CatalogItem> city, IReadOnlyDictionary<string, string[]> aliases)
    {
        if (aliases.TryGetValue(place.Id, out var other) && other.FirstOrDefault(a => a.StartsWith("из ", StringComparison.OrdinalIgnoreCase)) is { } origin) return origin;
        var self = city.FirstOrDefault(i => i.Object.Id == place.Id);
        if (self?.Complex is { } complex) return complex;
        var at = place.Lat is { } la && place.Lon is { } lo ? new GeoPoint(la, lo) : null;
        var near = at is null ? [] : city.Where(i => i.Object.Id != place.Id && i.Object.Location is not null && TextNorm.Normalize(i.Object.Name) != TextNorm.Normalize(place.Name))
            .Select(i => (Item: i, Meters: Geo.DistanceMeters(at, i.Object.Location!))).OrderBy(x => x.Meters).ToList();
        var host = near.FirstOrDefault(x => x.Meters <= InsideMeters && x.Item.Object.KindHint is "monastery" or "fortress" || x.Meters <= InsideMeters && x.Item.Object.Categories.Contains(ObjectCategory.Museum)
            && x.Item.Object.Name.Contains("музей", StringComparison.OrdinalIgnoreCase));
        if (host.Item is not null) return host.Item.Object.Name;
        if (!string.IsNullOrWhiteSpace(place.Address)) return place.Address;
        if (!string.IsNullOrWhiteSpace(place.Area)) return place.Area;

        return near.Count > 0 && near[0].Meters <= NearbyMeters ? $"рядом: {near[0].Item.Object.Name}, {Math.Round(near[0].Meters / 10) * 10:F0} м" : null;
    }

    async Task<IReadOnlyList<CatalogItem>> CityAsync(CancellationToken ct)
    {
        if (cache.TryGetValue("hints-city", out IReadOnlyList<CatalogItem>? hit) && hit is not null) return hit;
        try
        {
            var center = new GeoPoint(options.Routing.CenterLatitude, options.Routing.CenterLongitude);
            var items = await catalog.NearbyAsync(center, 12000, 2000, ct);
            cache.Set("hints-city", items, TimeSpan.FromMinutes(10));
            return items;
        }
        catch (ProviderException) { return []; }
    }

    IReadOnlyDictionary<string, string[]>? extra;

    IReadOnlyDictionary<string, string[]> ExtraAliases()
    {
        if (extra is not null) return extra;
        var path = Path.Combine(AppContext.BaseDirectory, options.PhotoSearch.AliasesPath);
        try { if (File.Exists(path)) return extra = JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(path)) ?? []; }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return extra = new Dictionary<string, string[]>();
    }
}
