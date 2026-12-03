using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Story;

public delegate Task StoryEmit(string type, IReadOnlyDictionary<string, object?> fields);

public sealed record StoryBuildCall(StoryObject Object, StoryProfile Profile, Func<string, Task>? OnStage, Func<StoryResult, Task>? OnChecked, Func<StoryResult, Task>? OnBlocks, CancellationToken Ct);

public static class StoryProgress
{
    public static readonly string[] Stages = ["search", "read", "write", "check", "photos", "map"];

    public static int Percent(string stage) => stage switch
    {
        "search" => 5, "read" => 20, "write" => 30, "check" => 65, "photos" => 75, "map" => 88, _ => 0,
    };

    public const int WriteMax = 60;

    public static int Cap(string stage) => stage switch
    {
        "search" => 17, "read" => 28, "write" => WriteMax, "check" => 73, "photos" => 86, _ => 0,
    };

    public static int Step(string stage) => stage == "write" ? 3 : 1;

    public static string Text(string stage, string language) => (stage, language == "en") switch
    {
        ("search", false) => "Ищу источники", ("search", true) => "Searching for sources",
        ("read", false) => "Читаю источники", ("read", true) => "Reading the sources",
        ("write", false) => "Пишу рассказ", ("write", true) => "Writing the story",
        ("check", false) => "Проверяю факты", ("check", true) => "Checking the facts",
        ("photos", false) => "Подбираю фото", ("photos", true) => "Picking photos",
        ("map", false) => "Ищу, куда пойти дальше", ("map", true) => "Finding where to go next",
        _ => stage,
    };
}

public sealed class StoryEngine
{
    readonly StorySettings o;
    readonly IObjectCatalog catalog;
    readonly HttpClient http;
    readonly GuideOptions guide;
    readonly ILogger<StoryEngine> log;
    readonly SemaphoreSlim gate;
    readonly Lazy<StoryService> service;
    readonly StoryOptions storyOptions;
    readonly Func<StoryBuildCall, Task<StoryResult>>? builder;
    readonly PlaceDescriber? describer;
    readonly PlacePhotos? photos;
    readonly PlaceAbout? about;
    readonly WebPhotos? web;
    readonly FocusFinder? focus;

    const double FocusWaitSeconds = 15;

    const double WebPhotoWaitSeconds = 30;

    const double StoryTargetSeconds = 60, MinWaitSeconds = 3;
    readonly PhotoDuplicates? duplicates;
    readonly PhotoCheck? check;
    readonly IEnumerable<IHistoricalImageProvider>? historicImages;
    const double OldPhotoSeconds = 12;

    const double PhotoCompareSeconds = 6;

    public StoryEngine(StorySettings options, GuideOptions storyGuide, IObjectCatalog catalog, ILogger<StoryEngine> log,
        Func<StoryBuildCall, Task<StoryResult>>? builder = null, PlaceDescriber? describer = null, PlacePhotos? photos = null, PhotoDuplicates? duplicates = null,
        IEnumerable<IHistoricalImageProvider>? historicImages = null, PhotoCheck? check = null, PlaceAbout? about = null, WebPhotos? web = null, FocusFinder? focus = null)
    {
        this.focus = focus; this.web = web; this.about = about; this.check = check; this.historicImages = historicImages; this.duplicates = duplicates; this.builder = builder; this.describer = describer; this.photos = photos;
        o = options; this.catalog = catalog; this.log = log; guide = storyGuide;
        gate = new SemaphoreSlim(Math.Max(1, o.MaxConcurrent));

        http = NovguGuide.Guide.Providers.OutboundProxy.Client(guide.Proxy, TimeSpan.FromSeconds(180));
        http.DefaultRequestHeaders.UserAgent.ParseAdd(guide.UserAgent);
        storyOptions = new StoryOptions
        {
            GeminiApiKey = o.ApiKey, TavilyApiKey = o.TavilyApiKey, Search = o.Search, BaseUrl = o.BaseUrl, Model = o.Model, FastModel = o.FastModel,
            NarratorReasoning = o.Reasoning, QueryReasoning = o.Reasoning, KnowledgeReasoning = o.Reasoning,
            CacheDir = o.CacheDir, Routes = true,
        };
        StoryLlm.MinIntervalSeconds = o.MinIntervalSeconds;
        PhotoFinder.WikimediaIntervalSeconds = o.WikimediaIntervalSeconds;
        StoryEnrichment.PhotoSearchSeconds = o.PhotoSearchSeconds;
        StoryEnrichment.PhotoVerifySeconds = o.PhotoVerifySeconds;

        if (focus is { IsConfigured: true }) storyOptions.Visual = new VisualPool(http, guide, o, log);
        service = new(() => new StoryService(http, guide, storyOptions));
    }

