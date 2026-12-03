using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Photos;

public sealed class PastVuImages(HttpClient http, GuideOptions options) : IHistoricalImageProvider
{
    public string Name => "pastvu";

    public async Task<IReadOnlyList<ImageAsset>> FindAsync(ObjectRef obj, int? yearFrom, int? yearTo, int limit, CancellationToken ct)
    {
        if (obj.Location is null) return [];
        var p = new JsonObject
        {
            ["geo"] = new JsonArray(Math.Round(obj.Location.Latitude, 6), Math.Round(obj.Location.Longitude, 6)),
            ["limit"] = Math.Clamp(limit * 2, 30, 120),
        };
        var url = $"{options.Images.PastVuUrl.TrimEnd('/')}?method=photo.giveNearestPhotos&params={HttpJson.Q(p.ToJsonString())}";
        var root = await HttpJson.GetAsync(http, Name, url, options.Images.TimeoutSeconds, ct);
        if (root["code"] is not null || root["error"] is not null)
            throw ProviderException.BadResponse(Name, $"PastVu вернул ошибку {root["code"]?.ToString() ?? "error"}.");

        var names = new[] { obj.Name }.Concat(obj.Aliases).ToList();
        var list = new List<ImageAsset>();
        foreach (var ph in root["result"]?["photos"]?.AsArray() ?? [])
        {
            var title = ph?["title"]?.GetValue<string>() ?? "";
            var file = ph?["file"]?.GetValue<string>();
            var cid = ph?["cid"]?.GetValue<long>();

            if (file is null || cid is null || !names.Any(n => CatalogSearch.NameScore(n, title) > 0)) continue;

            int? y1 = ph!["year"]?.GetValue<int>(), y2 = ph["year2"]?.GetValue<int>() ?? y1;
            if (y1 is null && ph["y"]?.GetValue<string>() is { } ys && Regex.Match(ys, @"\d{4}") is { Success: true } m) y1 = y2 = int.Parse(m.Value);
            if (yearFrom is not null && (y2 ?? int.MaxValue) < yearFrom) continue;
            if (yearTo is not null && (y1 ?? int.MinValue) > yearTo) continue;
            list.Add(new ImageAsset
            {
                Status = ImageStatus.Available,
                Kind = ImageKind.Archival,
                Url = $"https://pastvu.com/_p/d/{file}",
                PageUrl = $"https://pastvu.com/p/{cid}",
                Caption = y1 is null ? title : $"{title} ({(y1 == y2 ? y1.ToString() : $"{y1}–{y2}")})",
                YearFrom = y1, YearTo = y2,
                Attribution = $"PastVu, снимок №{cid}",
                License = null,
                Warnings = ["Условия использования снимка — на его странице PastVu; при публикации укажите источник."],

                ShotFrom = ph["geo"] is JsonArray g && g.Count == 2 ? new GeoPoint(g[0]!.GetValue<double>(), g[1]!.GetValue<double>()) : null,
                ShotDirection = ph["dir"]?.GetValue<string>() is { Length: > 0 and <= 2 } dir ? dir : null,
            });
            if (list.Count >= limit) break;
        }
        return list;
    }
}

public sealed class CommonsImages(HttpClient http, GuideOptions options) : IHistoricalImageProvider
{
    public string Name => "wikimedia-commons";
    const int ArchivalBefore = 1992;

    public async Task<IReadOnlyList<ImageAsset>> FindAsync(ObjectRef obj, int? yearFrom, int? yearTo, int limit, CancellationToken ct)
    {
        if (obj.Location is null) return [];
        var url = "https://commons.wikimedia.org/w/api.php?action=query&format=json&formatversion=2&generator=geosearch&ggsnamespace=6&ggsradius=300&ggslimit=50" +
                  $"&ggscoord={HttpJson.Num(Math.Round(obj.Location.Latitude, 5))}|{HttpJson.Num(Math.Round(obj.Location.Longitude, 5))}" +
                  "&prop=imageinfo&iiprop=url|extmetadata&iiurlwidth=1280&iiextmetadatafilter=DateTimeOriginal|LicenseShortName|Artist|ImageDescription|ObjectName";
        var root = await HttpJson.GetAsync(http, Name, url, options.Images.TimeoutSeconds, ct);
        var names = new[] { obj.Name }.Concat(obj.Aliases).Select(TextNorm.Normalize).Where(n => n.Length >= 4).ToList();
        var list = new List<ImageAsset>();
        foreach (var page in root["query"]?["pages"]?.AsArray() ?? [])
        {
            var info = page?["imageinfo"]?[0];
            if (info is null) continue;
            var meta = info["extmetadata"];
            string? M(string k) => meta?[k]?["value"]?.GetValue<string>() is { } v ? StripHtml(v) : null;
            var title = page!["title"]!.GetValue<string>().Replace("File:", "");
            var text = TextNorm.Normalize($"{title} {M("ObjectName")} {M("ImageDescription")}");
            if (!names.Any(n => text.Contains(n, StringComparison.Ordinal))) continue;
            int? year = M("DateTimeOriginal") is { } dt && Regex.Match(dt, @"\b(1[89]\d\d|20\d\d)\b") is { Success: true } ym ? int.Parse(ym.Value) : null;
            if (yearFrom is not null && (year is null || year < yearFrom)) continue;
            if (yearTo is not null && (year is null || year > yearTo)) continue;
            list.Add(new ImageAsset
            {
                Status = ImageStatus.Available,
                Kind = year is < ArchivalBefore ? ImageKind.Archival : ImageKind.Modern,
                Url = info["thumburl"]?.GetValue<string>() ?? info["url"]?.GetValue<string>(),
                PageUrl = info["descriptionurl"]?.GetValue<string>(),
                Caption = TextNorm.Truncate(M("ImageDescription") is { Length: > 0 } d ? d : Path.GetFileNameWithoutExtension(title), 200),
                YearFrom = year, YearTo = year,
                Attribution = M("Artist") is { Length: > 0 } a ? $"{TextNorm.Truncate(a, 120)} / Wikimedia Commons" : "Wikimedia Commons",
                License = M("LicenseShortName"),
            });
        }
        return list.OrderBy(i => i.YearFrom ?? int.MaxValue).Take(limit).ToList();
    }

    static string StripHtml(string s) => Regex.Replace(Regex.Replace(s, "<[^>]+>", " "), @"\s+", " ").Trim();
}
