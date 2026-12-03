using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace NovguGuide.Guide.Photos;

public sealed record WebPhoto(string Url, string Page, string Site, string Caption, string Kind, string? Subject = null);

public sealed record WebPhotoLog(string Url, string Result);

public sealed partial class WebPhotos
{
    const int MaxPages = 10, MaxDownloads = 40, MaxForModel = 8, MaxSubjects = 6, MaxDetailPhotos = 12, AboutSentences = 3, SearchSeconds = 15;
    const int ModelSide = 512, MinSites = 2;
    const long MaxImageBytes = 8 * 1024 * 1024;
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(75), Keep = TimeSpan.FromDays(30);

    readonly HttpClient model;
    readonly HttpClient web;
    readonly StorySettings settings;
    readonly ILogger<WebPhotos> log;
    readonly IWebSearch search;
    readonly PhotoFinder commons;
    readonly ConcurrentDictionary<string, Task<List<WebPhoto>>> running = new();

    public WebPhotos(HttpClient model, GuideOptions guide, ILogger<WebPhotos> log)
    {
        this.model = model;
        this.log = log;
        settings = guide.Story;
        web = PublicWeb(guide.UserAgent);

        var searchHttp = OutboundProxy.Client(guide.Proxy, TimeSpan.FromSeconds(30));
        searchHttp.DefaultRequestHeaders.UserAgent.ParseAdd(guide.UserAgent);
        search = WebSearchFactory.Create(searchHttp, settings.Search, settings.TavilyApiKey, settings.CacheDir, log);
        var wikimedia = OutboundProxy.Client(guide.Proxy, TimeSpan.FromSeconds(30));
        wikimedia.DefaultRequestHeaders.UserAgent.ParseAdd(guide.UserAgent);
        commons = new PhotoFinder(wikimedia, guide, settings.CacheDir);
    }

    public bool IsConfigured => search.IsConfigured;

    public Task<List<WebPhoto>> FindAsync(StoryObject obj, string? reference, List<WebPhotoLog>? journal = null) =>
        Once("v4|" + obj.Id, obj, ct => FindBuildingAsync(obj, reference, journal, ct));

    public Task<List<WebPhoto>> FindDetailsAsync(StoryObject obj, IReadOnlyList<KnowledgeSubject> subjects, List<WebPhotoLog>? journal = null)
    {
        if (subjects.Count == 0) return Task.FromResult(new List<WebPhoto>());
        var key = "v4|details|" + obj.Id + "|" + string.Join(';', subjects.Select(s => s.Name));
        return Once(key, obj, ct => FindSubjectsAsync(obj, subjects, journal, ct));
    }

    static readonly string[] DetailTypes = ["icon", "fresco", "икон", "фреск", "роспис", "живопис"];

    public static List<KnowledgeSubject> Details(StoryResult story, string objectName)
    {
        var cards = story.Steps.Where(s => s.Block is "architecture" or "inside" or "people")
            .SelectMany(s => s.Items ?? []).Where(i => i.Photo is null && BlockPhotoRules.IsDetail(i.Title, objectName))
            .Select(i => story.Knowledge?.Subjects.FirstOrDefault(s => InteriorGallery.Names(i.Title, s.Name)) is { } known
                ? new KnowledgeSubject { Name = i.Title, Type = known.Type } : new KnowledgeSubject { Name = i.Title });
        var art = (story.Knowledge?.Subjects ?? []).Where(s => s.Type is "icon" or "fresco" && InteriorGallery.HasOwnWords(s.Name));
        return cards.Concat(art).DistinctBy(s => s.Name).Take(MaxSubjects).ToList();
    }

