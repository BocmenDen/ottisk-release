using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Story;

public sealed class StoryRoute
{
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public string Blurb { get; set; } = "";

    public string Why { get; set; } = "";
    public int WalkMinutes { get; set; }
    public int TotalMinutes { get; set; }
    public int Meters { get; set; }

    public List<double[]> Line { get; set; } = [];
    public List<StoryRoutePoint> Points { get; set; } = [];
}

public sealed class StoryRoutePoint
{
    public string Name { get; set; } = "";
    public double Lat { get; set; }
    public double Lon { get; set; }
    public string Kind { get; set; } = "";

    public string See { get; set; } = "";

    public string Extract { get; set; } = "";
    public string? SourceUrl { get; set; }
    public string? Photo { get; set; }
    public int WalkFromPrevMinutes { get; set; }

    public int Interest { get; set; } = 1;

    public string Reason { get; set; } = "";

    public bool OnRoute { get; set; }

    public int Order { get; set; }

    public int Meters { get; set; }

    public string Hours { get; set; } = "";

    public string HoursSource { get; set; } = "";
    public string? HoursUrl { get; set; }

    public string? HoursChecked { get; set; }
    public string? Website { get; set; }

    public string CatalogId { get; set; } = "";

    public string? Street { get; set; }

    public string? Address { get; set; }

    public string? HoursRaw { get; set; }
}

public sealed class StoryRoutes(HttpClient http, GuideOptions guide, string? cacheDir)
{
    static readonly MemoryCache Mem = new(new MemoryCacheOptions());

    readonly OsmCatalog catalog = new(http, Configure(guide, cacheDir), Mem);
    readonly OsrmRouting routing = new(http, guide);

    static GuideOptions Configure(GuideOptions g, string? cacheDir)
    {
        if (cacheDir is not null && string.IsNullOrEmpty(g.Catalog.CacheDir)) g.Catalog.CacheDir = Path.Combine(cacheDir, "osm");
        return g;
    }

