using Microsoft.Extensions.Caching.Memory;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Places;

public sealed partial class OsmCatalog
{

    public const double CellLatitude = 0.02, CellLongitude = 0.04;

    public const int MaxCellRadiusMeters = 6100;
    static readonly TimeSpan CellLifetime = TimeSpan.FromDays(3);
    static readonly SemaphoreSlim CellGate = new(1, 1);

    public static List<(int Row, int Column)> Cells(GeoPoint center, int radiusMeters)
    {
        double latitude = radiusMeters / 111_320.0, longitude = latitude / Math.Max(0.2, Math.Cos(center.Latitude * Math.PI / 180));
        int Row(double v) => (int)Math.Floor(v / CellLatitude);
        int Column(double v) => (int)Math.Floor(v / CellLongitude);
        var cells = new List<(int, int)>();
        for (int row = Row(center.Latitude - latitude); row <= Row(center.Latitude + latitude); row++)
            for (int column = Column(center.Longitude - longitude); column <= Column(center.Longitude + longitude); column++)
                cells.Add((row, column));
        return cells;
    }

    async Task<List<CatalogItem>> AreaAsync(GeoPoint center, int radiusMeters, CancellationToken ct)
    {
        var cells = Cells(center, radiusMeters);
        var missing = cells.Where(c => !cache.TryGetValue(CellKey(c.Row, c.Column), out _)).ToList();
        if (missing.Count > 0) await Shared("area:" + string.Join(';', missing), () => LoadCellsAsync(missing)).WaitAsync(ct);
        return Loaded(cells);
    }

    List<CatalogItem> Loaded(IEnumerable<(int Row, int Column)> cells) => cells
        .SelectMany(c => cache.TryGetValue(CellKey(c.Row, c.Column), out List<CatalogItem>? hit) && hit is not null ? hit : [])
        .DistinctBy(i => i.Object.Id).ToList();

    readonly Dictionary<string, Task<List<CatalogItem>>> loading = [];

    Task<List<CatalogItem>> Shared(string key, Func<Task<List<CatalogItem>>> load)
    {
        lock (loading)
        {
            if (loading.TryGetValue(key, out var running)) return running;
            return loading[key] = Task.Run(async () =>
            {
                try { return await load(); }
                finally { lock (loading) loading.Remove(key); }
            });
        }
    }

    public async Task<(IReadOnlyList<CatalogItem> Items, bool Pending)> BoxAsync(GeoPoint center, int radiusMeters, int limit, TimeSpan wait, CancellationToken ct)
    {
        var key = FormattableString.Invariant($"box:{center.Latitude:F4}:{center.Longitude:F4}:{radiusMeters}");
        var load = Shared(key, async () => (await NearbyAsync(center, radiusMeters, limit, CancellationToken.None)).ToList());
        try { return (await load.WaitAsync(wait, ct), false); }
        catch (TimeoutException)
        {

            return (Filter(OpenAirFallback(Loaded(Cells(center, radiusMeters))), center, radiusMeters, limit), true);
        }
    }

    static string CellKey(int row, int column) => $"osm-cell:{row}:{column}";

    async Task<List<CatalogItem>> LoadCellsAsync(List<(int Row, int Column)> wanted)
    {
        await CellGate.WaitAsync();
        try
        {
            var missing = wanted.Where(c => !cache.TryGetValue(CellKey(c.Row, c.Column), out _)).ToList();
            if (missing.Count == 0) return [];
            int south = missing.Min(c => c.Row), north = missing.Max(c => c.Row), west = missing.Min(c => c.Column), east = missing.Max(c => c.Column);
            string box = string.Join(",", new[] { south * CellLatitude, west * CellLongitude, (north + 1) * CellLatitude, (east + 1) * CellLongitude }.Select(HttpJson.Num));
            var query = $$"""
                [out:json][timeout:{{options.Catalog.TimeoutSeconds}}];
                (
                  nwr({{box}})["name"]["historic"]["memorial"!="plaque"];
                  nwr({{box}})["name"]["tourism"~"^(attraction|museum|artwork|viewpoint|gallery)$"];
                  nwr({{box}})["name"]["place"="square"];
                  nwr({{box}})["name"]["wikidata"]["leisure"="park"];
                  nwr({{box}})["name"]["wikidata"]["amenity"="theatre"];
                  way({{box}})["name"]["man_made"="bridge"];
                  nwr({{box}})["name"]["amenity"="place_of_worship"];
                  nwr({{box}})["name"]["heritage"];
                );
                out center tags 6000;
                """;
            var items = await OverpassAsync(query, CancellationToken.None, maxAge: CellLifetime);
            var byCell = items.Where(i => i.Object.Location is not null)
                .ToLookup(i => ((int)Math.Floor(i.Object.Location!.Latitude / CellLatitude), (int)Math.Floor(i.Object.Location!.Longitude / CellLongitude)));
            for (var row = south; row <= north; row++)
                for (var column = west; column <= east; column++)
                    cache.Set(CellKey(row, column), byCell[(row, column)].ToList(), CellLifetime);
            return items;
        }
        finally { CellGate.Release(); }
    }
}
