using System.Text.RegularExpressions;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Photos;

public sealed partial class PhotoFinder
{
    readonly Dictionary<string, Task<List<(string File, string Caption)>>> articleImages = [];

    Task<List<(string File, string Caption)>> ArticleImages(StoryObject obj, CancellationToken ct)
    {
        lock (articleImages) return articleImages.TryGetValue(obj.Id, out var t) ? t : articleImages[obj.Id] = LoadArticleImages(obj, ct);
    }

    async Task<List<(string File, string Caption)>> LoadArticleImages(StoryObject obj, CancellationToken ct)
    {
        var list = new List<(string, string)>();
        try
        {
            var title = obj.WikipediaTitle;
            if (title is null && obj.Id.StartsWith("wd:"))
            {
                var qid = obj.Id[3..];
                var e = await Wm("wikidata", $"{WdApi}?action=wbgetentities&ids={qid}&props=sitelinks&sitefilter=ruwiki&format=json", ct);
                title = e["entities"]?[qid]?["sitelinks"]?["ruwiki"]?["title"]?.GetValue<string>();
            }
            if (title is null) return list;
            var page = await Wm("wikipedia", $"https://ru.wikipedia.org/w/api.php?action=parse&page={HttpJson.Q(title)}&prop=text&format=json&formatversion=2&redirects=1", ct);
            var html = page["parse"]?["text"]?.GetValue<string>() ?? "";
            var blocks = Regex.Matches(html, @"<figure[^>]*>.*?</figure>|<li class=""gallerybox"".*?</li>", RegexOptions.Singleline);
            foreach (Match b in blocks)
            {
                var fn = Regex.Match(b.Value, @"href=""/wiki/(?:%D0%A4%D0%B0%D0%B9%D0%BB|File|Файл):([^""#?]+)""");
                var cap = Regex.Match(b.Value, @"<figcaption>(.*?)</figcaption>|class=""gallerytext"">(.*?)</div>", RegexOptions.Singleline);
                if (!fn.Success || !cap.Success) continue;
                var text = System.Net.WebUtility.HtmlDecode(Regex.Replace(cap.Groups[1].Success && cap.Groups[1].Length > 0 ? cap.Groups[1].Value : cap.Groups[2].Value, "<[^>]+>", "")).Trim();
                var file = Uri.UnescapeDataString(fn.Groups[1].Value).Replace('_', ' ');
                if (text.Length > 0 && !Regex.IsMatch(file, @"\.(svg|png)$", RegexOptions.IgnoreCase)) list.Add((file, text));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
        return list;
    }

    readonly Dictionary<string, Task<List<(string File, string Label)>>> categoryFiles = [];

    Task<List<(string File, string Label)>> CategoryFiles(StoryObject obj, CancellationToken ct)
    {
        lock (categoryFiles) return categoryFiles.TryGetValue(obj.Id, out var t) ? t : categoryFiles[obj.Id] = LoadCategoryFiles(obj, ct);
    }

    async Task<List<(string File, string Label)>> LoadCategoryFiles(StoryObject obj, CancellationToken ct)
    {
        var files = new List<(string File, string Label)>();
        if (!obj.Id.StartsWith("wd:") && obj.Location is null) return files;
        string? cache = cacheDir is null ? null : Path.Combine(cacheDir, "photos", "cat4-" + Regex.Replace(obj.Id, @"[^\w]", "_") + ".json");
        if (cache is not null && File.Exists(cache) && File.GetLastWriteTimeUtc(cache) > DateTime.UtcNow.AddDays(-30))
            return System.Text.Json.JsonSerializer.Deserialize<List<string[]>>(File.ReadAllText(cache))!.Select(x => (x[0], x[1])).ToList();
        try
        {
            if (obj.Location is { } gl)
            {

                var objSubject = new KnowledgeSubject { Name = obj.Name, Aliases = obj.Aliases };
                var coord = FormattableString.Invariant($"{gl.Latitude}|{gl.Longitude}");
                var g = await Wm("commons", $"{CommonsApi}?action=query&list=geosearch&gscoord={HttpJson.Q(coord)}&gsradius=100&gsnamespace=6&gslimit=50&format=json&formatversion=2", ct);
                files.AddRange((g["query"]?["geosearch"]?.AsArray() ?? []).Select(x => x?["title"]?.GetValue<string>()).OfType<string>()
                    .Where(t => Regex.IsMatch(t, @"\.(jpe?g|png|webp)$", RegexOptions.IgnoreCase) && StoryChecks.Mentions(FileCaption(t), objSubject)).Select(t => (t, "")));
            }
            var qid = obj.Id.StartsWith("wd:") ? obj.Id[3..] : null;
            var ent = qid is null ? null : await Wm("wikidata", $"{WdApi}?action=wbgetentities&ids={qid}&props=claims&format=json", ct);
            var cat = ent?["entities"]?[qid!]?["claims"]?["P373"]?[0]?["mainsnak"]?["datavalue"]?["value"]?.GetValue<string>();
            if (cat is null) return Save(files);
            files.Insert(0, ("#cat", cat));
            var cats = new List<string> { "Category:" + cat };
            async Task<List<string>> Subs(string c) => (await Wm("commons", $"{CommonsApi}?action=query&list=categorymembers&cmtype=subcat&cmlimit=30&format=json&formatversion=2&cmtitle={HttpJson.Q(c)}", ct))
                ["query"]?["categorymembers"]?.AsArray().Select(x => x?["title"]?.GetValue<string>()).OfType<string>().ToList() ?? [];
            var level1 = (await Subs(cats[0])).Take(15).ToList();
            cats.AddRange(level1);

            foreach (var c in level1.Where(c => !Regex.IsMatch(c, @"histor|in art|postcard|graffiti|map|plan|drawing", RegexOptions.IgnoreCase)).Take(6))
                cats.AddRange((await Subs(c)).Where(x => !cats.Contains(x)).Take(8));
            foreach (var c in cats)
            {
                var m = await Wm("commons", $"{CommonsApi}?action=query&list=categorymembers&cmtype=file&cmlimit=200&format=json&formatversion=2&cmtitle={HttpJson.Q(c)}", ct);

                var label = c == cats[0] ? "" : c["Category:".Length..];
                files.AddRange((m["query"]?["categorymembers"]?.AsArray() ?? []).Select(x => x?["title"]?.GetValue<string>()).OfType<string>()
                    .Where(t => Regex.IsMatch(t, @"\.(jpe?g|png|webp)$", RegexOptions.IgnoreCase)).Select(t => (t, label)));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { return files.DistinctBy(f => f.File).ToList(); }
        return Save(files);

        List<(string File, string Label)> Save(List<(string File, string Label)> list)
        {
            var result = list.DistinctBy(f => f.File).ToList();
            if (cache is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
                File.WriteAllText(cache, System.Text.Json.JsonSerializer.Serialize(result.Select(f => new[] { f.File, f.Label })));
            }
            return result;
        }
    }
}