    public bool IsConfigured => o.IsConfigured;
    public bool SearchConfigured => !string.IsNullOrWhiteSpace(o.TavilyApiKey);

    public async Task<StoryV1> BuildAsync(StoryRequestV1 req, StoryEmit? emit, CancellationToken ct)
    {
        var profile = Profile.From(req.Profile);
        var id = req.ObjectId?.Trim() ?? "";
        if (id.Length == 0) throw new GuideValidationException("Нужен objectId.", new Dictionary<string, string[]> { ["objectId"] = ["Обязательное поле."] });
        if (!o.IsConfigured) throw ProviderException.NotConfigured("story-llm", "Модель рассказа не настроена (Guide:Story:ApiKey).");

        var lastPercent = -1;
        string? stageNow = null;
        CancellationTokenSource? pulse = null;
        using var progressGate = new SemaphoreSlim(1, 1);
        async Task Progress(string stage, int percent)
        {
            if (emit is null) return;
            await progressGate.WaitAsync(CancellationToken.None);
            try
            {
                if (percent <= lastPercent) return;
                lastPercent = percent;
                await emit("progress", new Dictionary<string, object?> { ["stage"] = stage, ["percent"] = percent, ["text"] = StoryProgress.Text(stage, profile.Language) });
            }
            finally { progressGate.Release(); }
        }
        async Task Stage(string stage)
        {
            stageNow = stage;
            pulse?.Cancel();
            await Progress(stage, StoryProgress.Percent(stage));
            var cap = StoryProgress.Cap(stage);
            if (cap <= StoryProgress.Percent(stage) || emit is null) return;
            pulse = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var token = pulse.Token;
            var step = StoryProgress.Step(stage);

            var every = TimeSpan.FromSeconds(stage == "write" ? o.PulseSeconds : o.PulseSeconds / 2);
            _ = Task.Run(async () =>
            {
                try
                {
                    for (var p = StoryProgress.Percent(stage) + step; p <= cap && !token.IsCancellationRequested; p += step)
                    {
                        await Task.Delay(every, token);
                        if (stageNow == stage) await Progress(stage, p);
                    }
                }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or InvalidOperationException) { }
            }, CancellationToken.None);
        }

        await Progress("search", 2);
        var obj = await ResolveAsync(id, ct);
        var translator = profile.Language == "en" ? new StoryTranslator(new StoryLlm(http, storyOptions), o.FastModel, o.Reasoning, profile.Style) : null;

        var qid = obj.Id.StartsWith("wd:") ? obj.Id[3..] : null;
        var quick = describer is null ? (Essence: (string?)null, Cover: (PhotoV1?)null)
            : await describer.QuickAsync(qid, obj.WikipediaTitle, profile.Language, o.QuickSeconds, ct);

        var subject = new PhotoSubject([obj.Name, .. obj.Aliases], obj.Location, check is null || builder is not null ? null : await NeighboursAsync(id, obj, ct));
        if (check is not null && quick.Cover is not null)
            quick = (quick.Essence, await check.RemoveForeignAsync(subject, quick.Cover, [], ct));
        if (quick.Cover is not null) NameMuseum(quick.Cover, obj, profile.Language);
        if (emit is not null)
        {

            var head = new StoryObjectV1 { Id = id, Name = obj.Name, Type = V1Map.TypeLabel(obj.Type, obj.Name), Address = obj.Hint, Lat = obj.Location?.Latitude, Lon = obj.Location?.Longitude };
            if (translator is not null) await translator.ObjectAsync(head, ct);
            await emit("object", new Dictionary<string, object?> { ["object"] = head, ["essence"] = quick.Essence, ["cover"] = quick.Cover });
        }

        var gallery = qid is not null && builder is null && profile.Interests.Contains(Interest.Art)
            ? GalleryAsync(qid, obj.Name, profile.Language, ct) : Task.FromResult(new List<GalleryPhoto>());

        var oldPhotos = builder is null && historicImages is not null && obj.Location is not null
            ? OldPhotosAsync(obj, ct) : Task.FromResult(new List<ImageAsset>());

