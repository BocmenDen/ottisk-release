using System.Text.RegularExpressions;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Story;

public sealed class StoryEnrichment(PhotoFinder photos)
{

    public static double PhotoSearchSeconds { get; set; } = 25;
    public static double PhotoVerifySeconds { get; set; } = 20;
    const double ArticlePhotoSeconds = 10;

    public async Task RunAsync(StoryObject obj, StoryResult r, ObjectKnowledge? k, IReadOnlyList<string> seenFactIds, CancellationToken ct)
    {
        PhotoFinder.Limit(PhotoSearchSeconds);
        if (obj.Location is null && obj.Id.StartsWith("wd:")) obj.Location = await SafeAsync(() => photos.WikidataLocation(obj.Id[3..], ct), r, "координаты Wikidata");
        var tl = obj;

        if (!obj.Id.StartsWith("wd:")) obj = await SafeAsync(() => photos.ResolveWd(obj, ct), r, "элемент Wikidata") ?? obj;
        var coverTask = obj.Id.StartsWith("wd:") ? Cover(obj, r, ct) : Task.CompletedTask;
        var photosTask = k is null ? Task.CompletedTask : SubjectPhotos(obj, r, k, ct);
        var timelineTask = k is null ? Task.CompletedTask : Timeline(tl, r, k, ct);
        if (k is not null) ExtraFacts(r, k, seenFactIds);
        await Task.WhenAll(coverTask, photosTask, timelineTask);
        await BlockPhotos(obj, r, k, ct);

        PhotoFinder.Limit(ArticlePhotoSeconds);
        await ArticlePhotos(obj, r, k, ct);

        PhotoFinder.Limit(PhotoVerifySeconds);
        await VerifyPhotos(obj, r, k, ct);
        PhotoFinder.Limit(0);
    }

    async Task VerifyPhotos(StoryObject obj, StoryResult r, ObjectKnowledge? k, CancellationToken ct)
    {
        var ok = await photos.CheckerAsync(obj, ct);
        var dropped = new List<string>();
        foreach (var st in r.Steps)
        {
            foreach (var m in st.Media.ToList())
                if (!await SafeOk(m)) { st.Media.Remove(m); dropped.Add(m.Caption); }
            foreach (var it in st.Items ?? [])
                if (it.Photo is { } ip && !await SafeOk(ip)) { it.Photo = null; dropped.Add(ip.Caption); }
        }
        foreach (var m in r.Gallery.ToList())
            if (!await SafeOk(m)) { r.Gallery.Remove(m); dropped.Add(m.Caption); }
        if (dropped.Count > 0) r.Warnings.Add($"Фото без доказанной связи с объектом убраны ({dropped.Count}): " + string.Join("; ", dropped.Select(d => TextNorm.Truncate(d, 60))) + ".");

        async Task<bool> SafeOk(StoryMedia m)
        {
            if (BlockPhotoRules.NamesToldSubject(m.Caption, obj.Name, k?.Subjects ?? [])) return true;
            try { return await ok(m); }
            catch (Exception ex) when (ex is not OperationCanceledException) { return false; }
        }
    }

