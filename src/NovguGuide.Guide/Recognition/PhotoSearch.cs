using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;
using NovguGuide.Sdk.Yandex;

namespace NovguGuide.Guide.Recognition;

public sealed class PaidCallCounter(string? file, Func<DateTime>? utcNow = null)
{
    readonly object gate = new();
    readonly Func<DateTime> now = utcNow ?? (() => DateTime.UtcNow);
    DateOnly day;
    int count;
    bool loaded;

    void Load()
    {
        if (loaded) return;
        loaded = true;
        try
        {
            if (file is not null && File.Exists(file) && JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(file)) is { } d
                && d.TryGetValue("day", out var dd) && DateOnly.TryParse(dd.GetString(), out var parsed) && d.TryGetValue("count", out var c))
            { day = parsed; count = c.GetInt32(); }
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or FormatException) { }
    }

    void Save()
    {
        if (file is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(new { day = day.ToString("yyyy-MM-dd"), count }));
            File.Move(file + ".tmp", file, overwrite: true);
        }
        catch (IOException) { }
    }

    public bool TryAcquire(int dailyLimit)
    {
        lock (gate)
        {
            Load();
            var today = DateOnly.FromDateTime(now());
            if (day != today) { day = today; count = 0; }
            if (dailyLimit > 0 && count >= dailyLimit) return false;
            count++;
            Save();
            return true;
        }
    }

    public void Release()
    {
        lock (gate) { if (count > 0) { count--; Save(); } }
    }

    public int Today { get { lock (gate) { Load(); return day == DateOnly.FromDateTime(now()) ? count : 0; } } }
}

public sealed record PhotoCandidate(string ObjectId, double Confidence, double Score, ExternalPlace? Outside = null);

public sealed record PhotoMatch(string Status, IReadOnlyList<PhotoCandidate> Candidates);