    Task<List<WebPhoto>> Once(string key, StoryObject obj, Func<CancellationToken, Task<List<WebPhoto>>> find)
    {
        var file = Path.Combine(settings.CacheDir, "webphotos", Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)))[..20].ToLowerInvariant() + ".json");
        if (File.Exists(file) && File.GetLastWriteTimeUtc(file) > DateTime.UtcNow - Keep)
            return Task.FromResult(JsonSerializer.Deserialize<List<WebPhoto>>(File.ReadAllText(file)) ?? []);
        return running.GetOrAdd(key, _ => Task.Run(async () =>
        {
            try
            {
                using var limit = new CancellationTokenSource(Limit);
                var found = await find(limit.Token);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await File.WriteAllTextAsync(file, JsonSerializer.Serialize(found, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
                return found;
            }
            catch (Exception ex) when (ex is ProviderException or HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidOperationException)
            {
                log.LogInformation("Web photos {ObjectId} failed: {Error}", obj.Id, ex is ProviderException p ? $"{p.Code} {p.Message}" : ex.GetType().Name);
                return [];
            }
            finally { running.TryRemove(key, out var _); }
        }));
    }

    async Task<List<WebPhoto>> FindBuildingAsync(StoryObject obj, string? reference, List<WebPhotoLog>? journal, CancellationToken ct)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var self = new KnowledgeSubject { Name = obj.Name, Aliases = obj.Aliases };
        var found = await FromPagesAsync(obj, [$"{obj.Name} {obj.City} фото", $"{obj.Name} {obj.City}"],
            text => StoryChecks.Mentions(text, self) ? obj.Name : null, subjectPages: false, journal, ct);
        var pictures = await DownloadAsync(found, journal, ct);
        if (pictures.Select(p => p.Candidate.Site).Concat(pictures.SelectMany(p => p.Sites)).Distinct().Count() < MinSites)
        {
            foreach (var p in pictures) journal?.Add(new(p.Candidate.Url, "4: снимки только с одного сайта"));
            return [];
        }
        var shown = Spread(pictures, MaxForModel);
        var original = reference is null ? null : await PictureAsync(new Candidate(reference, "", "", "", ""), ct);
        var numbered = shown.Select(p => (p, $" (подпись: {p.Candidate.Caption})")).ToList();
        if (original is not null) numbered.Insert(0, (original, " (проверенное фото объекта)"));
        var verdicts = await AskModelAsync(numbered, ct);
        var result = ChooseBuilding(obj, original is not null, shown, verdicts, journal);

        log.LogInformation("Web photos {ObjectId}: {Pages} candidates, {Shown} compared, {Count} accepted, {Seconds:F1} s",
            obj.Id, found.Count, shown.Count, result.Count, clock.Elapsed.TotalSeconds);
        return result;
    }

    async Task<List<WebPhoto>> FindSubjectsAsync(StoryObject obj, IReadOnlyList<KnowledgeSubject> subjects, List<WebPhotoLog>? journal, CancellationToken ct)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var found = await FromPagesAsync(obj, subjects.Select(s => $"{s.Name} {obj.Name} {obj.City}").ToList(),
            text => subjects.FirstOrDefault(s => InteriorGallery.Names(s.Name, text))?.Name, subjectPages: true, journal, ct);
        var pictures = await DownloadAsync(found, journal, ct);

        var shown = pictures.GroupBy(p => p.Candidate.Subject).SelectMany(g => Spread(g.ToList(), 3).Select((p, i) => (p, i)))
            .OrderBy(x => x.i).Select(x => x.p).Take(MaxDetailPhotos).ToList();
        if (shown.Count == 0) return [];

        var originals = new List<(string Subject, Picture Picture)>();
        foreach (var subject in subjects.Where(s => shown.Any(p => p.Candidate.Subject == s.Name)))
            if (await CommonsPhotoAsync(obj, subject, ct) is { } url && await PictureAsync(new Candidate(url, "", "", "", subject.Name), ct) is { } picture)
                originals.Add((subject.Name, picture));
        var numbered = originals.Select(o => (o.Picture, $" (проверенное фото предмета «{o.Subject}»)"))
            .Concat(shown.Select(p => (p, $" (подпись: {p.Candidate.Caption}; проверь, показано ли на нём «{p.Candidate.Subject}»)"))).ToList();
        var verdicts = await AskModelAsync(numbered, ct);
        var result = ChooseSubjects(subjects, originals.Select(o => o.Subject).ToList(), shown, verdicts, journal);
        log.LogInformation("Web details {ObjectId}: {Subjects} subjects, {Shown} compared, {Count} accepted, {Seconds:F1} s",
            obj.Id, subjects.Count, shown.Count, result.Count, clock.Elapsed.TotalSeconds);
        return result;
    }

    async Task<string?> CommonsPhotoAsync(StoryObject obj, KnowledgeSubject subject, CancellationToken ct)
    {
        PhotoFinder.Limit(12);
        try { return (await commons.ForSubjectAsync(obj, subject, ct))?.Url; }
        catch (Exception ex) when (ex is ProviderException or HttpRequestException or InvalidOperationException) { return null; }
    }

    static List<Picture> Spread(List<Picture> pictures, int max) => pictures
        .GroupBy(p => p.Candidate.Site).SelectMany(g => g.Select((p, i) => (p, i)))
        .OrderBy(x => x.i).Select(x => x.p).Take(max).ToList();

    static List<WebPhoto> ChooseBuilding(StoryObject obj, bool hasOriginal, List<Picture> shown, List<Verdict> verdicts, List<WebPhotoLog>? journal)
    {

        var first = hasOriginal ? 2 : 1;
        var originalGroup = hasOriginal ? verdicts.FirstOrDefault(v => v.N == 1)?.Group : null;
        var groups = verdicts.Where(v => v.N >= first && v.N < first + shown.Count).DistinctBy(v => v.N)
            .GroupBy(v => v.Group).Select(g => new
            {
                Name = g.Key,
                Kind = g.GroupBy(v => v.Kind).OrderByDescending(k => k.Count()).First().Key,
                Photos = g.Select(v => shown[v.N - first]).ToList(),
            }).ToList();
        var building = groups.Where(g => g.Kind == "building" && (!hasOriginal || g.Name == originalGroup)
                                         && g.Photos.SelectMany(p => p.Sites.Append(p.Candidate.Site)).Distinct().Count() >= MinSites)
            .OrderByDescending(g => g.Photos.Count).FirstOrDefault();
        foreach (var g in groups)
            foreach (var p in g.Photos)
                journal?.Add(new(p.Candidate.Url, g == building ? $"в выбранной группе {g.Name}" : g.Kind != "building" ? "3: на фото не здание снаружи"
                    : $"4: группа {g.Name} с одного сайта, не совпала с фото Commons или не самая большая"));
        if (building is null) return [];
        var best = building.Photos.OrderByDescending(p => p.Pixels).First();
        return [new WebPhoto(best.Candidate.Url, best.Candidate.Page, best.Candidate.Site,
            best.Candidate.Caption.Length is >= 8 and <= 140 ? best.Candidate.Caption : obj.Name, "building")];
    }

    static List<WebPhoto> ChooseSubjects(IReadOnlyList<KnowledgeSubject> subjects, List<string> originals, List<Picture> shown,
        List<Verdict> verdicts, List<WebPhotoLog>? journal)
    {
        var byNumber = verdicts.DistinctBy(v => v.N).ToDictionary(v => v.N);
        var accepted = new List<(Picture Picture, string Kind)>();
        for (var i = 0; i < shown.Count; i++)
        {
            var p = shown[i];
            var art = subjects.Any(s => s.Name == p.Candidate.Subject && s.Type is "icon" or "fresco");
            if (byNumber.GetValueOrDefault(originals.Count + i + 1) is not { Match: true } v || art && v.Kind is not ("icon" or "fresco"))
            {
                journal?.Add(new(p.Candidate.Url, "3: на фото не то, что названо"));
                continue;
            }
            var original = originals.IndexOf(p.Candidate.Subject) + 1;

            if (original > 0 && byNumber.GetValueOrDefault(original) is { Kind: "icon" or "fresco" } o && o.Group != v.Group)
            {
                journal?.Add(new(p.Candidate.Url, "4: не совпала с фото предмета из Commons"));
                continue;
            }
            accepted.Add((p, v.Kind is "icon" or "fresco" ? v.Kind : "detail"));
        }
        return accepted.GroupBy(a => a.Picture.Candidate.Subject).Select(g =>
        {
            var (best, kind) = g.OrderByDescending(a => a.Picture.Pixels).First();
            journal?.Add(new(best.Candidate.Url, $"взят: {kind}, «{g.Key}»"));
            return new WebPhoto(best.Candidate.Url, best.Candidate.Page, best.Candidate.Site,
                best.Candidate.Caption.Length is >= 8 and <= 140 ? best.Candidate.Caption : g.Key, kind, g.Key);
        }).ToList();
    }

    public static List<BlockV1> Attach(StoryV1 story, PhotoSubject subject, IReadOnlyList<WebPhoto> photos)
    {
        var changed = new List<BlockV1>();
        foreach (var p in photos.Where(p => !PhotoCheck.NamesOtherBuilding(subject.Names, p.Caption) && !PhotoCheck.NamesOtherObject(subject, p.Caption)))
        {
            if (story.Blocks.SelectMany(ShownBlocks.Photos).Any(x => x.Url == p.Url)) continue;
            var photo = new PhotoV1 { Url = p.Url, Page = p.Page, Caption = p.Caption, Author = p.Site, License = null, Verified = true };
            var cards = story.Blocks.SelectMany(b => b.Items.Select(i => (Block: b, Item: i))).Where(x => x.Item.Photo is null).ToList();
            var card = p.Subject is null ? default : cards.FirstOrDefault(x => x.Item.Title == p.Subject);
            if (card.Item is null && p.Subject is not null) card = cards.FirstOrDefault(x => InteriorGallery.Names(p.Subject, x.Item.Title));
            if (card.Item is not null)
            {
                card.Item.Photo = photo;
                if (!changed.Contains(card.Block)) changed.Add(card.Block);
                continue;
            }
            string[] wanted = p.Kind switch { "building" => ["architecture"], "icon" or "fresco" => [StoryIcons.Block, "gallery", "inside"], _ => [] };
            var block = wanted.Select(id => story.Blocks.FirstOrDefault(b => b.Id == id)).FirstOrDefault(b => b is not null);
            if (block is null || BlockPhotoRules.IsStampOrLogo(photo)) { story.Gallery.Add(photo); continue; }
            block.Photos.Add(photo);
            if (!changed.Contains(block)) changed.Add(block);
        }
        return changed;
    }

    sealed record Verdict(int N, string Kind, string Group, bool Match);

    async Task<List<Verdict>> AskModelAsync(IReadOnlyList<(Picture Picture, string Note)> photos, CancellationToken ct)
    {
        var content = new JsonArray(Part($"""
            Перед тобой пронумерованные фотографии. Для каждой определи по самому изображению:
            kind — "building" (здание или сооружение снаружи), "icon" (икона), "fresco" (фреска или роспись на стене), "other" (всё остальное: внутренние помещения и музейные залы, панорама или вид сверху, где зданий несколько, люди, карта, схема, рисунок, предметы);
            group — буква: у фотографий ОДНОГО И ТОГО ЖЕ здания (с любой стороны и в любое время года), одной и той же иконы или одной и той же фрески — одна буква; у разных — разные. Похожие, но другие здания и иконы — разные буквы. Сомневаешься — разные.
            match — только для фотографий с пометкой «проверь, показано ли…»: true, если на снимке крупно именно это (не общий вид всего здания и не другой предмет); сомневаешься — false.
            Подписи могут врать: решай по изображению. В ответе должна быть каждая фотография.
            Ответь только JSON: {JsonExample}
            """));
        for (var i = 0; i < photos.Count; i++)
        {
            content.Add(Part($"Фото {i + 1}{photos[i].Note}"));
            content.Add(new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + Convert.ToBase64String(photos[i].Picture.Jpeg) } });
        }

        var body = new JsonObject
        {
            ["model"] = settings.FastModel, ["temperature"] = 0, ["max_tokens"] = 1000,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = content }),
            ["response_format"] = new JsonObject { ["type"] = "json_object" },
        };
        if (!string.IsNullOrWhiteSpace(settings.Reasoning)) body["reasoning_effort"] = settings.Reasoning;
        var root = await HttpJson.SendAsync(model, "cloud-llm", () =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"{settings.BaseUrl.TrimEnd('/')}/chat/completions") { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new("Bearer", settings.ApiKey);
            return request;
        }, 45, ct);
        var answer = JsonNode.Parse(CardJson.StripFence(root["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "{}"));
        return (answer?["photos"] as JsonArray ?? [])
            .Select(p => new Verdict(p?["n"]?.GetValue<int>() ?? -1, p?["kind"]?.GetValue<string>() ?? "other", p?["group"]?.GetValue<string>() ?? "",
                p?["match"] is JsonValue m && m.TryGetValue<bool>(out var yes) && yes))
            .Where(v => v.Group.Length > 0).ToList();
    }

    const string JsonExample = """{"photos":[{"n":1,"kind":"building","group":"A","match":false}]}""";

    static JsonObject Part(string text) => new() { ["type"] = "text", ["text"] = text };
}
