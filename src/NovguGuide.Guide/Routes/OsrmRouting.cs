using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Routes;

public sealed class OsrmRouting(HttpClient http, GuideOptions options) : IRoutingProvider
{
    public string Name => "osrm";

    public Task<WalkingRoute?> WalkAsync(IReadOnlyList<GeoPoint> points, CancellationToken ct) => RouteAsync(points, Transport.Walk, ct);

    (string Base, string Profile) Server(Transport mode) => mode switch
    {
        Transport.Bike => (options.Routing.OsrmBikeUrl, "bike"),
        Transport.Car => (options.Routing.OsrmCarUrl, "driving"),
        _ => (options.Routing.OsrmBaseUrl, "foot"),
    };

    static string Coords(IEnumerable<GeoPoint> points) => string.Join(";", points.Select(p => $"{HttpJson.Num(Math.Round(p.Longitude, 6))},{HttpJson.Num(Math.Round(p.Latitude, 6))}"));

    public async Task<TravelMatrix?> TableAsync(IReadOnlyList<GeoPoint> points, Transport mode, CancellationToken ct)
    {
        if (points.Count < 2 || points.Count > 60) return null;
        var (baseUrl, profile) = Server(mode);
        var url = $"{baseUrl.TrimEnd('/')}/table/v1/{profile}/{Coords(points)}?annotations=duration,distance";
        var root = await HttpJson.GetAsync(http, Name, url, options.Routing.TimeoutSeconds, ct);
        if (root["code"]?.GetValue<string>() != "Ok") throw ProviderException.BadResponse(Name, $"OSRM table вернул код {root["code"]?.GetValue<string>() ?? "?"}.");
        int n = points.Count;
        var sec = new double[n, n];
        var met = new double[n, n];
        var durations = root["durations"]?.AsArray();
        var distances = root["distances"]?.AsArray();
        if (durations is null || durations.Count != n) throw ProviderException.BadResponse(Name, "OSRM table: неполный ответ.");
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                sec[i, j] = durations[i]?[j]?.GetValue<double>() ?? double.PositiveInfinity;
                met[i, j] = distances?[i]?[j]?.GetValue<double>() ?? Geo.DistanceMeters(points[i], points[j]) * Geo.DetourFactor;
            }
        return new TravelMatrix(sec, met, FromRoutingService: true);
    }

    public async Task<WalkingRoute?> RouteAsync(IReadOnlyList<GeoPoint> points, Transport mode, CancellationToken ct)
    {
        if (points.Count < 2 || points.Count > 25) return null;
        var (baseUrl, profile) = Server(mode);
        var url = $"{baseUrl.TrimEnd('/')}/route/v1/{profile}/{Coords(points)}?overview=full&geometries=geojson&steps=false";
        var root = await HttpJson.GetAsync(http, Name, url, options.Routing.TimeoutSeconds, ct);
        var code = root["code"]?.GetValue<string>();
        if (code is "NoRoute" or "NoSegment") return null;
        if (code != "Ok") throw ProviderException.BadResponse(Name, $"OSRM вернул код {code ?? "?"}.");
        var route = root["routes"]?[0];
        var legs = route?["legs"]?.AsArray().Select(l => new RouteLeg(l!["distance"]!.GetValue<double>(), l["duration"]!.GetValue<double>())).ToList();
        var line = route?["geometry"]?["coordinates"]?.AsArray().Select(c => new[] { c![0]!.GetValue<double>(), c[1]!.GetValue<double>() }).ToList();
        if (legs is null || line is null || legs.Count != points.Count - 1) throw ProviderException.BadResponse(Name, "OSRM: неполный ответ.");
        return new WalkingRoute(legs, new GeoJsonLineString { Coordinates = line });
    }
}
