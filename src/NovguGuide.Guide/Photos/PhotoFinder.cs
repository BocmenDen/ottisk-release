using System.Text.RegularExpressions;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Photos;

public sealed partial class PhotoFinder(HttpClient http, GuideOptions guide, string? cacheDir = null)
{
    readonly PastVuImages pastvu = new(http, guide);

    public Task<IReadOnlyList<ImageAsset>> OldPhotosAsync(ObjectRef place, CancellationToken ct) => pastvu.FindAsync(place, null, null, 12, ct);

    public async Task<StoryObject?> ResolveWd(StoryObject obj, CancellationToken ct)
    {
        if (obj.Location is not { } loc) return null;
        var objSubject = new KnowledgeSubject { Name = obj.Name, Aliases = obj.Aliases };
        var search = await Wm("wikidata", $"{WdApi}?action=query&list=search&srlimit=5&format=json&formatversion=2&srsearch={HttpJson.Q(obj.Name + " haswbstatement:P625")}", ct);
        foreach (var hit in search["query"]?["search"]?.AsArray() ?? [])
        {
            var qid = hit?["title"]?.GetValue<string>();
            if (qid is null) continue;
            var e = (await Wm("wikidata", $"{WdApi}?action=wbgetentities&ids={qid}&props=labels|claims&languages=ru&format=json", ct))["entities"]?[qid];
            var label = e?["labels"]?["ru"]?["value"]?.GetValue<string>() ?? "";
            if (label.Length == 0 || !(StoryChecks.Mentions(label, objSubject) || StoryChecks.Mentions(obj.Name, new KnowledgeSubject { Name = label }))) continue;
            var c = e?["claims"]?["P625"]?[0]?["mainsnak"]?["datavalue"]?["value"];
            if (c is null || Km(loc.Latitude, loc.Longitude, c["latitude"]!.GetValue<double>(), c["longitude"]!.GetValue<double>()) > 0.2) continue;
            return new StoryObject { Id = "wd:" + qid, Name = obj.Name, Aliases = obj.Aliases, Type = obj.Type, City = obj.City, WikipediaTitle = obj.WikipediaTitle, Location = obj.Location, Hint = obj.Hint };
        }
        return null;
    }

    public async Task<StoryMedia?> CoverAsync(StoryObject obj, CancellationToken ct)
    {
        var qid = obj.Id[3..];
        var ent = await Wm("wikidata", $"{WdApi}?action=wbgetentities&ids={qid}&props=claims&format=json", ct);
        var p18 = ent?["entities"]?[qid]?["claims"]?["P18"]?[0]?["mainsnak"]?["datavalue"]?["value"]?.GetValue<string>();
        if (p18 is null) return null;
        var info = await CommonsInfo("File:" + p18, ct);
        if (info is null) return null;
        return new StoryMedia { Subject = obj.Name, Url = info.Url, PageUrl = info.Page, Caption = obj.Name, Source = "Wikidata P18 / Wikimedia Commons", Match = "verified", License = info.License };
    }

    public async Task<StoryMedia?> ArticlePhotoAsync(StoryObject obj, string subject, Func<IReadOnlyList<string>, string?> pick, CancellationToken ct)
    {
        var images = await ArticleImages(obj, ct);
        if (pick(images.Select(i => i.Caption).ToList()) is not { } caption) return null;
        var info = await CommonsInfo("File:" + images.First(i => i.Caption == caption).File, ct);
        return info?.Url is null ? null : new StoryMedia { Subject = subject, Url = info.Url, PageUrl = info.Page, Caption = caption, Source = "иллюстрация статьи Википедии об объекте", Match = "verified", License = info.License };
    }

    public async Task<StoryMedia?> ArticleMatchAsync(StoryObject obj, string look, CancellationToken ct)
    {
        var hit = (await ArticleImages(obj, ct)).FirstOrDefault(a => InteriorGallery.Names(look, a.Caption));
        if (hit.File is null) return null;
        var info = await CommonsInfo("File:" + hit.File, ct);
        return info?.Url is null ? null : new StoryMedia { Subject = look, Url = info.Url, PageUrl = info.Page, Caption = hit.Caption, Source = "иллюстрация статьи Википедии об объекте", Match = "verified", License = info.License };
    }

