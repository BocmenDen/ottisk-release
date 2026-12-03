using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;
using SkiaSharp;

namespace NovguGuide.Guide.Mock;

public sealed class MockCatalog(DemoData data) : IObjectCatalog
{
    public string Name => "mock-catalog";
    public bool HasPopularity => true;

    public Task<IReadOnlyList<CatalogItem>> SearchAsync(string query, GeoPoint? near, string? city, int limit, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var items = data.Objects
            .Select(o => (o, score: new[] { o.Name }.Concat(o.Aliases).Max(n => TextNorm.MatchScore(query, n))))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score)
            .ThenBy(x => near is null || x.o.Location is null ? 0 : Geo.DistanceMeters(near, x.o.Location))
            .Take(limit)
            .Select(x => new CatalogItem(x.o.ToRef(), x.o.Popularity, x.o.Popularity, x.o.Complex))
            .ToList();
        return Task.FromResult<IReadOnlyList<CatalogItem>>(items);
    }

    public Task<IReadOnlyList<CatalogItem>> NearbyAsync(GeoPoint center, int radiusMeters, int limit, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var items = data.Objects.Where(o => o.Location is not null)
            .Select(o => (o, d: Geo.DistanceMeters(center, o.Location!)))
            .Where(x => x.d <= radiusMeters)
            .OrderBy(x => x.d)
            .Take(limit)
            .Select(x => new CatalogItem(x.o.ToRef(), x.o.Popularity, x.o.Popularity, x.o.Complex))
            .ToList();
        return Task.FromResult<IReadOnlyList<CatalogItem>>(items);
    }

    public Task<CatalogItem?> FindAsync(string id, CancellationToken ct) =>
        Task.FromResult(data.Find(id) is { } o ? new CatalogItem(o.ToRef(), o.Popularity) : null);
}

public sealed class MockHistoricalImages(DemoData data) : IHistoricalImageProvider
{
    public string Name => "mock-archive";

    public Task<IReadOnlyList<ImageAsset>> FindAsync(ObjectRef obj, int? yearFrom, int? yearTo, int limit, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var o = data.Find(obj.Id);
        IReadOnlyList<ImageAsset> list = o is null ? [] : o.Images
            .Where(i => yearFrom is null || i.YearTo is null || i.YearTo >= yearFrom)
            .Where(i => yearTo is null || i.YearFrom is null || i.YearFrom <= yearTo)
            .Take(limit)
            .Select(i => new ImageAsset
            {
                Status = ImageStatus.Available, Kind = ImageKind.Mock, Url = i.Url, Caption = i.Caption,
                Attribution = i.Attribution, License = i.License, YearFrom = i.YearFrom, YearTo = i.YearTo,
                Warnings = ["DEMO: демонстрационное изображение mock-архива, не архивный снимок."],
            }).ToList();
        return Task.FromResult(list);
    }
}

public sealed class MockRouting(bool available = true) : IRoutingProvider
{
    public string Name => "mock-routing";

    public Task<WalkingRoute?> WalkAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct) => RouteAsync(points, Transport.Walk, ct);

    public Task<TravelMatrix?> TableAsync(IReadOnlyList<GeoPoint> points, Transport mode, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!available) return Task.FromResult<TravelMatrix?>(null);
        int n = points.Count;
        var sec = new double[n, n];
        var met = new double[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                met[i, j] = Math.Round(Geo.DistanceMeters(points[i], points[j]) * Geo.DetourFactor);
                sec[i, j] = Math.Round(met[i, j] / RoutePlanner.Speed(mode));
            }
        return Task.FromResult<TravelMatrix?>(new TravelMatrix(sec, met, FromRoutingService: true));
    }

    public Task<WalkingRoute?> RouteAsync(IReadOnlyList<GeoPoint> points, Transport mode, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!available || points.Count < 2) return Task.FromResult<WalkingRoute?>(null);
        var legs = points.Zip(points.Skip(1), (a, b) =>
        {
            var d = Math.Round(Geo.DistanceMeters(a, b) * Geo.DetourFactor);
            return new RouteLeg(d, Math.Round(d / RoutePlanner.Speed(mode)));
        }).ToList();
        var geometry = new GeoJsonLineString { Coordinates = points.Select(p => new[] { p.Longitude, p.Latitude }).ToList() };
        return Task.FromResult<WalkingRoute?>(new WalkingRoute(legs, geometry, IsDemo: true));
    }
}