    async Task BlockPhotos(StoryObject obj, StoryResult r, ObjectKnowledge? k, CancellationToken ct)
    {
        var used = r.Steps.SelectMany(s => s.Media).Select(m => m.Url ?? "").Append(r.Cover?.Url ?? "").ToHashSet();
        var objSubject = new KnowledgeSubject { Name = obj.Name, Aliases = obj.Aliases };
        var budget = 14;
        foreach (var st in r.Steps.Where(s => s.Items is { Count: > 0 } && s.Form is "cards" or "tasks" or "glossary"))
            foreach (var it in st.Items!)
            {
                if (budget <= 0) break;
                var ru = st.Form == "tasks" ? it.Title + " " + it.Answer : it.Title + " " + it.Text;
                var subj = k?.Subjects.Where(x => x.Type is not "person" && !StoryChecks.Mentions(x.Name, objSubject)).FirstOrDefault(x => StoryChecks.Mentions(ru, x));
                if (it.PhotoHint.Length == 0 && subj is null && st.Form != "glossary") continue;
                budget--;
                var m = await SafeAsync(() => photos.ForItemAsync(obj, it, subj, used, ct), r, "фото к карточке");
                if (m?.Url is null) continue;
                it.Photo = m; used.Add(m.Url);
            }

        foreach (var st in r.Steps.Where(s => s.Look is { Count: > 0 } && s.Media.Count == 0))
            foreach (var look in st.Look!)
            {
                var m = await SafeAsync(() => photos.ArticleMatchAsync(obj, look, ct), r, "фото шага");
                if (m?.Url is null || used.Contains(m.Url)) continue;
                st.Media.Add(m);
                used.Add(m.Url);
                break;
            }

        var usedFiles = new HashSet<string>();
        foreach (var st in r.Steps)
        {
            if (st.Block is not ("architecture" or "inside")) continue;
            if (st.Media.Count > 0 || (st.Items?.Any(i => i.Photo is not null) ?? false)) continue;
            var inside = st.Block == "inside";
            var files = await SafeAsync(() => photos.ViewFilesAsync(obj, inside, st.Block == "inside", usedFiles, ct), r, "фото блока") ?? [];
            foreach (var (file, label) in files)
            {
                usedFiles.Add(file);
                var m = await SafeAsync(() => photos.CategoryPhotoAsync(file, label, st.Title ?? "", ct), r, "фото блока");
                if (m?.Url is null || used.Contains(m.Url)) continue;
                st.Media.Add(m);
                used.Add(m.Url);
                if (st.Media.Count >= 2) break;
            }
        }
    }

    async Task ArticlePhotos(StoryObject obj, StoryResult r, ObjectKnowledge? k, CancellationToken ct)
    {
        var used = r.Steps.SelectMany(s => s.Media.Concat((s.Items ?? []).Select(i => i.Photo).OfType<StoryMedia>())).Select(m => m.Url).ToHashSet();
        foreach (var it in r.Steps.Where(s => s.Form is "cards" or "glossary").SelectMany(s => s.Items ?? [])
                     .Where(i => i.Photo is null && BlockPhotoRules.IsDetail(i.Title, obj.Name)))
        {
            var m = await SafeAsync(() => photos.ArticlePhotoAsync(obj, it.Title,
                captions => captions.FirstOrDefault(c => InteriorGallery.Names(it.Title, c)), ct), r, "фото статьи");
            if (m?.Url is not null && used.Add(m.Url)) it.Photo = m;
        }
        foreach (var st in r.Steps.Where(s => s.Form is null or "" or "text" && s.Media.Count == 0))
        {
            var m = await SafeAsync(() => photos.ArticlePhotoAsync(obj, st.Title ?? "",
                captions => BlockPhotoRules.ForText(captions, c => c, st.Title ?? "", st.Text, obj.Name, k?.Subjects ?? []), ct), r, "фото шага");
            if (m?.Url is not null && used.Add(m.Url)) st.Media.Add(m);
        }
    }

    async Task Cover(StoryObject obj, StoryResult r, CancellationToken ct) =>
        r.Cover = await SafeAsync(() => photos.CoverAsync(obj, ct), r, "фото объекта") ?? r.Cover;

    async Task SubjectPhotos(StoryObject obj, StoryResult r, ObjectKnowledge k, CancellationToken ct)
    {
        var objSubject = new KnowledgeSubject { Name = obj.Name, Aliases = obj.Aliases };
        var fromAnchors = r.Steps.SelectMany(st => st.Anchors ?? []).Distinct()
            .Where(a => !StoryChecks.Mentions(a, objSubject))
            .Select(a => k.Subjects.FirstOrDefault(s => StoryChecks.Mentions(a, s) || StoryChecks.Mentions(s.Name, new KnowledgeSubject { Name = a })) ?? new KnowledgeSubject { Name = a, Type = "other" })
            .Where(s => s.Type is not "person");
        var mentioned = k.Subjects.Where(s => s.Type is not "person" and not "building")
            .Select(s => (S: s, N: StoryChecks.Mentions(r.Steps, s))).Where(x => x.N > 0)
            .OrderByDescending(x => x.N).Select(x => x.S);
        var candidates = fromAnchors.Concat(mentioned).DistinctBy(s => s.Name).Take(6).ToList();

        var found = new List<(KnowledgeSubject S, StoryMedia? M)>();
        foreach (var s in candidates) found.Add((s, await SafeAsync(() => photos.ForSubjectAsync(obj, s, ct), r, "фото предмета")));
        foreach (var (s, m) in found)
        {
            if (m is null || r.Steps.Any(st => st.Media.Any(x => x.Url == m.Url))) continue;
            var step = r.Steps.FirstOrDefault(st => (st.Anchors ?? []).Any(a => StoryChecks.Mentions(a, s) || a == s.Name))
                       ?? r.Steps.FirstOrDefault(st => StoryChecks.Sentences(st.Text).Any(x => StoryChecks.Mentions(x, s)));
            if (step is not null) step.Media.Add(m); else r.Gallery.Add(m);
        }
    }