    static readonly Regex InteriorRx = new(@"interior|innen|inside|интерьер|внутр|iconostas|иконостас|fresco|фреск|mural|роспис|altar|алтар|nave", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex OldRx = new(@"стар|old|histor|\b1[89]\d\d\b|plan|план|map|карт|drawing|рисун|scheme|схем|\.svg", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex ExteriorRx = new(@"facade|фасад|exterior|apse|апсид|portal|портал|west|south|north|east|запад|южн|северн|восточн|dome|купол|drum|барабан|wall|стен", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task<List<(string File, string Label)>> ViewFilesAsync(StoryObject obj, bool inside, bool insideOnly, IReadOnlySet<string> usedFiles, CancellationToken ct)
    {
        var catAll = await CategoryFiles(obj, ct);
        var rx = inside ? InteriorRx : ExteriorRx;
        bool Ok((string File, string Label) f) => !f.File.StartsWith('#') && !usedFiles.Contains(f.File) && !Foreign(obj, f.File, f.Label, catAll);
        var files = catAll.Where(f => Ok(f) && rx.IsMatch(f.File + " " + f.Label)).Take(4).ToList();
        if (files.Count == 0 && !insideOnly)
            files = catAll.Where(f => Ok(f) && f.Label.Length == 0 && !OldRx.IsMatch(f.File)).Take(4).ToList();
        return files;
    }

    public async Task<StoryMedia?> CategoryPhotoAsync(string file, string label, string subject, CancellationToken ct)
    {
        var info = await CommonsInfo(file, ct);
        return info?.Url is null ? null : new StoryMedia { Subject = subject, Url = info.Url, PageUrl = info.Page, Caption = label.Length > 0 ? label : FileCaption(file), Source = "Wikimedia Commons (категория объекта)", Match = "verified", License = info.License };
    }

    public async Task<StoryMedia?> ForItemAsync(StoryObject obj, StoryBlockItem it, KnowledgeSubject? subj, HashSet<string> used, CancellationToken ct)
    {
        var title = it.Title.Trim();
        if (!BlockPhotoRules.IsDetail(title, obj.Name)) return null;
        bool Names(string text) => InteriorGallery.Names(title, text);
        StoryMedia Of(CommonsFile f, string caption, string source) => new() { Subject = title, Url = f.Url, PageUrl = f.Page, Caption = caption, Source = source, Match = "verified", License = f.License };

        foreach (var (file, caption) in await ArticleImages(obj, ct))
        {
            if (!Names(caption)) continue;
            var ai = await CommonsInfo("File:" + file, ct);
            if (ai?.Url is null || used.Contains(ai.Url)) continue;
            return Of(ai, caption, "иллюстрация статьи Википедии об объекте");
        }

        var catFiles = await CategoryFiles(obj, ct);
        foreach (var (file, label) in catFiles)
        {
            if (file.StartsWith('#') || Foreign(obj, file, label, catFiles) || !Names(FileCaption(file) + " " + label)) continue;
            var info = await CommonsInfo(file, ct);
            if (info?.Url is null || used.Contains(info.Url)) continue;
            return Of(info, label.Length > 0 ? label + " · " + FileCaption(file) : FileCaption(file), "Wikimedia Commons (категория объекта)");
        }

        if (subj is not null && await ForSubjectAsync(obj, subj, ct) is { Url: { } u } m && Names(m.Caption) && !used.Contains(u)) return m;
        return null;
    }

    public async Task<StoryMedia?> ForSubjectAsync(StoryObject obj, KnowledgeSubject s, CancellationToken ct)
    {
        string? file = null;
        if (cacheDir is not null)
        {
            var key = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes("v5|" + obj.Id + "|" + s.Name))).ToLowerInvariant();
            file = Path.Combine(cacheDir, "photos", key + ".json");
            if (File.Exists(file)) return System.Text.Json.JsonSerializer.Deserialize<StoryMedia?>(File.ReadAllText(file));
        }
        var m = await FindPhotoLive(obj, s, ct);
        if (file is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(m));
        }
        return m;
    }

