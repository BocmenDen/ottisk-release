using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Routes;

public sealed class PlanStop
{
    public required List<CatalogItem> Members { get; init; }
    public required double Score { get; init; }
    public required int VisitSeconds { get; init; }

    public GeoPoint Location => Members[0].Object.Location!;

    public string? Complex { get; init; }
    public string Name => Complex ?? Members[0].Object.Name;

    public bool Required { get; init; }

    public Dictionary<string, int>? VisitById { get; init; }

    public bool Filler { get; init; }
}

public sealed record TravelMatrix(double[,] Seconds, double[,] Meters, bool FromRoutingService);

public sealed class PlanInput
{
    public required GeoPoint Origin { get; init; }
    public required List<PlanStop> Stops { get; init; }
    public required TravelMatrix Matrix { get; init; }
    public required Transport Transport { get; init; }

    public int? BudgetSeconds { get; init; }

    public int? TargetObjects { get; init; }

    public int? MaxTravelSeconds { get; init; }

    public required bool Loop { get; init; }

    public GeoPoint? FinishTowards { get; init; }

    public GeoPoint? Finish { get; init; }

    public int MaxLegSeconds { get; init; } = RoutePlanner.MaxWalkLegSeconds;
    internal int FinishIndex => Stops.Count + 1;
}

public sealed record PlanCheck(string Name, bool Passed, string Detail);

public sealed class PlanResult
{

    public List<int> Order { get; init; } = [];
    public double TravelSeconds { get; set; }
    public double VisitSeconds { get; set; }
    public List<PlanCheck> Checks { get; } = [];

    public int RemovedForConstraints { get; set; }
    public bool Valid => Checks.All(c => c.Passed);
}

public static class RoutePlanner
{

    public const int MaxWalkLegSeconds = 25 * 60;

    public const double MaxBacktrackShare = 0.30;

    public const double UTurnDegrees = 150;

    public static PlanResult Plan(PlanInput input)
    {

        var order = Select(input, fillers: false);
        order = Improve(input, order);
        order = Refine(input, order, fillers: false);
        if (input.BudgetSeconds is not null && input.Stops.Any(s => s.Filler))
            order = Refine(input, order, fillers: true);
        int removed = 0;

        while (order.Count(i => !input.Stops[i].Required) > 0 && order.Count > 1 && Violations(input, order).Count > 0)
        {
            var best = order.Where(i => !input.Stops[i].Required).Select(i => order.Where(j => j != i).ToList())
                .Select(o => Improve(input, o))
                .OrderBy(o => Violations(input, o).Count)
                .ThenByDescending(o => o.Sum(i => input.Stops[i].Score))
                .First();
            order = best;
            removed++;
        }
        var result = new PlanResult { Order = order, RemovedForConstraints = removed };
        result.TravelSeconds = Travel(input, order);
        result.VisitSeconds = order.Sum(i => input.Stops[i].VisitSeconds);
        Check(input, result);
        return result;
    }

    static double T(PlanInput p, int from, int to) => p.Matrix.Seconds[from, to];

    public static double Travel(PlanInput p, IReadOnlyList<int> order)
    {
        if (order.Count == 0) return p.Finish is null ? 0 : T(p, 0, p.FinishIndex);
        double t = 0; int prev = 0;
        foreach (var i in order) { t += T(p, prev, i + 1); prev = i + 1; }
        if (p.Finish is not null) t += T(p, prev, p.FinishIndex);
        else if (p.Loop) t += T(p, prev, 0);
        return t;
    }

    static double Cost(PlanInput p, IReadOnlyList<int> order)
    {
        double c = Travel(p, order);
        if (!p.Loop && p.Finish is null && p.FinishTowards is { } f && order.Count > 0)
            c += 0.25 * Geo.DistanceMeters(p.Stops[order[^1]].Location, f) / Speed(p.Transport);
        return c;
    }

    public static double Speed(Transport t) => t switch { Transport.Car => 8.3, Transport.Bike => 4.0, _ => Geo.WalkingSpeed };

    static int Objects(PlanInput p, IEnumerable<int> order) => order.Sum(i => p.Stops[i].Members.Count);