    async Task Timeline(StoryObject obj, StoryResult r, ObjectKnowledge k, CancellationToken ct)
    {
        var events = k.Events.Where(e => e.Text.Length > 0 && e.SourceIds.Count > 0).OrderBy(e => e.Year is > 0 ? e.Year : int.MaxValue).ToList();
        r.Timeline = events.Where(e => e.SourceIds.Count > 0).Select(e => new StoryTimelineItem { Date = e.Date, Text = e.Text, Certainty = e.Certainty, SourceIds = MapIds(e.SourceIds, k, r) }).ToList();
        if (obj.Location is null) return;
        var refObj = obj.ToRef();
        var old = await SafeAsync(() => photos.OldPhotosAsync(refObj, ct), r, "PastVu") ?? [];
        var years = events.Select((e, i) => (I: i, Y: e.Year is > 0 ? e.Year : null)).Where(x => x.Y is not null).ToList();
        foreach (var ph in old.Where(p => p.YearFrom is not null))
        {
            var media = new StoryMedia { Subject = obj.Name, Url = ph.Url, PageUrl = ph.PageUrl, Caption = ph.Caption, Source = ph.Attribution ?? "PastVu", Match = "probable" };

            var stage = years.Where(x => x.Y <= ph.YearFrom).OrderByDescending(x => x.Y).FirstOrDefault();
            if (stage.Y is not null && r.Timeline[stage.I].OldPhoto is null) r.Timeline[stage.I].OldPhoto = media;
            else if (r.Gallery.Count < 6) r.Gallery.Add(media);
        }
    }

    static void ExtraFacts(StoryResult r, ObjectKnowledge k, IReadOnlyList<string> seen)
    {
        var sentences = r.Steps.SelectMany(s => StoryChecks.Sentences(StoryChecks.StripCites(s.Text))).ToList();
        bool InText(string fact)
        {
            var nums = Regex.Matches(fact, @"\d{3,4}").Select(m => m.Value).ToList();
            return sentences.Any(s => FastText.Jaccard(s, fact) >= 0.25 || (nums.Count > 0 && nums.All(s.Contains) && FastText.Jaccard(s, fact) >= 0.12));
        }
        r.ExtraFacts = k.Facts.Where(f => f.SourceIds.Count > 0 && f.Certainty != "tradition" && !seen.Contains(f.Id) && !InText(f.Text))
            .OrderBy(f => f.Certainty == "fact" ? 0 : 1).Take(3)
            .Select(f => new KnowledgeFact { Id = f.Id, Text = f.Text, Certainty = f.Certainty, SourceIds = MapIds(f.SourceIds, k, r) }).ToList();
    }

    static List<int> MapIds(IEnumerable<int> ids, ObjectKnowledge k, StoryResult r)
    {
        var result = new List<int>();
        lock (r.Fragments)
            foreach (var i in ids)
            {
                if (i < 1 || i > k.SourceUrls.Count) continue;
                var url = k.SourceUrls[i - 1];
                var n = r.Fragments.FirstOrDefault(f => f.Url == url)?.N;
                if (n is null && k.Sources.FirstOrDefault(f => f.Url == url) is { } src)
                {
                    n = r.Fragments.Count == 0 ? 1 : r.Fragments.Max(f => f.N) + 1;
                    r.Fragments.Add(src with { N = n.Value });
                }
                if (n is int v && !result.Contains(v)) result.Add(v);
            }
        return result;
    }

    static async Task<T?> SafeAsync<T>(Func<Task<T>> f, StoryResult r, string what)
    {
        try { return await f(); }
        catch (Exception ex) when (ex is ProviderException or HttpRequestException or TaskCanceledException or InvalidOperationException or NullReferenceException)
        {
            r.Warnings.Add($"Обогащение ({what}) не удалось: {(ex as ProviderException)?.Code ?? ex.GetType().Name}.");
            return default;
        }
    }
}