    async Task<StoryMedia?> FindPhotoLive(StoryObject obj, KnowledgeSubject s, CancellationToken ct)
    {

        foreach (var (file, caption) in await ArticleImages(obj, ct))
        {
            if (!StoryChecks.Mentions(caption, s) && !LooseMatch(caption, s)) continue;
            var ai = await CommonsInfo("File:" + file, ct);
            if (ai?.Url is null) continue;
            return new StoryMedia { Subject = s.Name, Url = ai.Url, PageUrl = ai.Page, Caption = caption, Source = "иллюстрация статьи Википедии об объекте", Match = "verified", License = ai.License };
        }

        foreach (var (title, label) in await CategoryFiles(obj, ct))
        {
            var name = Regex.Replace(title, @"^File:|\.[a-zA-Z]{3,4}$", "").Replace('_', ' ');
            if (!StoryChecks.Mentions(name + " " + label, s)) continue;
            var info = await CommonsInfo(title, ct);
            if (info?.Url is null) continue;
            return new StoryMedia { Subject = s.Name, Url = info.Url, PageUrl = info.Page, Caption = name, Source = "Wikimedia Commons (категория объекта)", Match = "verified", License = info.License };
        }
        var cityStem = obj.City.Split(' ').Last();
        cityStem = cityStem[..Math.Min(cityStem.Length, 6)];

        bool Local(string text) => text.Contains(cityStem, StringComparison.OrdinalIgnoreCase);

        var q = $"{s.Name} {obj.City.Split(' ').Last()} haswbstatement:P18";
        var search = await Wm("wikidata", $"{WdApi}?action=query&list=search&srlimit=5&format=json&formatversion=2&srsearch={HttpJson.Q(q)}", ct);
        foreach (var hit in search["query"]?["search"]?.AsArray() ?? [])
        {
            var qid = hit?["title"]?.GetValue<string>();
            if (qid is null) continue;
            var ent = await Wm("wikidata", $"{WdApi}?action=wbgetentities&ids={qid}&props=labels|descriptions|aliases|claims&languages=ru&format=json", ct);
            var e = ent["entities"]?[qid];
            var label = e?["labels"]?["ru"]?["value"]?.GetValue<string>() ?? "";
            var desc = e?["descriptions"]?["ru"]?["value"]?.GetValue<string>() ?? "";
            var p18 = e?["claims"]?["P18"]?[0]?["mainsnak"]?["datavalue"]?["value"]?.GetValue<string>();
            if (p18 is null) continue;
            var subj = new KnowledgeSubject { Name = s.Name, Aliases = s.Aliases };
            if (!StoryChecks.Mentions(label, subj)) continue;
            var coord = e?["claims"]?["P625"]?[0]?["mainsnak"]?["datavalue"]?["value"];
            bool? near = coord is not null && obj.Location is { } loc
                ? Km(loc.Latitude, loc.Longitude, coord["latitude"]!.GetValue<double>(), coord["longitude"]!.GetValue<double>()) <= 15 : null;
            if (near == false) continue;
            if (near is null && !Local(label + " " + desc)) continue;
            var exact = FastText.Jaccard(label, s.Name) >= 0.6 || s.Aliases.Any(a => FastText.Jaccard(label, a) >= 0.6);
            var info = await CommonsInfo("File:" + p18, ct);
            return new StoryMedia
            {
                Subject = s.Name, Url = info?.Url, PageUrl = $"https://www.wikidata.org/wiki/{qid}", Caption = $"{label}{(desc.Length > 0 ? " — " + desc : "")}",
                Source = "Wikidata P18 / Wikimedia Commons", Match = exact && near == true ? "verified" : "probable", License = info?.License,
            };
        }

        var cq = $"{s.Name} {obj.Name}";
        var cs = await Wm("commons", $"{CommonsApi}?action=query&list=search&srnamespace=6&srlimit=5&format=json&formatversion=2&srsearch={HttpJson.Q(cq)}", ct);
        foreach (var hit in cs["query"]?["search"]?.AsArray() ?? [])
        {
            var title = hit?["title"]?.GetValue<string>();
            if (title is null || !Regex.IsMatch(title, @"\.(jpe?g|png|tiff?|webp)$", RegexOptions.IgnoreCase)) continue;
            var info = await CommonsInfo(title, ct);
            if (info is null) continue;
            var text = title + " " + info.Description;
            if (!StoryChecks.Mentions(text, s) || !Local(text)) continue;
            return new StoryMedia
            {
                Subject = s.Name, Url = info.Url, PageUrl = info.Page, Caption = TextNorm.Truncate(info.Description.Length > 0 ? info.Description : title.Replace("File:", ""), 200),
                Source = "Wikimedia Commons (поиск)", Match = "probable", License = info.License,
            };
        }
        return null;
    }

    static readonly HashSet<string> Generic = ["собор", "церко", "храм", "здани", "фасад", "стена", "стены", "общий", "внутр", "вид"];
    static bool LooseMatch(string caption, KnowledgeSubject s)
    {
        static IEnumerable<string> Stems(string x) => Regex.Matches(x.ToLowerInvariant(), @"\p{L}{5,}").Select(m => m.Value[..5]);
        var cap = Stems(caption).ToHashSet();
        return s.Aliases.Prepend(s.Name).SelectMany(Stems).Where(w => !Generic.Contains(w)).Any(cap.Contains);
    }
}
