using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Places;

public sealed class PlaceDescriber(HttpClient http, GuideOptions guide, ILogger<PlaceDescriber> log)
{
    readonly ConcurrentDictionary<string, string> memo = new();

    public Dictionary<string, string> Cached(IReadOnlyList<ObjectRef> places, string language)
    {
        var lang = language == "en" ? "en" : "ru";
        var result = new Dictionary<string, string>();
        foreach (var o in places) if (memo.TryGetValue(lang + "|" + o.Id, out var m)) result[o.Id] = m;
        return result;
    }

    public async Task<Dictionary<string, string>> DescribeFastAsync(IReadOnlyList<ObjectRef> places, string language, double waitSeconds, CancellationToken ct)
    {
        var load = DescribeAsync(places, language, CancellationToken.None);
        try { return await load.WaitAsync(TimeSpan.FromSeconds(waitSeconds), ct); }
        catch (TimeoutException) { return Cached(places, language); }
    }

    public async Task<Dictionary<string, string>> DescribeAsync(IReadOnlyList<ObjectRef> places, string language, CancellationToken ct)
    {
        var result = new Dictionary<string, string>();
        if (guide.Mode == GuideMode.Mock || places.Count == 0) return result;
        var lang = language == "en" ? "en" : "ru";
        var todo = new List<(ObjectRef O, string? Title, string? Qid)>();
        foreach (var o in places)
        {
            if (memo.TryGetValue(lang + "|" + o.Id, out var m)) { result[o.Id] = m; continue; }
            var refs = Refs(o, lang);
            if (refs.Title is not null || refs.Qid is not null) todo.Add(refs);
        }
        if (todo.Count == 0) return result;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, guide.Sources.TimeoutSeconds)));
        try
        {
            var (descriptions, extracts, _) = await FetchAsync(todo, lang, cts.Token);
            foreach (var t in todo)
            {
                var text = extracts.GetValueOrDefault(t.O.Id) ?? descriptions.GetValueOrDefault(t.O.Id);
                if (string.IsNullOrWhiteSpace(text)) continue;
                var s = Short(text);
                result[t.O.Id] = s;
                memo[lang + "|" + t.O.Id] = s;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {

            log.LogInformation("Описания точек не получены: {Error}", ex.GetType().Name);
        }
        return result;
    }

    public async Task<Dictionary<string, string>?> AboutAsync(IReadOnlyList<ObjectRef> places, string language, CancellationToken ct)
    {
        var lang = language == "en" ? "en" : "ru";
        var todo = places.Select(o => Refs(o, lang)).Where(t => t.Title is not null || t.Qid is not null).ToList();
        if (todo.Count == 0) return [];
        try
        {
            var (descriptions, extracts, complete) = await FetchAsync(todo, lang, ct);
            if (!complete) return null;
            var result = new Dictionary<string, string>(descriptions);
            foreach (var (id, text) in extracts) result.TryAdd(id, FirstSentence(text));
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException)
        {
            log.LogInformation("Описания мест не получены: {Error}", ex.GetType().Name);
            return null;
        }
    }

    static (ObjectRef O, string? Title, string? Qid) Refs(ObjectRef o, string lang) => (o,
        o.SourceRefs.FirstOrDefault(r => r.StartsWith($"wikipedia:{lang}:"))?[$"wikipedia:{lang}:".Length..],
        o.SourceRefs.FirstOrDefault(r => Regex.IsMatch(r, @"^wikidata:Q\d+$"))?["wikidata:".Length..]);

    async Task<(Dictionary<string, string> Descriptions, Dictionary<string, string> Extracts, bool Complete)> FetchAsync(
        List<(ObjectRef O, string? Title, string? Qid)> todo, string lang, CancellationToken ct)
    {
        var complete = true;

        var descriptions = new Dictionary<string, string>();
        var qids = todo.Where(t => t.Qid is not null).Select(t => t.Qid!).Distinct().Take(50).ToList();
        var titles = todo.ToDictionary(t => t.O.Id, t => t.Title);
        if (qids.Count > 0)
        {
            var wd = await GetAsync($"https://www.wikidata.org/w/api.php?action=wbgetentities&ids={string.Join('|', qids)}&props=sitelinks|descriptions&sitefilter={lang}wiki&languages={lang}&format=json", ct);
            complete &= wd is not null;
            foreach (var t in todo.Where(t => t.Qid is not null))
            {
                var e = wd?["entities"]?[t.Qid!];
                titles[t.O.Id] ??= e?["sitelinks"]?[$"{lang}wiki"]?["title"]?.GetValue<string>();
                if (e?["descriptions"]?[lang]?["value"]?.GetValue<string>() is { Length: > 0 } d) descriptions[t.O.Id] = d;
            }
        }

        var extracts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var wanted = titles.Values.OfType<string>().Distinct().Take(20).ToList();
        if (wanted.Count > 0)
        {
            var wp = await GetAsync($"https://{lang}.wikipedia.org/w/api.php?action=query&prop=extracts&exintro=1&explaintext=1&exsentences=2&exlimit=20&redirects=1&format=json&titles={Uri.EscapeDataString(string.Join('|', wanted))}", ct);
            complete &= wp is not null;
            var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in (wp?["query"]?["normalized"] as JsonArray ?? []).Concat(wp?["query"]?["redirects"] as JsonArray ?? []))
                if (n?["from"]?.GetValue<string>() is { } from && n["to"]?.GetValue<string>() is { } to) renamed[from] = to;
            var pages = wp?["query"]?["pages"] as JsonObject ?? [];
            foreach (var w in wanted)
            {
                var name = w;
                while (renamed.TryGetValue(name, out var next) && next != name) name = next;
                var page = pages.Select(kv => kv.Value).FirstOrDefault(p => string.Equals(p?["title"]?.GetValue<string>(), name, StringComparison.OrdinalIgnoreCase));
                if (page?["extract"]?.GetValue<string>() is { Length: > 0 } x) extracts[w] = x;
            }
        }
        var byId = new Dictionary<string, string>();
        foreach (var t in todo)
            if (titles[t.O.Id] is { } title && extracts.TryGetValue(title, out var x)) byId[t.O.Id] = x;
        return (descriptions, byId, complete);
    }

    readonly ConcurrentDictionary<string, (string? Essence, PhotoV1? Cover)> quick = new();

    public async Task<(string? Essence, PhotoV1? Cover)> QuickAsync(string? qid, string? ruTitle, string language, double seconds, CancellationToken ct)
    {
        if (guide.Mode == GuideMode.Mock || qid is null && ruTitle is null) return (null, null);
        var lang = language == "en" ? "en" : "ru";
        var key = $"{lang}|{qid}|{ruTitle}";
        if (quick.TryGetValue(key, out var hit)) return hit;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, seconds)));
        try
        {
            string? title = lang == "ru" ? ruTitle : null, description = null, file = null;
            if (qid is not null)
            {
                var wd = await GetAsync($"https://www.wikidata.org/w/api.php?action=wbgetentities&ids={qid}&props=sitelinks|descriptions|claims&sitefilter={lang}wiki&languages={lang}&format=json", cts.Token);
                var e = wd?["entities"]?[qid];
                title ??= e?["sitelinks"]?[$"{lang}wiki"]?["title"]?.GetValue<string>();
                description = e?["descriptions"]?[lang]?["value"]?.GetValue<string>();
                file = e?["claims"]?["P18"]?[0]?["mainsnak"]?["datavalue"]?["value"]?.GetValue<string>();
            }
            string? essence = null;
            if (title is not null)
            {
                var wp = await GetAsync($"https://{lang}.wikipedia.org/w/api.php?action=query&prop=extracts|pageimages&exintro=1&explaintext=1&exsentences=2&piprop=name&redirects=1&format=json&formatversion=2&titles={Uri.EscapeDataString(title)}", cts.Token);
                var page = (wp?["query"]?["pages"] as JsonArray)?.FirstOrDefault();
                if (page?["extract"]?.GetValue<string>() is { Length: > 0 } x) essence = FirstSentence(x);
                file ??= page?["pageimage"]?.GetValue<string>();
            }
            essence ??= description is { Length: > 0 } ? char.ToUpperInvariant(description[0]) + description[1..] + "." : null;
            PhotoV1? cover = null;
            if (file is not null)
            {
                var ci = await GetAsync($"https://commons.wikimedia.org/w/api.php?action=query&prop=imageinfo&iiprop=url|extmetadata&iiurlwidth=1024&iiextmetadatafilter=Artist|LicenseShortName&format=json&formatversion=2&titles={Uri.EscapeDataString("File:" + file.Replace('_', ' '))}", cts.Token);
                var page = (ci?["query"]?["pages"] as JsonArray)?.FirstOrDefault();
                var info = (page?["imageinfo"] as JsonArray)?.FirstOrDefault();
                var url = info?["thumburl"]?.GetValue<string>() ?? info?["url"]?.GetValue<string>();
                if (url is not null)
                {
                    var meta = info!["extmetadata"];
                    string? Meta(string k) => meta?[k]?["value"]?.GetValue<string>() is { } v ? Regex.Replace(System.Net.WebUtility.HtmlDecode(Regex.Replace(v, "<[^>]+>", "")), @"\s+", " ").Trim() : null;
                    cover = new PhotoV1
                    {
                        Url = url, Page = info["descriptionurl"]?.GetValue<string>(), Caption = Regex.Replace(Path.GetFileNameWithoutExtension(file), "[_]", " "),
                        Author = Meta("Artist") is { Length: > 0 and < 120 } a ? a : "Wikimedia Commons", License = Meta("LicenseShortName"), Year = null, Verified = true,
                    };
                }
            }
            var res = (essence, cover);
            quick[key] = res;
            return res;
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            log.LogInformation("Быстрая суть не получена: {Error}", ex.GetType().Name);
            return (null, null);
        }
    }

    public static string FirstSentence(string text)
    {
        var t = Short(text);
        foreach (Match m in Regex.Matches(t, @"[.!?](?=\s+[А-ЯЁA-Z«])"))
            if (m.Index >= 40 && !Regex.IsMatch(t[..m.Index], @"(\b[вгс]|\bвв|\bгг|\bул|\bим|\bсв)$")) return t[..(m.Index + 1)];
        return t;
    }

    async Task<JsonNode?> GetAsync(string url, CancellationToken ct)
    {
        using var resp = await http.GetAsync(url, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
    }

    public static string Short(string text)
    {

        var t = Regex.Replace(text.Replace("\u0301", ""), @"\s*\([^()]{0,120}\)", "");
        t = Regex.Replace(t, @"\s+", " ").Trim();
        if (t.Length <= 200) return t;
        var cut = t.LastIndexOf(". ", 200, StringComparison.Ordinal);
        return cut > 60 ? t[..(cut + 1)] : t[..200].TrimEnd() + "…";
    }
}
