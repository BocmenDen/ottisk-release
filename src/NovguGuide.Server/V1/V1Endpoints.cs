using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Server.V1;

public sealed class V1Endpoint;

public sealed record LongRequest(int Seconds);

public static class V1Endpoints
{
    public const string ItemKey = "novguguide.v1";

    public static bool IsV1(HttpContext ctx) => ctx.Items.ContainsKey(ItemKey) || ctx.GetEndpoint()?.Metadata.GetMetadata<V1Endpoint>() is not null;

    public static (int Status, string Code) Code(int status, string code) => (status, code) switch
    {
        (404, _) => (404, "object_not_found"),
        (429, _) => (429, "rate_limited"),
        (503, "provider_not_configured") => (503, "provider_not_configured"),
        (503, _) => (503, "provider_unavailable"),
        (504, _) => (504, "timeout"),
        (502, _) => (502, "provider_unavailable"),
        ( >= 400 and < 500, _) => (status, "bad_request"),
        _ => (500, "internal_error"),
    };

    public static void Map(WebApplication app, GuideOptions options)
    {
        var story = options.Story;
        app.MapGet("/health", (ProviderSet p, StoryEngine engine, ProxyHealth proxy, PhotoSearch search, PaidCallCounter calls) => Results.Json(HealthBody(options, p, engine, proxy, search, calls)))
            .WithMetadata(new V1Endpoint()).WithTags("v1").WithSummary("Жив ли сервер и готовы ли источники (без сетевых и платных вызовов)");

        PlaceNames.City = story.City;
        var v1 = app.MapGroup("/api/v1").WithTags("v1");

        v1.AddEndpointFilter(async (c, next) => { var r = await next(c); return V1Lang.IsEn ? LanguageResult.English(r) : LanguageResult.Russian(r); });

        v1.MapGet("/profile/schema", (string? lang) => Results.Json(ProfileSchema(lang == "en" ? "en" : "ru")))
            .WithMetadata(new V1Endpoint()).WithSummary("Поля профиля с вариантами и подписями для экранов");

        v1.MapGet("/objects", async (string? query, string? lat, string? lon, int? radius, int? limit, string? lang, string? bbox, DiscoveryService svc, ProviderSet providers, PlacePhotos photos, PlaceHints hints, PlaceAbout about, CancellationToken ct) =>
            {
                V1Lang.Set(lang);
                if (!string.IsNullOrWhiteSpace(bbox))
                {
                    var box = await ByBoxAsync(bbox, limit, query, lat, lon, radius, providers, photos, ct);
                    await hints.FillAsync(box.Objects, ct);
                    about.Fill(box.Objects, providers.Catalog, V1Lang.Current);
                    return box;
                }
                var at = Point(lat, lon, "lat", "lon", required: false);
                var n = Math.Clamp(limit ?? 10, 1, InputLimits.MaxSearchLimit);
                var r = radius ?? NearbyPlaces.DefaultRadius;
                if (r is < NearbyPlaces.MinRadius or > NearbyPlaces.MaxRadius)
                    throw new GuideValidationException("radius вне диапазона.", new Dictionary<string, string[]> { ["radius"] = [$"От {NearbyPlaces.MinRadius} до {NearbyPlaces.MaxRadius} м."] });
                List<ObjectRef> found;
                if (!string.IsNullOrWhiteSpace(query))
                    found = (await svc.SearchAsync(new SearchRequest { Query = query.Trim(), Location = at, City = at is null ? story.City : null, Limit = n }, ct)).Items;
                else if (at is not null)
                {

                    var items = await providers.Catalog.NearbyAsync(at, r, 400, ct);
                    found = NearbyPlaces.Rank(items, at, r, n).Select(c => c.Object.Plain()).ToList();
                }
                else throw new GuideValidationException("Нужен query или lat и lon.", new Dictionary<string, string[]> { ["query"] = ["Название или координаты."] });
                await photos.FillAsync(found, PlacePhotos.WaitSeconds, ct);
                var answer = new ObjectsResultV1 { Objects = found.Select(o => V1Map.Place(o, V1Lang.Current)).ToList() };
                await hints.FillAsync(answer.Objects, ct);
                about.Fill(answer.Objects, providers.Catalog, V1Lang.Current);
                return answer;
            })
            .WithMetadata(new V1Endpoint()).WithSummary("Поиск по названию и/или рядом с точкой (radius 100–5000 м): без мелочи, сначала значимые, с фото").Produces<ObjectsResultV1>();

        v1.MapPost("/story", async (HttpContext http, StoryRequestV1 req, bool? stream, StoryEngine engine, CancellationToken ct) =>
            {
                if (stream != true) return Results.Json(await engine.BuildAsync(req, null, ct), GuideJson.Options);
                await StreamAsync(http, req, engine, ct);
                return Results.Empty;
            })
            .WithMetadata(new V1Endpoint(), new LongRequest(story.TimeoutSeconds + 30))
            .WithSummary("Рассказ об объекте по профилю + карта «Куда дальше»; ?stream=true — NDJSON: progress… → object → (progress|block)… → map → done | error").Produces<StoryV1>();

        v1.MapPost("/routes/suggest", async (RouteSuggestRequestV1 req, RouteService svc, PlaceDescriber describer, PlacePhotos photos, ProviderSet providers, PlaceHints hints, PlaceAbout about, CancellationToken ct) =>
            {
                var profile = Profile.From(req.Profile, req.TimeBudgetMinutes);
                var origin = Origin(req.Origin);
                var must = (req.MustInclude ?? []).Select(x => x?.Trim() ?? "").Where(x => x.Length > 0).Distinct().ToList();
                if (must.Count > MaxInclude || must.Any(x => x.Length > 64))
                    throw new GuideValidationException($"mustInclude — не больше {MaxInclude} ID объектов.", new Dictionary<string, string[]> { ["mustInclude"] = [$"До {MaxInclude} ID."] });
                var constraints = must.Count == 0 ? null : new RouteConstraints { MustVisitObjectIds = must };
                var s = await svc.SuggestAsync(new RouteRequest { Origin = origin, Preferences = profile.ToPreferences(), History = Seen(req.Seen), Constraints = constraints }, ct, MaxSuggest);
                var see = await describer.DescribeFastAsync(s.Points.Select(p => p.Object).ToList(), profile.Language, DescribeWaitSeconds, ct);

                var interests = profile.ToPreferences().Interests;
                foreach (var p in s.Points)
                {
                    var t = PlaceInterest.Reason(new CatalogItem(p.Object), interests, p.InterestLevel == 3, profile.Language, see.GetValueOrDefault(p.Object.Id));
                    p.Reason = char.ToUpperInvariant(t[0]) + t[1..] + ".";
                }

                var seenReasons = new HashSet<string>();
                foreach (var p in s.Points)
                {
                    if (seenReasons.Add(p.Reason)) continue;
                    if (see.GetValueOrDefault(p.Object.Id) is { Length: > 0 } seen)
                    {
                        var first = System.Text.RegularExpressions.Regex.Match(seen, @"^[^.!?]{12,110}").Value.Trim();
                        if (first.Length > 0) p.Reason = p.Reason.TrimEnd('.') + " — " + (char.IsUpper(first[0]) && first.Length > 1 && !char.IsUpper(first[1]) ? char.ToLowerInvariant(first[0]) + first[1..] : first) + ".";
                    }
                }
                var result = V1Map.Suggest(s, profile.Language, see);
                await photos.FillPlacesAsync(result.Points.Select(p => p.Place), providers.Catalog, PlacePhotos.WaitSeconds, ct);
                await hints.FillAsync(result.Points.Select(p => p.Place), ct);
                about.Fill(result.Points.Select(p => p.Place), providers.Catalog, profile.Language);

                if (s.SparseHere)
                {
                    var starts = await svc.StartsAsync(new RouteRequest { Origin = origin, Preferences = profile.ToPreferences(), History = Seen(req.Seen) }, ct, excludeNearMeters: 600);
                    if (starts.Count > 0) result.Starts = V1Map.Starts(starts);
                }
                return result;
            })
            .WithMetadata(new V1Endpoint()).WithSummary("Маршрут, шаг 1: 8–15 мест по интересам; preselected — те, что влезают в timeBudgetMinutes").Produces<RouteSuggestV1>();

        v1.MapPost("/routes/starts", async (StartsRequestV1 req, RouteService svc, CancellationToken ct) =>
            {
                var profile = Profile.From(req.Profile);
                var starts = await svc.StartsAsync(new RouteRequest { Origin = Origin(req.Origin), Preferences = profile.ToPreferences(), History = Seen(req.Seen) }, ct);
                return new StartsV1 { Starts = V1Map.Starts(starts) };
            })
            .WithMetadata(new V1Endpoint()).WithSummary("Откуда начать: 1–3 района с самым большим числом ценных мест в ~800 м (значимость × интерес, без виденного)").Produces<StartsV1>();

        v1.MapPost("/routes", async (RouteRequestV1 req, RouteService svc, PlacePhotos photos, ProviderSet providers, PlaceHints hints, PlaceAbout about, CancellationToken ct) =>
            {
                var profile = Profile.From(req.Profile, req.TimeBudgetMinutes);
                var origin = Origin(req.Origin);
                var include = (req.Include ?? []).Select(x => x?.Trim() ?? "").Where(x => x.Length > 0).Distinct().ToList();
                if (include.Count > MaxInclude || include.Any(x => x.Length > 64))
                    throw new GuideValidationException($"include — не больше {MaxInclude} ID объектов.", new Dictionary<string, string[]> { ["include"] = [$"До {MaxInclude} ID из /routes/suggest."] });
                var constraints = include.Count == 0 ? null : new RouteConstraints { MustVisitObjectIds = include, OnlyMustVisit = true };
                var route = await svc.GenerateAsync(new RouteRequest { Origin = origin, Preferences = profile.ToPreferences(), History = Seen(req.Seen), Constraints = constraints }, ct);
                var result = V1Map.Route(route, profile.Language);
                await photos.FillPlacesAsync(result.Stops.SelectMany(st => st.Points).Select(p => p.Place), providers.Catalog, PlacePhotos.WaitSeconds, ct);
                await hints.FillAsync(result.Stops.SelectMany(st => st.Points).Select(p => p.Place), ct);
                about.Fill(result.Stops.SelectMany(st => st.Points).Select(p => p.Place), providers.Catalog, profile.Language);
                return result;
            })
            .WithMetadata(new V1Endpoint()).WithSummary("Маршрут по интересам и времени; include — ровно по выбранным точкам в оптимальном порядке").Produces<RouteV1>();
    }