public sealed class PhotoSearch(GuideOptions options, YandexSearchClient? yandex, IObjectCatalog catalog, ExternalPlaceFinder outside,
    IMemoryCache cache, PaidCallCounter counter, ILogger<PhotoSearch> log)
{

    public const int MaxYandexBytes = 2_359_296;

    const double SimilarShare = 0.6;
    const double GeoRadiusMeters = 1500, CloseMeters = 300;

    PhotoSearchSettings Settings => options.PhotoSearch;
    public bool Available => yandex is not null && options.Yandex.AllowPaidRequests && options.Yandex.UseImageSearch;

    public async Task<PhotoMatch> RecognizeAsync(byte[] jpeg, GeoPoint? at, CancellationToken ct)
    {
        var hits = await SearchAsync(jpeg, ct);
        var match = await MatchCatalogAsync(hits, at, ct);
        if (match.Candidates.Count == 0) match = await MatchOutsideAsync(hits, ct);
        log.LogInformation("Photo search: status {Status}, candidates {Count}", match.Status, match.Candidates.Count);
        return match;
    }

    static ProviderException Unavailable() => ProviderException.Unavailable("photo-search", "Распознавание по фото сейчас недоступно. Повторите позже.");

    async Task<IReadOnlyList<ImageSearchHit>> SearchAsync(byte[] jpeg, CancellationToken ct)
    {
        if (!Available || jpeg.Length > MaxYandexBytes) throw Unavailable();
        var key = "yandex-photo:" + Convert.ToHexString(SHA256.HashData(jpeg));
        if (cache.TryGetValue(key, out IReadOnlyList<ImageSearchHit>? hits) && hits is not null) return hits;
        if (!counter.TryAcquire(Settings.DailyLimit)) throw Unavailable();
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, Settings.TimeoutSeconds)));
            hits = await yandex!.SearchByImageAsync(jpeg, limit.Token);
            cache.Set(key, hits, TimeSpan.FromHours(Math.Max(0.1, Settings.CacheHours)));
            return hits;
        }
        catch (YandexSearchException ex)
        {
            if (ex.StatusCode is 401 or 403 or 429 or >= 500) counter.Release();
            log.LogWarning("Photo search: Yandex answered {Status}", ex.StatusCode);
            throw Unavailable();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            if (ex is HttpRequestException) counter.Release();
            log.LogWarning("Photo search: Yandex unavailable ({Kind})", ex.GetType().Name);
            throw Unavailable();
        }
    }

    async Task<PhotoMatch> MatchCatalogAsync(IReadOnlyList<ImageSearchHit> hits, GeoPoint? at, CancellationToken ct)
    {
        var pool = await PoolAsync(at, ct);
        var homeStem = Settings.HomeWord;
        var scores = YandexPhotoMatcher.Score(hits, pool, homeStem: homeStem, at: at);
        if (at is not null) scores = BoostNearby(scores, pool, at);
        var thresholds = new YandexPhotoMatcher.Thresholds { AcceptScore = Settings.AcceptScore, AcceptRatio = Settings.AcceptRatio, MaybeScore = Settings.MaybeScore };
        var (status, found) = YandexPhotoMatcher.Decide(scores, thresholds);
        var candidates = found.Select(c => new PhotoCandidate(c.Id, c.Confidence, scores.First(s => s.ObjectId == c.Id).Score)).ToList();
        var match = ApplyFloor(new PhotoMatch(status, candidates), Settings.MinConfidence);
        return at is null || match.Candidates.Count == 0 ? match : OneOfNamesakes(ApplyFloor(PreferNearest(match, scores, pool, at), Settings.MinConfidence), pool, at);
    }

    static List<YandexScore> BoostNearby(IReadOnlyList<YandexScore> scores, IReadOnlyList<PhotoPoolItem> pool, GeoPoint at)
    {
        var near = pool.Where(p => p.Lat is { } la && p.Lon is { } lo && Geo.DistanceMeters(at, new GeoPoint(la, lo)) <= GeoRadiusMeters).Select(p => p.Id).ToHashSet();
        return scores.Select(s => near.Contains(s.ObjectId) ? s with { Score = Math.Round(s.Score * 2, 3) } : s).OrderByDescending(s => s.Score).ToList();
    }

    public static PhotoMatch PreferNearest(PhotoMatch match, IReadOnlyList<YandexScore> scores, IReadOnlyList<PhotoPoolItem> pool, GeoPoint at)
    {
        var places = pool.ToDictionary(p => p.Id);
        double Distance(string id) => places.TryGetValue(id, out var p) && p.Lat is { } la && p.Lon is { } lo
            ? Geo.DistanceMeters(at, new GeoPoint(la, lo)) : double.MaxValue;
        var similar = scores.Where(s => s.Score >= SimilarShare * scores[0].Score).OrderBy(s => Distance(s.ObjectId)).ToList();
        if (similar.Count < 2 || Distance(similar[0].ObjectId) > GeoRadiusMeters) return match;
        double confidence = match.Candidates.Max(c => c.Confidence);
        var ordered = similar.Take(3).Select((s, i) => new PhotoCandidate(s.ObjectId, Math.Round(confidence * (i == 0 ? 1 : 0.6), 3), s.Score)).ToList();
        bool onlyOneClose = Distance(ordered[0].ObjectId) <= CloseMeters && Distance(ordered[1].ObjectId) > 2 * CloseMeters;
        return onlyOneClose ? new PhotoMatch("recognized", [ordered[0]]) : new PhotoMatch("ambiguous", ordered);
    }

    public static PhotoMatch OneOfNamesakes(PhotoMatch match, IReadOnlyList<PhotoPoolItem> pool, GeoPoint at)
    {
        var places = pool.ToDictionary(p => p.Id);
        double Distance(PhotoCandidate c) => places.TryGetValue(c.ObjectId, out var p) && p.Lat is { } la && p.Lon is { } lo
            ? Geo.DistanceMeters(at, new GeoPoint(la, lo)) : double.MaxValue;
        var kept = match.Candidates.GroupBy(c => places.TryGetValue(c.ObjectId, out var p) ? TextNorm.Normalize(p.Name) : c.ObjectId).SelectMany(same =>
        {
            var byConfidence = same.OrderByDescending(c => c.Confidence).ToList();
            if (byConfidence.Count < 2 || byConfidence[0].Confidence >= 2 * byConfidence[1].Confidence) return byConfidence.Take(1);
            return [byConfidence.MinBy(Distance)! with { Confidence = byConfidence[0].Confidence }];
        }).OrderByDescending(c => c.Confidence).ToList();
        return kept.Count == match.Candidates.Count ? match : new PhotoMatch(kept.Count == 1 ? "recognized" : "ambiguous", kept);
    }

    async Task<PhotoMatch> MatchOutsideAsync(IReadOnlyList<ImageSearchHit> hits, CancellationToken ct)
    {
        var places = await outside.FindAsync(hits, ct);
        if (places.Count == 0) return new PhotoMatch("not_found", []);
        var top = places[0].Score;
        var candidates = places.Where(p => p.Score >= SimilarShare * top)
            .Select(p => new PhotoCandidate(p.Id, Math.Round(Math.Min(0.99, 1 - Math.Exp(-p.Score / 1.5)), 3), Math.Round(p.Score, 3), p)).ToList();
        return new PhotoMatch(candidates.Count == 1 ? "recognized" : "ambiguous", candidates);
    }

    const double MinShownConfidence = 0.15;

    public static PhotoMatch ApplyFloor(PhotoMatch m, double min)
    {
        if (min <= 0 || m.Candidates.Count == 0) return m;
        if (m.Candidates.Max(c => c.Confidence) < min) return new PhotoMatch("not_found", []);
        var shown = m.Candidates.Where(c => c.Confidence >= MinShownConfidence).ToList();
        return shown.Count == m.Candidates.Count ? m : new PhotoMatch(m.Status, shown);
    }

    async Task<IReadOnlyList<PhotoPoolItem>> PoolAsync(GeoPoint? at, CancellationToken ct)
    {
        var center = new GeoPoint(options.Routing.CenterLatitude, options.Routing.CenterLongitude);
        var items = new List<CatalogItem>();
        try { items.AddRange(await catalog.NearbyAsync(center, 15000, 500, ct)); }
        catch (ProviderException) { }
        if (at is not null && Geo.DistanceMeters(center, at) > 15000)
        {
            try { items.AddRange(await catalog.NearbyAsync(at, 2000, 200, ct)); }
            catch (ProviderException) { }
        }
        var extra = ExtraAliases();
        return items.DistinctBy(i => i.Object.Id).Select(i =>
        {
            var o = i.Object;
            var aliases = extra.TryGetValue(o.Id, out var x) ? o.Aliases.Concat(x).ToList() : o.Aliases;
            var kind = o.KindHint ?? (o.Categories.Contains(ObjectCategory.Museum) ? "museum" : o.Categories.Contains(ObjectCategory.Temple) ? "temple" : "place");
            return new PhotoPoolItem(o.Id, o.Name, aliases, kind, o.Location?.Latitude, o.Location?.Longitude);
        }).ToList();
    }

    IReadOnlyDictionary<string, string[]>? aliasCache;

    IReadOnlyDictionary<string, string[]> ExtraAliases()
    {
        if (aliasCache is not null) return aliasCache;
        var path = Path.IsPathRooted(Settings.AliasesPath) ? Settings.AliasesPath : Path.Combine(AppContext.BaseDirectory, Settings.AliasesPath);
        try
        {
            if (File.Exists(path))
                return aliasCache = JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(path)) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException) { log.LogWarning("Файл алиасов не прочитан: {Error}", ex.GetType().Name); }
        return aliasCache = new Dictionary<string, string[]>();
    }
}
