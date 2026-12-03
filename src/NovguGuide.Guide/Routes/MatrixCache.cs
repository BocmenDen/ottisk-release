using System.Collections.Concurrent;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Routes;

public static class MatrixCache
{
    const int MaxPairs = 200_000;
    static readonly ConcurrentDictionary<(byte, int, int, int, int), (double Seconds, double Meters)> Pairs = new();

    static (int, int) Cell(GeoPoint p) => ((int)Math.Round(p.Latitude * 1e4), (int)Math.Round(p.Longitude * 1e4));
    static (byte, int, int, int, int) Key(Transport t, GeoPoint a, GeoPoint b)
    {
        var ((la, lo), (lb, lq)) = (Cell(a), Cell(b));
        return ((byte)t, la, lo, lb, lq);
    }

    public static int Count => Pairs.Count;
    public static void Clear() => Pairs.Clear();

    public static TravelMatrix? TryBuild(IReadOnlyList<GeoPoint> points, Transport transport)
    {
        int n = points.Count;
        var sec = new double[n, n];
        var met = new double[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                if (i == j) continue;
                if (Cell(points[i]) == Cell(points[j])) continue;
                if (!Pairs.TryGetValue(Key(transport, points[i], points[j]), out var v)) return null;
                (sec[i, j], met[i, j]) = v;
            }
        return new TravelMatrix(sec, met, FromRoutingService: true);
    }

    public static void Store(IReadOnlyList<GeoPoint> points, Transport transport, TravelMatrix m)
    {
        if (!m.FromRoutingService) return;
        if (Pairs.Count > MaxPairs) Pairs.Clear();
        for (int i = 0; i < points.Count; i++)
            for (int j = 0; j < points.Count; j++)
                if (i != j && Cell(points[i]) != Cell(points[j])) Pairs[Key(transport, points[i], points[j])] = (m.Seconds[i, j], m.Meters[i, j]);
    }
}
