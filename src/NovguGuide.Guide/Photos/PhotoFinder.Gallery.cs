using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Photos;

public sealed record GalleryPhoto(string Url, string Thumb, int Width, int Height, string Caption, string Author, string License, string Page);

public sealed partial class PhotoFinder
{
    public const int GalleryMin = 4, GalleryMax = 12;

    public const int GalleryCandidates = 30;

    static readonly Regex Inside = new(@"interior|fresco|\bicons?\b|iconostas|mural|wall painting|paintings? (in|of)|mosaic|интерьер|фреск|икон|роспис|мозаик|внутри", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Outside = new(@"exterior|drawing|\bplans?\b|\bmaps?\b|postcard|stamp|coin|in art|graffiti|views? of|facade|фасад|чертеж|чертёж|план\b|открытк|марк[аи]\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task<List<GalleryPhoto>> InteriorGalleryAsync(string qid, string objectName, string language, CancellationToken ct, double seconds = 25)
    {
        if (!Regex.IsMatch(qid, @"^Q\d{1,12}$")) return [];
        Deadline.Value = DateTime.UtcNow.AddSeconds(seconds);
        var items = new List<(string File, string? Label)>();
        var files = new List<(string File, string Category)>();
        try { items = await WikidataArtworks(qid, language, ct); }
        catch (Exception ex) when (ex is ProviderException or HttpRequestException or InvalidOperationException) { }
        try { files = await InteriorFiles(qid, ct); }
        catch (Exception ex) when (ex is ProviderException or HttpRequestException or InvalidOperationException) { }

        var order = items.Take(15).Select(i => (i.File, i.Label, Category: "")).ToList();
        var groups = files.GroupBy(f => f.Category).Select(g => new Queue<(string File, string Category)>(g)).ToList();
        while (order.Count < GalleryCandidates * 2 && groups.Any(g => g.Count > 0))
            foreach (var g in groups)
                if (g.Count > 0 && g.Dequeue() is var f && order.All(o => o.File != f.File)) order.Add((f.File, null, f.Category));
        var result = new List<GalleryPhoto>();
        for (int i = 0; i < order.Count && result.Count < GalleryCandidates; i += 20)
        {
            var batch = order.Skip(i).Take(20).ToList();
            Dictionary<string, JsonNode> infos;
            try { infos = await GalleryInfo(batch.Select(b => b.File).ToList(), language, ct); }
            catch (Exception ex) when (ex is ProviderException or HttpRequestException or InvalidOperationException) { break; }
            foreach (var b in batch)
            {
                if (result.Count >= GalleryCandidates) break;
                if (!infos.TryGetValue(b.File, out var info)) continue;
                string M(string key) => info["extmetadata"]?[key]?["value"]?.ToString() is { } v ? Plain(v) : "";
                var url = info["thumburl"]?.GetValue<string>() ?? info["url"]?.GetValue<string>();
                var width = info["thumbwidth"]?.GetValue<int>() ?? 0;
                var height = info["thumbheight"]?.GetValue<int>() ?? 0;
                var license = M("LicenseShortName");
                if (url is null || license.Length == 0 || (info["width"]?.GetValue<int>() ?? 0) < 500) continue;
                var author = CleanAuthor(M("Artist"), language);
                if (author.Length is 0 or > 80) author = "Wikimedia Commons";
                var caption = b.Label ?? Caption(M("ImageDescription"), b.File, b.Category, objectName, language);
                var thumb = Regex.Replace(url, @"/\d{3,4}px-", "/330px-");
                if (result.All(r => r.Url != url)) result.Add(new GalleryPhoto(url, thumb, width, height, caption, author, license, info["descriptionurl"]?.GetValue<string>() ?? ""));
            }
        }
        return result;
    }

    public static string CleanAuthor(string raw, string language)
    {
        var a = Regex.Replace(raw, @"\s*Original uploader.*$|^[a-z]{2}:", "", RegexOptions.IgnoreCase).Trim();
        if (Regex.IsMatch(a, "unknown|анонимн|неизвест|anonymous", RegexOptions.IgnoreCase)) return language == "en" ? "Unknown author" : "Автор неизвестен";
        return a;
    }

    static string Plain(string html) => Regex.Replace(Regex.Replace(System.Net.WebUtility.HtmlDecode(html), "<[^>]+>", " "), @"\s+", " ").Trim();

    public static string Caption(string description, string file, string category, string objectName, string language)
    {
        var ru = language != "en";

        var text = Regex.Replace(description, @"\s*\([^()]*(област|район|улиц|region|oblast)[^()]*\)", "", RegexOptions.IgnoreCase).Trim().TrimEnd('.');
        bool fits = text.Length is >= 8 and <= 140 && (ru ? ForeignScript.HasCyrillic(text) && !ForeignScript.Has(text) : !ForeignScript.HasCyrillic(text));
        if (fits) return text;
        var hint = category + " " + file;
        var kind = Regex.IsMatch(hint, "iconostas|иконостас", RegexOptions.IgnoreCase) ? (ru ? "Иконостас" : "Iconostasis")
            : Regex.IsMatch(hint, "fresco|фреск", RegexOptions.IgnoreCase) ? (ru ? "Фреска" : "Fresco")
            : Regex.IsMatch(hint, @"\bicons?\b|икон", RegexOptions.IgnoreCase) ? (ru ? "Икона" : "Icon")
            : Regex.IsMatch(hint, "mosaic|мозаик", RegexOptions.IgnoreCase) ? (ru ? "Мозаика" : "Mosaic")
            : Regex.IsMatch(hint, "mural|painting|роспис", RegexOptions.IgnoreCase) ? (ru ? "Роспись" : "Wall painting")
            : ru ? "Интерьер" : "Interior";
        return $"{kind}. {(objectName.Length > 0 ? char.ToUpperInvariant(objectName[0]) + objectName[1..] : objectName)}";
    }

    async Task<List<(string File, string? Label)>> WikidataArtworks(string qid, string language, CancellationToken ct)
    {
        var q = $"haswbstatement:P276={qid}|P195={qid} haswbstatement:P18";
        var search = await Wm("wikidata", $"{WdApi}?action=query&list=search&srlimit=20&format=json&formatversion=2&srsearch={HttpJson.Q(q)}", ct);
        var ids = (search["query"]?["search"]?.AsArray() ?? []).Select(x => x?["title"]?.GetValue<string>()).OfType<string>().ToList();
        if (ids.Count == 0) return [];
        var lang = language == "en" ? "en" : "ru";
        var ent = await Wm("wikidata", $"{WdApi}?action=wbgetentities&ids={string.Join("%7C", ids)}&props=labels|claims&languages={lang}&format=json", ct);
        var result = new List<(string, string?)>();
        foreach (var id in ids)
        {
            var e = ent["entities"]?[id];
            var label = e?["labels"]?[lang]?["value"]?.GetValue<string>();
            var image = e?["claims"]?["P18"]?[0]?["mainsnak"]?["datavalue"]?["value"]?.GetValue<string>();
            if (label is { Length: > 2 } && image is not null) result.Add(("File:" + image, char.ToUpperInvariant(label[0]) + label[1..]));
        }
        return result;
    }

    async Task<List<(string File, string Category)>> InteriorFiles(string qid, CancellationToken ct)
    {
        var ent = await Wm("wikidata", $"{WdApi}?action=wbgetentities&ids={qid}&props=claims&format=json", ct);
        var root = ent["entities"]?[qid]?["claims"]?["P373"]?[0]?["mainsnak"]?["datavalue"]?["value"]?.GetValue<string>();
        if (root is null) return [];
        async Task<List<string>> Members(string category, string type, int limit) =>
            (await Wm("commons", $"{CommonsApi}?action=query&list=categorymembers&cmtype={type}&cmlimit={limit}&format=json&formatversion=2&cmtitle={HttpJson.Q(category)}", ct))
                ["query"]?["categorymembers"]?.AsArray().Select(x => x?["title"]?.GetValue<string>()).OfType<string>().ToList() ?? [];
        static string Name(string category) => category["Category:".Length..];

        var relevant = new List<string>();

        static HashSet<string> Words(string t) => Regex.Matches(t.ToLowerInvariant(), @"\p{L}{4,}").Select(m => m.Value).ToHashSet();
        var rootWords = Words(root);
        var level1 = (await Members("Category:" + root, "subcat", 40)).Where(c => !Outside.IsMatch(Name(c)) && (Inside.IsMatch(Name(c)) || Words(Name(c)).Count(rootWords.Contains) >= 2)).Take(20).ToList();
        foreach (var c in level1.OrderByDescending(c => Inside.IsMatch(Name(c))).Take(10))
        {
            bool inside = Inside.IsMatch(Name(c));
            if (inside) relevant.Add(c);

            foreach (var s in (await Members(c, "subcat", 30)).Where(s => !Outside.IsMatch(Name(s)) && (inside || Inside.IsMatch(Name(s)))).Take(8))
                if (!relevant.Contains(s)) relevant.Add(s);
        }
        var files = new List<(string, string)>();
        static bool Picture(string f) => Regex.IsMatch(f, @"\.(jpe?g|png)$", RegexOptions.IgnoreCase) && !Outside.IsMatch(f);
        foreach (var c in relevant.Take(10))
            files.AddRange((await Members(c, "file", 60)).Where(Picture).Select(f => (f, Name(c))));

        files.AddRange((await Members("Category:" + root, "file", 200)).Where(f => Picture(f) && Inside.IsMatch(f)).Select(f => (f, "")));
        return files.DistinctBy(f => f.Item1).ToList();
    }

    async Task<Dictionary<string, JsonNode>> GalleryInfo(List<string> titles, string language, CancellationToken ct)
    {
        var lang = language == "en" ? "en" : "ru";
        var root = await Wm("commons", $"{CommonsApi}?action=query&format=json&formatversion=2&prop=imageinfo&iiprop=url|size|extmetadata&iiurlwidth=1280&iiextmetadatalanguage={lang}&titles={HttpJson.Q(string.Join("|", titles))}", ct);
        var renamed = (root["query"]?["normalized"]?.AsArray() ?? []).ToDictionary(n => n!["to"]!.GetValue<string>(), n => n!["from"]!.GetValue<string>());
        var result = new Dictionary<string, JsonNode>();
        foreach (var page in root["query"]?["pages"]?.AsArray() ?? [])
            if (page?["title"]?.GetValue<string>() is { } title && page["imageinfo"]?[0] is { } info)
                result[renamed.GetValueOrDefault(title, title)] = info;
        return result;
    }
}
