using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Routes;

public sealed record StartArea(GeoPoint Center, string Title, CatalogItem Main, int Count, IReadOnlyList<CatalogItem> Examples, int WalkMinutes, int CarMinutes);

public static class RouteStarts
{
    public const int ClusterMeters = 800, SeparationMeters = 1200;

    public const double MinValue = 0.25;

    public static List<StartArea> Find(IEnumerable<CatalogItem> items, IReadOnlyList<Interest> interests, GeoPoint origin, int max = 3, int excludeNearMeters = 0)
    {
        var left = items.Where(c => c.Object.Location is not null && !PlaceValue.IsTrifle(c) && !PlaceValue.MinorView(c))
            .Select(c => (C: c, W: PlaceValue.Value(c, interests)))
            .Where(x => x.W >= MinValue)
            .DistinctBy(x => x.C.Object.Id)
            .ToList();
        var result = new List<StartArea>();
        var centers = new List<GeoPoint>();
        while (result.Count < max && left.Count > 0)
        {

            (CatalogItem C, double W)? best = null;
            double bestDensity = 0;
            foreach (var a in left)
            {
                var at = a.C.Object.Location!;
                if (centers.Any(c => Geo.DistanceMeters(c, at) < SeparationMeters)) continue;
                if (excludeNearMeters > 0 && Geo.DistanceMeters(origin, at) < excludeNearMeters) continue;
                double density = left.Where(x => Geo.DistanceMeters(at, x.C.Object.Location!) <= ClusterMeters).Sum(x => x.W);
                if (density > bestDensity + 1e-9 || (Math.Abs(density - bestDensity) <= 1e-9 && best is { } b && string.CompareOrdinal(a.C.Object.Id, b.C.Object.Id) < 0))
                    (best, bestDensity) = (a, density);
            }
            if (best is not { } pick) break;
            var anchor = pick.C.Object.Location!;
            var members = left.Where(x => Geo.DistanceMeters(anchor, x.C.Object.Location!) <= ClusterMeters).ToList();
            if (result.Count > 0 && members.Count < 2) break;
            double total = members.Sum(x => x.W);
            var center = new GeoPoint(members.Sum(x => x.C.Object.Location!.Latitude * x.W) / total, members.Sum(x => x.C.Object.Location!.Longitude * x.W) / total);
            var ranked = members.OrderByDescending(x => x.W).ThenBy(x => x.C.Object.Id, StringComparer.Ordinal).ToList();
            double meters = Geo.DistanceMeters(origin, center) * Geo.DetourFactor;

            result.Add(new StartArea(center, ranked[0].C.Complex ?? ranked[0].C.Object.Name, ranked[0].C, members.Count, ranked.Take(3).Select(x => x.C).ToList(),
                Math.Max(1, (int)Math.Round(meters / Geo.WalkingSpeed / 60)), Math.Max(1, (int)Math.Round(meters / RoutePlanner.Speed(Transport.Car) / 60))));
            centers.Add(anchor);
            left.RemoveAll(x => members.Contains(x));
        }
        return result;
    }
}
