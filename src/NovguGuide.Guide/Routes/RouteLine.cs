using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Routes;

public static class RouteLine
{
    public const int PointsPerRequest = 25, Attempts = 3;

    public static async Task<WalkingRoute?> BuildAsync(IRoutingProvider routing, IReadOnlyList<GeoPoint> points, Transport transport, CancellationToken ct,
        double retryDelaySeconds = 0.7)
    {
        var legs = new List<RouteLeg>();
        var line = new List<double[]>();
        bool demo = false;

        for (int from = 0; from < points.Count - 1; from += PointsPerRequest - 1)
        {
            var part = points.Skip(from).Take(PointsPerRequest).ToList();
            var built = await PartAsync(routing, part, transport, retryDelaySeconds, ct);
            if (built?.Geometry is null || built.Legs.Count != part.Count - 1) return null;
            legs.AddRange(built.Legs);
            line.AddRange(built.Geometry.Coordinates.Skip(line.Count > 0 ? 1 : 0));
            demo |= built.IsDemo;
        }
        return legs.Count == 0 ? null : new WalkingRoute(legs, new GeoJsonLineString { Coordinates = line }, demo);
    }

    static async Task<WalkingRoute?> PartAsync(IRoutingProvider routing, IReadOnlyList<GeoPoint> points, Transport transport, double delaySeconds, CancellationToken ct)
    {
        for (int attempt = 1; attempt <= Attempts; attempt++)
        {
            try { return await routing.RouteAsync(points, transport, ct); }
            catch (ProviderException ex)
            {
                RequestDiagnostics.Note($"Геосервис маршрутов недоступен (попытка {attempt}): {ex.Message}");
                if (attempt < Attempts) await Task.Delay(TimeSpan.FromSeconds(delaySeconds * attempt), ct);
            }
        }
        return null;
    }
}
