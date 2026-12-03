using System.Text.Json.Nodes;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Providers;

public sealed record CatalogItem(ObjectRef Object, double? Popularity = null, double? Significance = null, string? Complex = null, bool? StepFree = null);

public interface IObjectCatalog
{
    string Name { get; }

    bool HasPopularity { get; }
    Task<IReadOnlyList<CatalogItem>> SearchAsync(string query, GeoPoint? near, string? city, int limit, CancellationToken ct);
    Task<IReadOnlyList<CatalogItem>> NearbyAsync(GeoPoint center, int radiusMeters, int limit, CancellationToken ct);

    async Task<(IReadOnlyList<CatalogItem> Items, bool Pending)> BoxAsync(GeoPoint center, int radiusMeters, int limit, TimeSpan wait, CancellationToken ct) =>
        (await NearbyAsync(center, radiusMeters, limit, ct), false);

    Task<CatalogItem?> FindAsync(string id, CancellationToken ct);

    Task<IReadOnlySet<string>> ContainingAsync(GeoPoint point, CancellationToken ct) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
}

public interface IHistoricalImageProvider
{
    string Name { get; }

    Task<IReadOnlyList<ImageAsset>> FindAsync(ObjectRef obj, int? yearFrom, int? yearTo, int limit, CancellationToken ct);
}

public sealed record RouteLeg(double DistanceMeters, double DurationSeconds);

public sealed record WalkingRoute(IReadOnlyList<RouteLeg> Legs, GeoJsonLineString Geometry, bool IsDemo = false);

public interface IRoutingProvider
{
    string Name { get; }

    Task<WalkingRoute?> WalkAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct);

    Task<WalkingRoute?> RouteAsync(IReadOnlyList<GeoPoint> points, Transport mode, CancellationToken ct) =>
        mode == Transport.Walk ? WalkAsync(points, ct) : Task.FromResult<WalkingRoute?>(null);

    Task<TravelMatrix?> TableAsync(IReadOnlyList<GeoPoint> points, Transport mode, CancellationToken ct) =>
        Task.FromResult<TravelMatrix?>(null);
}