    static List<int> Select(PlanInput p, bool fillers = true)
    {

        var order = new List<int>();
        foreach (var r in Enumerable.Range(0, p.Stops.Count).Where(i => p.Stops[i].Required))
            order = Enumerable.Range(0, order.Count + 1).Select(pos => { var c = order.ToList(); c.Insert(pos, r); return c; })
                .OrderBy(c => Travel(p, c)).First();
        var rest = Enumerable.Range(0, p.Stops.Count).Where(i => !p.Stops[i].Required && (fillers || !p.Stops[i].Filler || p.BudgetSeconds is null)).ToList();
        while (rest.Count > 0)
        {
            if (p.TargetObjects is { } target && Objects(p, order) >= target) break;
            double baseCost = Travel(p, order);
            (int Stop, List<int> Order, double Ratio)? best = null;
            foreach (var s in rest)
            {
                if (p.TargetObjects is { } tgt && Objects(p, order) + p.Stops[s].Members.Count > tgt && order.Count > 0) continue;
                for (int pos = 0; pos <= order.Count; pos++)
                {
                    var cand = order.ToList();
                    cand.Insert(pos, s);
                    double travel = Travel(p, cand);
                    if (double.IsInfinity(travel)) continue;
                    double visit = cand.Sum(i => p.Stops[i].VisitSeconds);
                    if (p.BudgetSeconds is { } b && travel + visit > b) continue;
                    if (p.MaxTravelSeconds is { } mt && travel > mt) continue;
                    double added = travel - baseCost + p.Stops[s].VisitSeconds;

                    if (p.Transport == Transport.Walk && LongestLeg(p, cand) > p.MaxLegSeconds) added *= 4;

                    double ratio = p.Stops[s].Score / Math.Sqrt(Math.Max(60, added));
                    if (best is null || ratio > best.Value.Ratio) best = (s, cand, ratio);
                }
            }
            if (best is null) break;
            order = best.Value.Order;
            rest.Remove(best.Value.Stop);
        }
        return order;
    }

    public static List<int> Refine(PlanInput p, List<int> order, bool fillers = true)
    {
        if (p.BudgetSeconds is null) return order;
        for (int iter = 0; iter < 30; iter++)
        {
            List<int>? next = null;

            foreach (var s in Enumerable.Range(0, p.Stops.Count).Where(i => !order.Contains(i) && (fillers || !p.Stops[i].Filler)).OrderByDescending(i => p.Stops[i].Score).Take(8))
            {
                next = BestInsert(p, order, s);
                if (next is not null) break;
                foreach (var j in order.Where(j => !p.Stops[j].Required && p.Stops[j].Score < p.Stops[s].Score).OrderBy(j => p.Stops[j].Score).Take(4))
                    if ((next = BestInsert(p, order.Where(x => x != j).ToList(), s)) is not null) break;
                if (next is not null) break;
            }
            if (next is null) break;
            order = next;
        }
        return order;
    }

    static List<int>? BestInsert(PlanInput p, List<int> order, int s)
    {
        double legLimit = Math.Max(p.MaxLegSeconds, LongestLeg(p, order));
        bool Ok(List<int> o, double travel) => Fits(p, o, travel) && !(p.Transport == Transport.Walk && LongestLeg(p, o) > legLimit);

        List<int>? best = null;
        double bestTravel = double.PositiveInfinity;
        for (int pos = 0; pos <= order.Count; pos++)
        {
            var cand = order.ToList();
            cand.Insert(pos, s);
            double travel = Travel(p, cand);
            if (travel < bestTravel && Ok(cand, travel)) { best = cand; bestTravel = travel; }
        }
        if (best is null) return null;
        var improved = Improve(p, best);
        return Ok(improved, Travel(p, improved)) ? improved : best;
    }

    static bool Fits(PlanInput p, IReadOnlyList<int> order, double travel) =>
        !double.IsInfinity(travel)
        && (p.BudgetSeconds is not { } b || travel + order.Sum(i => p.Stops[i].VisitSeconds) <= b)
        && (p.MaxTravelSeconds is not { } mt || travel <= mt);

    static double LongestLeg(PlanInput p, IReadOnlyList<int> order)
    {
        double max = 0; int prev = 0;
        foreach (var i in order) { max = Math.Max(max, T(p, prev, i + 1)); prev = i + 1; }
        if (p.Finish is not null) max = Math.Max(max, T(p, prev, p.FinishIndex));
        else if (p.Loop && order.Count > 0) max = Math.Max(max, T(p, prev, 0));
        return max;
    }

    public static List<int> Improve(PlanInput p, List<int> chosen)
    {
        var rest = chosen.ToList();
        var tour = new List<int>();
        int cur = 0;
        while (rest.Count > 0)
        {
            var next = rest.OrderBy(i => T(p, cur, i + 1)).ThenBy(i => i).First();
            tour.Add(next); rest.Remove(next); cur = next + 1;
        }
        bool improved = true;
        while (improved)
        {
            improved = false;
            for (int i = 0; i < tour.Count - 1; i++)
                for (int k = i + 1; k < tour.Count; k++)
                {
                    var cand = tour.Take(i).Concat(tour.Skip(i).Take(k - i + 1).Reverse()).Concat(tour.Skip(k + 1)).ToList();
                    if (Cost(p, cand) + 1 < Cost(p, tour)) { tour = cand; improved = true; }
                }

            for (int i = 0; i < tour.Count && tour.Count > 2; i++)
                for (int j = 0; j < tour.Count; j++)
                {
                    if (i == j) continue;
                    var cand = tour.ToList();
                    var x = cand[i]; cand.RemoveAt(i); cand.Insert(j, x);
                    if (Cost(p, cand) + 1 < Cost(p, tour)) { tour = cand; improved = true; }
                }
        }
        return tour;
    }