    public const int MaxSuggest = 15;

    public const int MaxInclude = 40;

    public const double DescribeWaitSeconds = 1.0;

    public const int MaxBoxDiagonal = 12000;

    public const double BoxWaitSeconds = 3;

    static async Task<ObjectsResultV1> ByBoxAsync(string bbox, int? limit, string? query, string? lat, string? lon, int? radius, ProviderSet providers, PlacePhotos photos, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(query) || !string.IsNullOrWhiteSpace(lat) || !string.IsNullOrWhiteSpace(lon) || radius is not null)
            throw new GuideValidationException("bbox не сочетается с query, lat, lon, radius.", new Dictionary<string, string[]> { ["bbox"] = ["Либо bbox, либо query/lat/lon/radius."] });
        var parts = bbox.Split(',', StringSplitOptions.TrimEntries);
        var nums = new double[4];
        if (parts.Length != 4 || parts.Where((p, i) => !double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out nums[i])).Any())
            throw new GuideValidationException("bbox — четыре числа через запятую: юг,запад,север,восток.", new Dictionary<string, string[]> { ["bbox"] = ["Например 58.51,31.26,58.53,31.29."] });
        var (s, w, n, e) = (nums[0], nums[1], nums[2], nums[3]);
        Check(new GeoPoint(s, w), "bbox"); Check(new GeoPoint(n, e), "bbox");
        if (s >= n || w >= e)
            throw new GuideValidationException("bbox: юг меньше севера, запад меньше востока.", new Dictionary<string, string[]> { ["bbox"] = ["Порядок: юг,запад,север,восток."] });
        var diagonal = Geo.DistanceMeters(new GeoPoint(s, w), new GeoPoint(n, e));
        if (diagonal > MaxBoxDiagonal)
            throw new GuideValidationException("bbox слишком большой.", new Dictionary<string, string[]> { ["bbox"] = [$"Диагональ не больше {MaxBoxDiagonal / 1000} км."] });
        var count = Math.Clamp(limit ?? 50, 1, 100);
        var center = new GeoPoint((s + n) / 2, (w + e) / 2);
        var (items, pending) = await providers.Catalog.BoxAsync(center, (int)Math.Ceiling(diagonal / 2) + 50, 600, TimeSpan.FromSeconds(BoxWaitSeconds), ct);
        var found = NearbyPlaces.RankBox(items, s, w, n, e, count).Select(c => c.Object.Plain()).ToList();
        await photos.FillAsync(found, 0.5, ct);
        return new ObjectsResultV1 { Objects = found.Select(o => V1Map.Place(o, V1Lang.Current)).ToList(), Pending = pending };
    }

    static GeoPoint Origin(LatLonV1? o) => o?.Lat is double la && o.Lon is double lo
        ? Check(new GeoPoint(la, lo), "origin")
        : throw new GuideValidationException("Нужна точка старта origin {lat, lon}.", new Dictionary<string, string[]> { ["origin"] = ["Обязательное поле."] });

    static History Seen(SeenV1? seen) => new()
    {
        ViewedObjects = (seen?.ObjectIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().Take(InputLimits.MaxViewedObjects)
            .Select(id => new ViewedObject { ObjectId = id, ViewedAt = DateTimeOffset.UtcNow }).ToList(),
    };

    public static async Task<RecognizeResultV1> RecognizeByPhotoSearchAsync(HttpContext http, IFormFile? photo, string? lat, string? lon, GuideOptions options,
        PhotoProcessor processor, PhotoSearch search, IObjectCatalog catalog, PlacePhotos? photos, CancellationToken ct, PlaceHints? hints = null, PlaceAbout? about = null)
    {
        http.Items[ItemKey] = true;
        if (photo is null) throw new GuideValidationException("Нужен файл photo (multipart/form-data).", new Dictionary<string, string[]> { ["photo"] = ["Обязательное поле."] });
        if (photo.Length > options.Limits.MaxPhotoBytes) throw new GuideValidationException($"Фото больше {options.Limits.MaxPhotoBytes / 1024 / 1024} МБ.", status: 413, code: "photo_too_large");
        var at = Point(lat, lon, "lat", "lon", required: false);
        using var ms = new MemoryStream((int)photo.Length);
        await photo.CopyToAsync(ms, ct);
        var jpeg = processor.Sanitize(ms.ToArray());
        var match = await search.RecognizeAsync(jpeg, at, ct);
        var result = new RecognizeResultV1 { Status = match.Status, Source = "yandex" };
        var fromCatalog = new List<PlaceV1>();
        foreach (var c in match.Candidates)
        {
            PlaceV1 place;
            if (c.Outside is { } o)
                place = new PlaceV1 { Id = o.Id, Name = o.Name, Kind = o.Kind, Lat = o.Location.Latitude, Lon = o.Location.Longitude, Photo = o.Photo };
            else if (await catalog.FindAsync(c.ObjectId, ct) is { } item)
                fromCatalog.Add(place = V1Map.Place(item.Object.Plain(), V1Lang.Current));
            else continue;
            place.Confidence = c.Confidence;
            result.Candidates.Add(place);
        }
        if (result.Candidates.Count == 0) result.Status = "not_found";
        if (hints is not null) await hints.FillAsync(result.Candidates, ct);
        about?.Fill(result.Candidates, catalog, V1Lang.Current);
        if (photos is not null && fromCatalog.Count > 0) await photos.FillPlacesAsync(fromCatalog, catalog, 1.0, ct);
        return result;
    }

    static GeoPoint? Point(string? lat, string? lon, string latName, string lonName, bool required)
    {
        if (string.IsNullOrWhiteSpace(lat) && string.IsNullOrWhiteSpace(lon))
            return required ? throw new GuideValidationException("Нужны lat и lon.") : null;
        if (!double.TryParse(lat, NumberStyles.Float, CultureInfo.InvariantCulture, out var la) || !double.TryParse(lon, NumberStyles.Float, CultureInfo.InvariantCulture, out var lo))
            throw new GuideValidationException("lat и lon — числа с точкой.", new Dictionary<string, string[]> { [latName] = ["Например 58.5215."], [lonName] = ["Например 31.2755."] });
        return Check(new GeoPoint(la, lo), latName);
    }

    static GeoPoint Check(GeoPoint p, string field) => p.Latitude is >= -90 and <= 90 && p.Longitude is >= -180 and <= 180
        ? p : throw new GuideValidationException("Координаты вне диапазона.", new Dictionary<string, string[]> { [field] = ["lat −90…90, lon −180…180."] });

    static async Task StreamAsync(HttpContext http, StoryRequestV1 req, StoryEngine engine, CancellationToken ct)
    {
        var res = http.Response;
        var started = false;
        var gate = new SemaphoreSlim(1, 1);
        var english = new EnglishPass();
        var russian = new RussianPass();
        async Task Write(object line)
        {
            await gate.WaitAsync(ct);
            try { await WriteLine(line); } finally { gate.Release(); }
        }
        async Task WriteLine(object line)
        {
            if (!started)
            {
                res.StatusCode = 200;
                res.ContentType = "application/x-ndjson; charset=utf-8";
                res.Headers.CacheControl = "no-cache";
                res.Headers["X-Accel-Buffering"] = "no";
                started = true;
            }
            var node = JsonSerializer.SerializeToNode(line, GuideJson.Options);
            var json = (V1Lang.IsEn ? english.Fix(node) : russian.Fix(node))!.ToJsonString(GuideJson.Options);
            await res.WriteAsync(json + "\n", ct);
            await res.Body.FlushAsync(ct);
        }
        try
        {
            await engine.BuildAsync(req, (type, fields) =>
            {
                var line = new Dictionary<string, object?> { ["type"] = type };
                foreach (var kv in fields) line[kv.Key] = kv.Value;
                return Write(line);
            }, ct);
        }
        catch (GuideException ex) when (started)
        {

            var (_, code) = Code(ex.Status, ex.Code);
            await Write(new Dictionary<string, object> { ["type"] = "error", ["code"] = code, ["message"] = ex.Message, ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? http.TraceIdentifier });
        }
        catch (Exception ex) when (started && ex is not OperationCanceledException)
        {
            await Write(new Dictionary<string, object> { ["type"] = "error", ["code"] = "internal_error", ["message"] = "Внутренняя ошибка сервера.", ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? http.TraceIdentifier });
            throw;
        }
    }

    static object HealthBody(GuideOptions o, ProviderSet p, StoryEngine engine, ProxyHealth proxy, PhotoSearch search, PaidCallCounter calls)
    {
        var checks = new List<object>();
        void Add(string name, bool ok, string detail) => checks.Add(new { name, status = ok ? "ok" : "unavailable", detail });
        var mock = o.Mode == GuideMode.Mock;
        Add("catalog", true, mock ? "mock: демо-данные" : p.Catalog.Name);
        Add("routing", p.Routing is not null, p.Routing?.Name ?? "не подключён: время в пути — приблизительно");
        Add("storyLlm", engine.IsConfigured && !mock, engine.IsConfigured ? (mock ? "в режиме mock рассказ не строится" : "модель рассказа настроена") : "нет ключа модели рассказа: /story вернёт 503");
        Add("search", engine.SearchConfigured, engine.SearchConfigured ? "поиск источников настроен" : "нет ключа поиска: только Википедия");
        var limitText = o.PhotoSearch.DailyLimit > 0 ? $"из {o.PhotoSearch.DailyLimit}" : "(лимита нет)";
        if (search.Available) Add("recognition", true, $"поиск по фото через Яндекс, платных вызовов сегодня {calls.Today} {limitText}");
        else Add("recognition", false, "поиск по фото выключен: нет ключа Yandex Cloud или платные запросы запрещены");
        var (proxyOk, proxyDetail) = proxy.Status();
        Add("proxy", proxyOk, proxyDetail);
        var core = engine.IsConfigured && !mock;
        return new { status = core ? "ok" : "degraded", checks };
    }

    static object ProfileSchema(string lang)
    {
        string L(string k) => ProfileLabels.Get(k, lang);
        object Options(string[] values) => values.Select(v => new { value = v, label = L(v) }).ToArray();
        return new
        {
            fields = new object[]
            {
                new { name = "interests", label = L("interests"), type = "multiSelect", min = 0, max = 2, @default = Array.Empty<string>(), options = Profile.InterestKeys.Select(v => new { value = v, label = L(v == "art" ? "interestArt" : v) }).ToArray() },
                new { name = "style", label = L("style"), type = "select", @default = "guide", options = Options(lang == "en" ? Profile.Styles.Where(s => s != "chronicle").ToArray() : Profile.Styles) },
                new { name = "depth", label = L("depth"), type = "select", @default = "medium", options = Options(Profile.Depths) },
                new { name = "transport", label = L("transport"), type = "select", @default = "walk", options = Options(Profile.Transports) },
                new { name = "language", label = L("language"), type = "select", @default = "ru", options = Options(Profile.Languages) },
            },
            route = new[] { new { name = "timeBudgetMinutes", label = L("timeBudgetMinutes"), type = "integer", min = 15, max = 600, @default = 60, presets = new[] { 30, 60, 120, 240 } } },
            seen = new { objectIds = "ID уже виденных объектов", factIds = "ID уже показанных фактов" },
        };
    }
}