        var webPhotos = builder is null && web is { IsConfigured: true } ? web.FindAsync(obj, quick.Cover?.Url) : Task.FromResult(new List<WebPhoto>());
        var seenObjects = (req.Seen?.ObjectIds ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Take(InputLimits.MaxViewedObjects).ToHashSet();

        Task<List<WebPhoto>>? webDetails = null;
        void SearchDetails(StoryResult r)
        {
            if (webDetails is null && builder is null && web is { IsConfigured: true } && r.Knowledge is not null)
                webDetails = web.FindDetailsAsync(obj, WebPhotos.Details(r, obj.Name));
        }

        var sent = new Dictionary<string, string>();
        var shown = new ShownBlocks();
        async Task SendBlocks(StoryResult partial, CancellationToken token)
        {
            SearchDetails(partial);
            subject.Told = partial.Knowledge?.Subjects ?? subject.Told;
            var blocks = partial.Steps.Select(s => V1Map.Block(s, profile)).ToList();
            if (translator is not null) await translator.BlocksAsync(blocks, token);

            InteriorGallery.Attach(blocks, await gallery, profile.Language, partial.VisualBlocks);
            var ownPhotos = (await gallery).Select(p => p.Url).ToHashSet();
            BlockPhotoRules.Clean(blocks);

            foreach (var b in blocks.Where(b => partial.VisualBlocks.Contains(b.Id))) { b.Photos = []; b.Look = []; foreach (var i in b.Items.Where(i => i.Photo is { } own && !ownPhotos.Contains(own.Url))) i.Photo = null; }
            BlockPhotoRules.DropGeneral(blocks, obj.Name, shown.Contains);
            V1Map.HistoryLast(blocks);
            if (check is not null) await check.RemoveForeignAsync(subject, null, blocks, token, shown.Contains);

            if (duplicates is not null)
                await duplicates.RemoveAsync(new StoryV1 { Cover = quick.Cover, Blocks = blocks }, PhotoCompareSeconds, token, shown.Contains);
            for (var place = 0; place < blocks.Count; place++)
            {
                var b = shown.Next(blocks[place], place);
                var json = System.Text.Json.JsonSerializer.Serialize(b, GuideJson.Options);
                if (sent.TryGetValue(b.Id, out var was) && was == json) continue;
                sent[b.Id] = json;
                await emit!("block", new Dictionary<string, object?> { ["block"] = b });
            }
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(30, o.TimeoutSeconds)));
        await gate.WaitAsync(timeout.Token);
        try
        {
            var sw = Stopwatch.StartNew();
            TimeSpan Wait(double max) => TimeSpan.FromSeconds(Math.Clamp(StoryTargetSeconds - sw.Elapsed.TotalSeconds, MinWaitSeconds, max));
            Func<StoryResult, Task>? onBlocks = emit is null ? null : partial => SendBlocks(partial, timeout.Token);
            Func<string, Task>? onStage = emit is null ? null : Stage;
            StoryResult r;
            var storyProfile = profile.ToStory(req.Seen?.FactIds);
            try
            {
                r = builder is not null
                    ? await builder(new StoryBuildCall(obj, storyProfile, onStage, onBlocks, onBlocks, timeout.Token))
                    : await service.Value.BuildAsync(obj, storyProfile, "blocks", "api", timeout.Token, onBlocks: onBlocks, onStage: onStage, onChecked: onBlocks);
            }
            finally { pulse?.Cancel(); stageNow = null; }

            log.LogInformation("Story {ObjectId}: {Blocks} blocks, {Seconds:F1} s, llm calls {Calls}", id, r.Steps.Count, sw.Elapsed.TotalSeconds, r.LlmCalls);
            foreach (var w in r.Warnings) log.LogInformation("Story {ObjectId} note: {Warning}", id, Regex.Replace(w, @"-?\d{1,3}\.\d{3,}", "…"));
            if (r.Steps.Count == 0 && r.Warnings.Any(w => w.StartsWith("Рассказчик недоступен")))
                throw ProviderException.Unavailable("story-llm", "Модель рассказа сейчас недоступна. Повторите позже.");

            if (r.Steps.Count == 0 && r.Warnings.Any(w => w.StartsWith("Не нашлось источников", StringComparison.Ordinal)))
            {
                var little = await SparseStory.BuildAsync(catalog, photos, id, obj, profile.Language, quick.Essence, quick.Cover, seenObjects, timeout.Token);
                if (little.Map is { } nearby) about?.Fill(nearby.Points.Select(p => p.Place), catalog, profile.Language);
                if (profile.Interests.Contains(Interest.Art))
                    little.Blocks.Add(new BlockV1
                    {
                        Id = StoryIcons.Block, Form = "text", ForYou = NovguGuide.Guide.Api.Profile.InterestLabel(Interest.Art, profile.Language),
                        Title = ProfileLabels.Get("iconsFrescoes", profile.Language), Text = profile.Language == "en" ? "The sources say nothing about the icons of this place." : StoryIcons.Silence,
                    });
                InteriorGallery.Attach(little.Blocks, await gallery, profile.Language);
                WebPhotos.Attach(little, subject, await ReadyAsync(webPhotos, Wait(WebPhotoWaitSeconds), timeout.Token));
                PhotoDuplicates.FillGallery(little);
                if (emit is not null)
                {
                    foreach (var block in little.Blocks) await emit("block", new Dictionary<string, object?> { ["block"] = block });
                    if (little.Map is not null) await emit("map", new Dictionary<string, object?> { ["map"] = little.Map });
                    await emit("done", new Dictionary<string, object?> { ["story"] = little });
                }
                return little;
            }
            var story = V1Map.Story(r, obj, id, profile.Language, profile, seenObjects);

            if (story.Essence is null && quick.Essence is not null) story.Essence = quick.Essence;

            if (quick.Cover is not null && (emit is not null || story.Cover is null)) story.Cover = quick.Cover;
            else if (story.Cover is not null) NameMuseum(story.Cover, obj, profile.Language);

            if (photos is not null && story.Map is { } m)
                await photos.FillPlacesAsync(m.Points.Select(p => p.Place), catalog, PlacePhotos.WaitSeconds, timeout.Token);
            if (story.Map is { } map) about?.Fill(map.Points.Select(p => p.Place), catalog, profile.Language);
            if (translator is not null) await translator.StoryAsync(story, timeout.Token);
            InteriorGallery.Attach(story.Blocks, await gallery, profile.Language, r.VisualBlocks);
            subject.Told = r.Knowledge?.Subjects ?? subject.Told;
            if (check is not null)
            {
                story.Cover = await check.RemoveForeignAsync(subject, story.Cover, story.Blocks, timeout.Token, shown.Contains);

                var rest = new BlockV1 { Photos = story.Gallery };
                await check.RemoveForeignAsync(subject, null, [rest], timeout.Token);
                story.Gallery = rest.Photos;
            }

            var found = story.Gallery.Concat(story.Blocks.SelectMany(b => b.Extras).SelectMany(e => e.Items ?? []).Select(i => i.Photo))
                .Concat((await oldPhotos).Where(a => a.Url is not null).Select(PhotoTimeline.Photo)).ToList();
            story.Gallery.AddRange(BlockPhotoRules.Clean(story.Blocks));
            BlockPhotoRules.FillCards(story.Blocks, found, obj.Name);
            BlockPhotoRules.FillText(story.Blocks, found, obj.Name, r.Knowledge?.Subjects ?? []);
            shown.Apply(story);
            var timelineBlock = PhotoTimeline.Attach(story, await oldPhotos, profile.Language);
            SearchDetails(r);
            var fromSites = await Task.WhenAll(ReadyAsync(webPhotos, Wait(WebPhotoWaitSeconds), timeout.Token),
                ReadyAsync(webDetails ?? Task.FromResult(new List<WebPhoto>()), Wait(WebPhotoWaitSeconds), timeout.Token));
            var fromWeb = WebPhotos.Attach(story, subject, fromSites.SelectMany(x => x).ToList());

            story.Gallery.AddRange(BlockPhotoRules.DropGeneral(story.Blocks, obj.Name, shown.Contains));
            V1Map.HistoryLast(story.Blocks);
            if (duplicates is not null) await duplicates.RemoveAsync(story, PhotoCompareSeconds, timeout.Token, shown.Contains);
            PhotoDuplicates.FillGallery(story);

            var framed = new List<BlockV1>();
            if (focus is { IsConfigured: true } && builder is null)
            {
                var wait = Wait(FocusWaitSeconds);
                var others = new StoryV1 { Cover = story.Cover, Blocks = story.Blocks.Where(b => !r.VisualBlocks.Contains(b.Id)).ToList() };
                var marking = focus.ApplyAsync(others, obj.Name, wait, timeout.Token);
                var visual = await StoryVisualPhotos.ApplyAsync(story, r, focus, obj.Name, (await gallery).Select(p => p.Url).ToHashSet(), wait, timeout.Token);
                if (check is not null) await check.RemoveForeignAsync(subject, null, visual, timeout.Token, shown.Contains);
                visual.ForEach(StoryVisualPhotos.Relook);
                framed = [.. visual, .. await marking];
            }
            if (emit is not null)
            {
                var updated = fromWeb.Concat(timelineBlock is null ? [] : [timelineBlock]).Concat(framed).Distinct().Where(story.Blocks.Contains);
                foreach (var block in updated) await emit("block", new Dictionary<string, object?> { ["block"] = block });
                if (story.Map is not null) await emit("map", new Dictionary<string, object?> { ["map"] = story.Map });
                await emit("done", new Dictionary<string, object?> { ["story"] = story });
            }
            return story;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new GuideException(504, "timeout", $"Рассказ не уложился в {o.TimeoutSeconds} с.");
        }
        finally { gate.Release(); }
    }

    static void NameMuseum(PhotoV1 cover, StoryObject obj, string language)
    {
        if (obj.Type != StoryObjectType.Museum || obj.Id.StartsWith("osm:relation/") || !obj.Name.Contains("музей", StringComparison.OrdinalIgnoreCase)) return;
        cover.Caption = language == "en" ? $"The building that houses {PlaceNames.En(obj.Id, obj.Name)}" : $"Здание, в котором размещается {char.ToLowerInvariant(obj.Name[0])}{obj.Name[1..]}";
    }

    async Task<List<string>> NeighboursAsync(string id, StoryObject obj, CancellationToken ct)
    {
        if (obj.Location is not { } at) return [];
        try
        {
            var (items, _) = await catalog.BoxAsync(at, 800, 200, TimeSpan.FromSeconds(2), ct);
            var self = new KnowledgeSubject { Name = obj.Name, Aliases = obj.Aliases };
            return items.Where(i => i.Object.Id != id && !StoryChecks.Mentions(i.Object.Name, self) && !StoryChecks.Mentions(obj.Name, new KnowledgeSubject { Name = i.Object.Name })
                                    && (i.Complex is null || !StoryChecks.Mentions(i.Complex, self)))
                .Select(i => i.Object.Name).ToList();
        }
        catch (ProviderException) { return []; }
    }

    static async Task<List<WebPhoto>> ReadyAsync(Task<List<WebPhoto>> search, TimeSpan wait, CancellationToken ct)
    {
        try { return await search.WaitAsync(wait, ct); }
        catch (TimeoutException) { return []; }
    }

    async Task<List<GalleryPhoto>> GalleryAsync(string qid, string name, string language, CancellationToken ct)
    {
        try
        {
            var cache = string.IsNullOrWhiteSpace(o.CacheDir) ? null : o.CacheDir;
            var found = await new PhotoFinder(http, guide, cache).InteriorGalleryAsync(qid, name, language, ct);
            log.LogInformation("Story gallery {Qid}: {Count} photos", qid, found.Count);
            return found;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning("Story gallery failed: {Error}", ex.GetType().Name);
            return [];
        }
    }

    async Task<List<ImageAsset>> OldPhotosAsync(StoryObject obj, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(OldPhotoSeconds));
        try { return await PhotoTimeline.FindAsync(historicImages!, obj.ToRef(), limit.Token); }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning("Old photos failed: {Error}", ex.GetType().Name); return []; }
    }

    public async Task<StoryObject> ResolveAsync(string id, CancellationToken ct)
    {

        if (Regex.IsMatch(id, @"^(osm:(node|way|relation)/\d{1,15}|demo:[a-z0-9-]{1,40})$"))
        {
            var item = await catalog.FindAsync(id, ct) ?? throw NotFound();
            var x = item.Object;
            var wd = x.SourceRefs.FirstOrDefault(r => Regex.IsMatch(r, @"^wikidata:Q\d+$"))?["wikidata:".Length..];
            var wp = x.SourceRefs.FirstOrDefault(r => r.StartsWith("wikipedia:ru:"))?["wikipedia:ru:".Length..];
            return new StoryObject
            {

                Id = wd is not null ? "wd:" + wd : id, Name = x.Name, Aliases = [.. x.Aliases], Type = TypeOf(x.Categories, x.Name),
                City = o.City, WikipediaTitle = wp, Location = x.Location, Hint = x.Address, Place = item.Complex ?? await HostAsync(x, ct),
            };
        }
        var m = Regex.Match(id, @"^wd:(Q\d{1,12})$");
        if (!m.Success) throw NotFound();
        var qid = m.Groups[1].Value;
        JsonNode? root;
        using (var wt = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            wt.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, guide.Sources.TimeoutSeconds)));
            try
            {
                using var resp = await http.GetAsync($"https://www.wikidata.org/w/api.php?action=wbgetentities&ids={qid}&props=labels|aliases|descriptions|sitelinks|claims&sitefilter=ruwiki&languages=ru&format=json", wt.Token);
                if (!resp.IsSuccessStatusCode) throw ProviderException.Unavailable("wikidata", $"Wikidata ответила {(int)resp.StatusCode}.");
                root = JsonNode.Parse(await resp.Content.ReadAsStringAsync(wt.Token));
            }
            catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
            {
                throw ProviderException.Unavailable("wikidata", "Wikidata недоступна.", ex);
            }
        }
        var e = root?["entities"]?[qid];
        var name = e?["labels"]?["ru"]?["value"]?.GetValue<string>();
        if (e is null || e["missing"] is not null || string.IsNullOrWhiteSpace(name)) throw NotFound();
        var desc = e["descriptions"]?["ru"]?["value"]?.GetValue<string>() ?? "";
        var coord = e["claims"]?["P625"]?[0]?["mainsnak"]?["datavalue"]?["value"];
        return new StoryObject
        {
            Id = id, Name = name,
            Aliases = (e["aliases"]?["ru"] as JsonArray ?? []).Select(a => a?["value"]?.GetValue<string>()).OfType<string>().Take(5).ToList(),
            Type = TypeOf([], name + " " + desc), City = o.City,
            WikipediaTitle = e["sitelinks"]?["ruwiki"]?["title"]?.GetValue<string>(),
            Location = coord is null ? null : new GeoPoint(coord["latitude"]!.GetValue<double>(), coord["longitude"]!.GetValue<double>()),
        };
    }

    async Task<string?> HostAsync(ObjectRef x, CancellationToken ct)
    {
        if (x.Location is not { } at) return null;
        try
        {
            var (items, _) = await catalog.BoxAsync(at, 600, 200, TimeSpan.FromSeconds(3), ct);
            return items.Where(i => i.Object.Id != x.Id && i.Object.KindHint is "monastery" or "fortress" && i.Object.Location is not null)
                .OrderBy(i => Geo.DistanceMeters(at, i.Object.Location!)).FirstOrDefault()?.Object.Name;
        }
        catch (ProviderException) { return null; }
    }

    static GuideException NotFound() => new(404, "object_not_found", "Объект не найден.");

    public static StoryObjectType TypeOf(IReadOnlyList<ObjectCategory> categories, string text)
    {
        var t = text.ToLowerInvariant();
        if (Regex.IsMatch(t, "монастыр|лавра|пустынь")) return StoryObjectType.Monastery;
        if (Regex.IsMatch(t, "кремл|крепост|детинец|острог")) return StoryObjectType.Fortress;
        if (Regex.IsMatch(t, "собор|церк|храм|часовн|колокольн")) return StoryObjectType.Church;
        if (Regex.IsMatch(t, "музей|галере")) return StoryObjectType.Museum;
        if (Regex.IsMatch(t, "памятник|монумент|обелиск|бюст|стела|мемориал")) return StoryObjectType.Monument;
        if (Regex.IsMatch(t, "городищ|раскоп|курган|археолог")) return StoryObjectType.Archaeology;
        return categories.FirstOrDefault(c => c != ObjectCategory.Other) switch
        {
            ObjectCategory.Temple => StoryObjectType.Church,
            ObjectCategory.Museum => StoryObjectType.Museum,
            ObjectCategory.Monument => StoryObjectType.Monument,
            ObjectCategory.Archaeology => StoryObjectType.Archaeology,
            ObjectCategory.HistoricBuilding or ObjectCategory.Architecture => StoryObjectType.Civil,
            _ => StoryObjectType.Minor,
        };
    }
}