    static readonly SemaphoreSlim Gate = new(1, 1);
    static DateTime next = DateTime.MinValue;
    async Task<JsonNode?> Wiki(string url, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try { var w = next - DateTime.UtcNow; if (w > TimeSpan.Zero) await Task.Delay(w, ct); next = DateTime.UtcNow.AddSeconds(1); }
        finally { Gate.Release(); }
        try { return await HttpJson.GetAsync(http, "wikipedia", url, guide.Sources.TimeoutSeconds, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return null; }
    }

    static string KindOf(CatalogItem c) => c.Object.Categories.FirstOrDefault() switch
    {
        ObjectCategory.Temple => "храм", ObjectCategory.Monument => "памятник", ObjectCategory.Museum => "музей",
        ObjectCategory.Archaeology => "археология", ObjectCategory.HistoricBuilding or ObjectCategory.Architecture => "здание",
        ObjectCategory.Viewpoint => "вид", ObjectCategory.PublicSpace => "место", _ => "место",
    };

    public async Task<List<StoryRoute>> BuildAsync(StoryObject obj, StoryProfile p, CancellationToken ct)
    {
        var origin = obj.Location;
        if (origin is null && obj.Id.StartsWith("wd:"))
        {
            var qid = obj.Id[3..];
            var e = await Wiki($"https://www.wikidata.org/w/api.php?action=wbgetentities&ids={qid}&props=claims&format=json", ct);
            var c = e?["entities"]?[qid]?["claims"]?["P625"]?[0]?["mainsnak"]?["datavalue"]?["value"];
            if (c is not null) origin = new GeoPoint(c["latitude"]!.GetValue<double>(), c["longitude"]!.GetValue<double>());
        }
        if (origin is null) return [];
        var near = await catalog.NearbyAsync(origin, 2000, 120, ct);
        var self = new KnowledgeSubject { Name = obj.Name, Aliases = obj.Aliases };
        var pool = near.Where(c => c.Object.Location is { } l && Geo.DistanceMeters(origin, l) > 80
                                   && !StoryChecks.Mentions(c.Object.Name, self) && !StoryChecks.Mentions(obj.Name, new KnowledgeSubject { Name = c.Object.Name }))
                       .Where(c => c.Complex is null || !StoryChecks.Mentions(c.Complex, self))
                       .DistinctBy(c => c.Object.Name).ToList();
        if (pool.Count < 2) return [];
        double Dist(CatalogItem c) => Geo.DistanceMeters(origin, c.Object.Location!);
        double Sig(CatalogItem c) => c.Significance ?? 0;
        var interests = PlaceInterest.FromKeys(p.PlaceKeys.Count > 0 ? p.PlaceKeys : p.Interests);

        var cand = pool.Where(c => Dist(c) <= 1500).ToList();
        if (cand.Count < 2) return [];

        var main = PlaceInterest.Main(cand);
        bool Fits(CatalogItem c) => PlaceInterest.Fits(c, interests);
        double Score(CatalogItem c) => Sig(c) + (Fits(c) ? 1.0 : 0) + (PlaceValue.WantedMuseum(c, interests) ? 1.0 : 0) - Dist(c) / 2500;
        var top = cand.OrderByDescending(Score).Take(8).ToList();

        top = top.OrderBy(PlaceValue.IsBare).ToList();
        var rank = top.Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i);
        int Level(CatalogItem c) => PlaceValue.IsBare(c) ? 1 : PlaceInterest.Level(rank[c], top.Count);
        string Reason(CatalogItem c) => PlaceInterest.Reason(c, interests, main.Contains(c));

        var routeTake = p.Depth == "short" ? 3 : p.Depth == "detailed" ? 5 : 4;
        var known = top.Where(c => !PlaceValue.IsBare(c) && Dist(c) <= 1000).ToList();
        var onRoute = (known.Count >= 2 ? known : top.Where(c => Dist(c) <= 1000)).OrderByDescending(c => Level(c)).ThenByDescending(Score).Take(routeTake).ToList();
        if (onRoute.Count < 2) onRoute = top.Take(Math.Min(routeTake, top.Count)).ToList();
        var ordered = RouteService.OrderTour(origin, onRoute);
        var geo = new List<GeoPoint> { origin };
        geo.AddRange(ordered.Select(o => o.Object.Location!));
        var walk = await RouteLine.BuildAsync(routing, geo, Transport.Walk, ct);
        var route = new StoryRoute { Kind = "map", Title = "Куда дальше" };
        if (walk is not null)
        {
            route.Line = walk.Geometry.Coordinates.Select(c => new[] { c[1], c[0] }).ToList();
            route.Meters = (int)walk.Legs.Sum(l => l.DistanceMeters);
            route.WalkMinutes = (int)Math.Round(walk.Legs.Sum(l => l.DurationSeconds) / 60);
        }
        else
        {
            route.Line = [];
            double m = 0; for (int i = 1; i < geo.Count; i++) m += Geo.DistanceMeters(geo[i - 1], geo[i]) * 1.3;
            route.Meters = (int)m; route.WalkMinutes = (int)Math.Round(m / 75);
        }
        for (int i = 0; i < ordered.Count; i++)
        {
            var o = ordered[i].Object;
            route.Points.Add(new StoryRoutePoint
            {
                Name = o.Name, Lat = o.Location!.Latitude, Lon = o.Location.Longitude, Kind = KindOf(ordered[i]), Interest = Level(ordered[i]), Reason = Reason(ordered[i]),
                OnRoute = true, Order = i + 1, Meters = (int)Math.Round(Dist(ordered[i]) / 10) * 10,
                CatalogId = o.Id, Street = o.Address?.Split(',')[0], Address = o.Address, HoursRaw = o.OpeningHours, Website = o.Website, Hours = o.OpeningHours is { } oh ? StoryHours.Human(oh) : "", HoursSource = o.OpeningHours is null ? "" : "OpenStreetMap",
                HoursUrl = o.OpeningHours is null ? null : o.SourceRefs.FirstOrDefault(x => x.Contains("openstreetmap.org")), HoursChecked = o.OpeningHoursChecked,
                WalkFromPrevMinutes = walk is not null && i < walk.Legs.Count ? (int)Math.Round(walk.Legs[i].DurationSeconds / 60) : 0,
            });
        }
        foreach (var c in top.Where(c => !onRoute.Contains(c)).OrderByDescending(Level).ThenBy(Dist))
            route.Points.Add(new StoryRoutePoint
            {
                Name = c.Object.Name, Lat = c.Object.Location!.Latitude, Lon = c.Object.Location.Longitude, Kind = KindOf(c), Interest = Level(c), Reason = Reason(c),
                Meters = (int)Math.Round(Dist(c) / 10) * 10,
                CatalogId = c.Object.Id, Street = c.Object.Address?.Split(',')[0], Address = c.Object.Address, HoursRaw = c.Object.OpeningHours, Website = c.Object.Website, Hours = c.Object.OpeningHours is { } oh ? StoryHours.Human(oh) : "", HoursSource = c.Object.OpeningHours is null ? "" : "OpenStreetMap",
                HoursUrl = c.Object.OpeningHours is null ? null : c.Object.SourceRefs.FirstOrDefault(x => x.Contains("openstreetmap.org")), HoursChecked = c.Object.OpeningHoursChecked,
            });
        route.TotalMinutes = route.WalkMinutes + 10 * ordered.Count;
        var routes = new List<StoryRoute> { route };

        var refs = near.GroupBy(c => c.Object.Name).ToDictionary(g => g.Key, g => g.SelectMany(c => c.Object.SourceRefs).Distinct().ToList(), StringComparer.Ordinal);
        var described = new Dictionary<string, (string See, string? Url, string? Photo)>();
        foreach (var pt in routes.SelectMany(r => r.Points).DistinctBy(x => x.Name))
            described[pt.Name] = await Describe(refs.GetValueOrDefault(pt.Name) ?? [], ct);
        foreach (var r in routes)
        {
            foreach (var pt in r.Points) { (pt.See, pt.SourceUrl, pt.Photo) = described[pt.Name]; pt.Extract = pt.See; }
            var kinds = r.Points.GroupBy(x => x.Kind).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} ×{g.Count()}");
            r.Blurb = $"маршрут: {r.Points.Count(x => x.OnRoute)} точки · {r.Meters / 1000.0:0.0} км пешком (~{r.WalkMinutes} мин) · с осмотром ~{r.TotalMinutes} мин; на карте ещё {r.Points.Count(x => !x.OnRoute)} мест";
        }
        return routes;
    }

    public async Task<StoryHeader> HeaderAsync(StoryObject obj, ObjectKnowledge? k, CancellationToken ct)
    {
        var h = new StoryHeader { Title = obj.Name, Type = StoryPrompts.TypeName(obj.Type), Lat = obj.Location?.Latitude, Lon = obj.Location?.Longitude };
        if (obj.Id.StartsWith("wd:"))
        {
            var qid = obj.Id[3..];
            var e = await Wiki($"https://www.wikidata.org/w/api.php?action=wbgetentities&ids={qid}&props=claims&format=json", ct);
            var claims = e?["entities"]?[qid]?["claims"];
            JsonNode? V(string p) => claims?[p]?[0]?["mainsnak"]?["datavalue"]?["value"];
            if (V("P625") is { } c) { h.Lat ??= c["latitude"]?.GetValue<double>(); h.Lon ??= c["longitude"]?.GetValue<double>(); }
            if (V("P571") is { } t && t["time"]?.GetValue<string>() is { } time && Regex.Match(time, @"^[+-]0*(\d{1,4})") is { Success: true } ym)
            {
                var prec = t["precision"]?.GetValue<int>() ?? 9;
                var year = int.Parse(ym.Groups[1].Value);
                h.Date = prec <= 7 ? $"{Roman((year - 1) / 100 + 1)} век" : $"{year} год";
            }
            if (V("P6375") is { } addr) h.Address = addr["text"]?.GetValue<string>() ?? "";
            if (V("P856") is JsonValue site) h.Website = site.GetValue<string>();
            var statusIds = (claims?["P1435"] as JsonArray ?? []).Select(x => x?["mainsnak"]?["datavalue"]?["value"]?["id"]?.GetValue<string>()).OfType<string>().Take(3).ToList();
            if (statusIds.Count > 0)
            {
                var l = await Wiki($"https://www.wikidata.org/w/api.php?action=wbgetentities&ids={string.Join("|", statusIds)}&props=labels&languages=ru&format=json", ct);
                h.Status = string.Join("; ", statusIds.Select(id => l?["entities"]?[id]?["labels"]?["ru"]?["value"]?.GetValue<string>()).OfType<string>());
            }
            h.Source = "wikidata";
        }
        if (h.Date.Length == 0 && k?.Basics.FirstOrDefault(b => b.Status == "known" && b.Concept is "construction_period" or "founding" or "origin") is { } bc)
        { h.Date = bc.Value; h.Source = h.Source.Length > 0 ? h.Source + "+knowledge" : "knowledge"; }
        return h;
    }

    static string Roman(int n) => n switch { <= 0 => "", _ => string.Concat(Enumerable.Repeat("X", n / 10)) + (n % 10) switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", 7 => "VII", 8 => "VIII", 9 => "IX", _ => "" } };

    static string Short(string? t)
    {
        t = Regex.Replace(t ?? "", @"\s+", " ").Trim();
        if (t.Length <= 200) return t;
        var cut = t.LastIndexOf(". ", 200, StringComparison.Ordinal);
        return cut > 60 ? t[..(cut + 1)] : t[..200].TrimEnd() + "…";
    }

    public static List<StoryNearby> Nearby(List<StoryRoute>? routes, double? lat, double? lon, int take = 3)
    {
        if (routes is null || lat is null || lon is null) return [];
        var here = new GeoPoint(lat.Value, lon.Value);
        return routes.SelectMany(r => r.Points).DistinctBy(p => p.Name)
            .Select(p => new StoryNearby { Name = p.Name, Kind = p.Kind, Meters = (int)Math.Round(Geo.DistanceMeters(here, new GeoPoint(p.Lat, p.Lon)) / 10) * 10, See = Short(p.See), SourceUrl = p.SourceUrl, Photo = p.Photo })
            .Where(n => n.See.Length > 0).OrderBy(n => n.Meters).Take(take).ToList();
    }

    async Task<(string, string?, string?)> Describe(List<string> refs, CancellationToken ct)
    {
        string? title = refs.FirstOrDefault(r => r.StartsWith("wikipedia:ru:"))?["wikipedia:ru:".Length..];
        var wd = refs.FirstOrDefault(r => r.StartsWith("wikidata:"))?["wikidata:".Length..];
        if (title is null && wd is not null)
        {
            var e = await Wiki($"https://www.wikidata.org/w/api.php?action=wbgetentities&ids={wd}&props=sitelinks|descriptions&sitefilter=ruwiki&languages=ru&format=json", ct);
            title = e?["entities"]?[wd]?["sitelinks"]?["ruwiki"]?["title"]?.GetValue<string>();
            if (title is null)
            {
                var d = e?["entities"]?[wd]?["descriptions"]?["ru"]?["value"]?.GetValue<string>();
                return (d ?? "", $"https://www.wikidata.org/wiki/{wd}", null);
            }
        }
        if (title is null) return ("", null, null);
        var s = await Wiki($"https://ru.wikipedia.org/api/rest_v1/page/summary/{Uri.EscapeDataString(title.Replace(' ', '_'))}", ct);
        var extract = s?["extract"]?.GetValue<string>() ?? "";
        var sentences = Regex.Split(extract, @"(?<=[.!?])\s+(?=[А-ЯЁA-Z])").Where(x => x.Length > 0).ToList();
        var see = "";
        foreach (var x in sentences) { if (see.Length > 0 && see.Length + x.Length > 260) break; see += (see.Length > 0 ? " " : "") + x; }
        var photo = s?["thumbnail"]?["source"]?.GetValue<string>();
        return (see, $"https://ru.wikipedia.org/wiki/{Uri.EscapeDataString(title.Replace(' ', '_'))}", photo);
    }
}