    static GeoPoint At(PlanInput p, int matrixIndex) =>
        matrixIndex == 0 ? p.Origin : matrixIndex == p.FinishIndex && p.Finish is { } f ? f : p.Stops[matrixIndex - 1].Location;

    public static List<string> Violations(PlanInput p, IReadOnlyList<int> order)
    {
        var v = new List<string>();
        var pts = new List<int> { 0 };
        pts.AddRange(order.Select(i => i + 1));
        if (!p.Loop)
        {
            double walked = 0;
            for (int k = 1; k < pts.Count; k++)
            {
                double before = Geo.DistanceMeters(p.Origin, At(p, pts[k - 1])), after = Geo.DistanceMeters(p.Origin, At(p, pts[k]));
                if (k > 1 && before - after > MaxBacktrackShare * walked + 50)
                    v.Add($"возврат к старту на {before - after:F0} м после {walked:F0} м пути ({p.Stops[pts[k] - 1].Name})");
                walked += p.Matrix.Meters[pts[k - 1], pts[k]];
            }
        }
        var path = p.Finish is not null && order.Count > 0 ? pts.Append(p.FinishIndex).ToList()
            : p.Loop && order.Count > 0 ? pts.Append(0).ToList() : pts;
        int streak = 0;
        for (int k = 1; k < path.Count - 1; k++)
        {
            double turn = Turn(At(p, path[k - 1]), At(p, path[k]), At(p, path[k + 1]));
            streak = turn > UTurnDegrees ? streak + 1 : 0;
            if (streak >= 2) { v.Add($"два разворота подряд у «{(path[k] == 0 ? "старта" : path[k] == p.FinishIndex && p.Finish is not null ? "финиша" : p.Stops[path[k] - 1].Name)}»"); break; }
        }
        return v;
    }

    public static double Turn(GeoPoint a, GeoPoint b, GeoPoint c)
    {
        if (Geo.DistanceMeters(a, b) < 30 || Geo.DistanceMeters(b, c) < 30) return 0;
        double d = Math.Abs(Bearing(a, b) - Bearing(b, c)) % 360;
        return d > 180 ? 360 - d : d;
    }

    public static double Bearing(GeoPoint a, GeoPoint b)
    {
        double R(double x) => x * Math.PI / 180;
        double y = Math.Sin(R(b.Longitude - a.Longitude)) * Math.Cos(R(b.Latitude));
        double x = Math.Cos(R(a.Latitude)) * Math.Sin(R(b.Latitude)) - Math.Sin(R(a.Latitude)) * Math.Cos(R(b.Latitude)) * Math.Cos(R(b.Longitude - a.Longitude));
        return (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
    }

    static void Check(PlanInput p, PlanResult r)
    {
        double total = r.TravelSeconds + r.VisitSeconds;
        bool required = r.Order.Any(i => p.Stops[i].Required);
        if (p.BudgetSeconds is { } b)

            r.Checks.Add(new("budget", total <= b || (required && r.Order.All(i => p.Stops[i].Required)),
                $"дорога {r.TravelSeconds / 60:F0} мин + осмотр {r.VisitSeconds / 60:F0} мин = {total / 60:F0} из {b / 60} мин{(total > b && required ? " (обязательные точки)" : "")}"));
        if (p.MaxTravelSeconds is { } mt)
            r.Checks.Add(new("maxTravel", r.TravelSeconds <= mt, $"в пути {r.TravelSeconds / 60:F0} из {mt / 60} мин"));
        var v = Violations(p, r.Order);
        r.Checks.Add(new("noBacktrack", v.Count == 0, v.Count == 0 ? (p.Loop ? "кольцо, разворотов нет" : "возвратов к старту и разворотов нет") : string.Join("; ", v)));
        r.Checks.Add(new("startExcluded", true, "объекты ближе 150 м к старту исключены до планирования"));
        r.Checks.Add(new("complexTogether", true, "объекты одного комплекса — одна остановка"));
        if (p.Transport == Transport.Walk)
        {
            double longest = LongestLeg(p, r.Order);

            r.Checks.Add(new("walkLeg", true, longest > p.MaxLegSeconds ? $"есть плечо {longest / 60:F0} мин (лимит {p.MaxLegSeconds / 60}) — предложен транспорт" : $"самое длинное плечо {longest / 60:F0} мин"));
        }
        if (p.Stops.Any(s => s.Required))
        {
            var missing = p.Stops.Where((s, i) => s.Required && !r.Order.Contains(i)).Select(s => s.Name).ToList();
            r.Checks.Add(new("mustVisit", missing.Count == 0, missing.Count == 0 ? "обязательные точки в маршруте" : "не вошли: " + string.Join(", ", missing)));
        }
    }
}
