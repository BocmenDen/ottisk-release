using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Photos;

public sealed partial class PhotoFinder
{

    static readonly SemaphoreSlim WmGate = new(1, 1);
    static DateTime wmNext = DateTime.MinValue, wmSlowUntil = DateTime.MinValue;
    static double wmBackoff;

    public static double WikimediaIntervalSeconds { get; set; } = 0.5;

    public static double WikimediaSlowIntervalSeconds { get; set; } = 1.2;

    public static int WikimediaCacheDays { get; set; } = 14;

    static readonly AsyncLocal<DateTime?> Deadline = new();

    public static void Limit(double seconds) => Deadline.Value = seconds > 0 ? DateTime.UtcNow.AddSeconds(seconds) : null;

    async Task<JsonNode> Wm(string provider, string url, CancellationToken ct)
    {
        string? file = null;
        if (cacheDir is not null && WikimediaCacheDays > 0)
        {
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(url)))[..24];
            file = Path.Combine(cacheDir, "wm", hash[..2], hash + ".json");
            try
            {
                if (File.Exists(file) && File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddDays(-WikimediaCacheDays))
                    return JsonNode.Parse(await File.ReadAllTextAsync(file, ct))!;
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException) { }
        }
        for (var attempt = 1; ; attempt++)
        {
            if (Deadline.Value is { } dl && DateTime.UtcNow >= dl) throw ProviderException.Timeout(provider, "лимит времени этапа фото исчерпан");
            await WmGate.WaitAsync(ct);
            try
            {

                if (Deadline.Value is { } dl2 && wmNext >= dl2) throw ProviderException.Timeout(provider, "лимит времени этапа фото исчерпан");
                var wait = wmNext - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
                var now = DateTime.UtcNow;
                wmNext = now.AddSeconds(now < wmSlowUntil ? Math.Max(WikimediaIntervalSeconds, WikimediaSlowIntervalSeconds) : WikimediaIntervalSeconds);
            }
            finally { WmGate.Release(); }
            try
            {
                var root = await HttpJson.GetAsync(http, provider, url, guide.Sources.TimeoutSeconds, ct);
                if (file is not null && root["error"] is null)
                {
                    try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); await File.WriteAllTextAsync(file, root.ToJsonString(), ct); }
                    catch (IOException) { }
                }
                wmBackoff = 0;
                return root;
            }
            catch (ProviderException ex) when (ex.Code == "provider_rate_limited" && attempt < 5)
            {
                await WmGate.WaitAsync(ct);
                try
                {
                    var now = DateTime.UtcNow;
                    wmBackoff = Math.Min(8, Math.Max(2, wmBackoff * 2));
                    if (wmNext < now.AddSeconds(wmBackoff)) wmNext = now.AddSeconds(wmBackoff);
                    wmSlowUntil = now.AddSeconds(60);
                }
                finally { WmGate.Release(); }
            }
        }
    }
    const string WdApi = "https://www.wikidata.org/w/api.php";
    const string CommonsApi = "https://commons.wikimedia.org/w/api.php";

    static string NormFile(string t) { t = t.Replace('_', ' ').Trim(); return (t.StartsWith("File:", StringComparison.OrdinalIgnoreCase) ? t[5..] : t).ToLowerInvariant(); }

    static string? CommonsTitle(StoryMedia m)
    {
        if (m.PageUrl is { } pu && pu.Contains("/wiki/File:")) return Uri.UnescapeDataString(pu[(pu.IndexOf("/wiki/File:") + 6)..]).Replace('_', ' ');
        if (m.Url is not { } u || !u.Contains("upload.wikimedia.org")) return null;
        var seg = new Uri(u).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        var i = seg.IndexOf("commons");
        if (i < 0) return null;
        if (i + 1 < seg.Count && seg[i + 1] == "thumb") i++;
        return i + 3 < seg.Count ? "File:" + Uri.UnescapeDataString(seg[i + 3]).Replace('_', ' ') : null;
    }
    static string FileCaption(string title) => Regex.Replace(title, @"^File:|\.[a-zA-Z]{3,4}$", "").Replace('_', ' ');

    static double Km(double lat1, double lon1, double lat2, double lon2)
    {
        static double R(double d) => d * Math.PI / 180;
        var a = Math.Pow(Math.Sin(R(lat2 - lat1) / 2), 2) + Math.Cos(R(lat1)) * Math.Cos(R(lat2)) * Math.Pow(Math.Sin(R(lon2 - lon1) / 2), 2);
        return 6371 * 2 * Math.Asin(Math.Sqrt(a));
    }

    sealed record CommonsFile(string Url, string Page, string Description, string? License);

    async Task<CommonsFile?> CommonsInfo(string title, CancellationToken ct)
    {
        var root = await Wm("commons", $"{CommonsApi}?action=query&format=json&formatversion=2&prop=imageinfo&iiprop=url|extmetadata&iiurlwidth=1024&titles={HttpJson.Q(title)}", ct);
        var info = root["query"]?["pages"]?[0]?["imageinfo"]?[0];
        if (info is null) return null;
        string M(string key) => info["extmetadata"]?[key]?["value"]?.GetValue<string>() is { } v ? Regex.Replace(Regex.Replace(v, "<[^>]+>", " "), @"\s+", " ").Trim() : "";
        return new CommonsFile(info["thumburl"]?.GetValue<string>() ?? info["url"]?.GetValue<string>() ?? "", info["descriptionurl"]?.GetValue<string>() ?? "", M("ImageDescription"), M("LicenseShortName") is { Length: > 0 } l ? l : null);
    }

    public async Task<GeoPoint?> WikidataLocation(string qid, CancellationToken ct)
    {
        var ent = await Wm("wikidata", $"{WdApi}?action=wbgetentities&ids={qid}&props=claims&format=json", ct);
        var v = ent["entities"]?[qid]?["claims"]?["P625"]?[0]?["mainsnak"]?["datavalue"]?["value"];
        return v is null ? null : new GeoPoint(v["latitude"]!.GetValue<double>(), v["longitude"]!.GetValue<double>());
    }
}
