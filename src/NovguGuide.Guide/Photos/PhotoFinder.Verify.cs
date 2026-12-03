using System.Text.RegularExpressions;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Photos;

public sealed partial class PhotoFinder
{

    public async Task<Func<StoryMedia, Task<bool>>> CheckerAsync(StoryObject obj, CancellationToken ct)
    {
        var cat = await CategoryFiles(obj, ct);
        var own = cat.Where(f => !f.File.StartsWith('#')).Select(f => NormFile(f.File)).ToHashSet();
        var allowed = cat.Where(f => f.File == "#cat").Select(f => f.Label).Concat(cat.Where(f => !f.File.StartsWith('#')).Select(f => f.Label)).Where(l => l.Length > 0)
            .Select(l => "category:" + l.ToLowerInvariant().Replace('_', ' ')).ToHashSet();
        var article = (await ArticleImages(obj, ct)).GroupBy(a => NormFile(a.File)).ToDictionary(g => g.Key, g => g.First().Caption);
        var objSubject = new KnowledgeSubject { Name = obj.Name, Aliases = obj.Aliases };
        var memo = new Dictionary<string, bool>();
        async Task<bool> Ok(StoryMedia m)
        {
            if (m.Url is null) return false;
            var title = CommonsTitle(m);
            if (title is null) return !m.Url.Contains("wikimedia.org");
            var key = NormFile(title);
            if (memo.TryGetValue(key, out var known)) return known;
            var ok = await Check();
            return memo[key] = ok;
            async Task<bool> Check()
            {
                if (Foreign(obj, title, "", cat)) return false;
                if (own.Contains(key)) return true;
                var subj = new KnowledgeSubject { Name = m.Subject };
                if (article.TryGetValue(key, out var caption))
                    return !(BuildingRx.IsMatch(caption) && !OwnWords(obj, cat).Any(w => caption.Contains(w, StringComparison.OrdinalIgnoreCase))
                             && !(m.Subject.Length > 0 && StoryChecks.Mentions(caption, subj)));
                var root = await Wm("commons", $"{CommonsApi}?action=query&format=json&formatversion=2&prop=categories|coordinates&cllimit=100&titles={HttpJson.Q("File:" + title.Replace("File:", ""))}", ct);
                var page = root["query"]?["pages"]?[0];
                var cats = (page?["categories"]?.AsArray() ?? []).Select(c => c?["title"]?.GetValue<string>()?.ToLowerInvariant().Replace('_', ' ')).OfType<string>();
                if (cats.Any(allowed.Contains)) return true;
                var co = page?["coordinates"]?[0];
                if (co is not null && obj.Location is { } loc
                    && Km(loc.Latitude, loc.Longitude, co["lat"]!.GetValue<double>(), co["lon"]!.GetValue<double>()) <= 0.3
                    && (StoryChecks.Mentions(FileCaption(title), objSubject) || (m.Subject.Length > 0 && StoryChecks.Mentions(FileCaption(title) + " " + m.Caption, subj))))
                    return true;
                return false;
            }
        }
        return Ok;
    }

    static readonly Regex BuildingRx = new(@"church|cathedral|chapel|monastery|convent|tower|palace|церк|собор|храм|часовн|монастыр|башн|палат", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly HashSet<string> NameGeneric = ["saint", "holy", "church", "cathedral", "chapel", "monastery", "convent", "tower", "palace", "the", "and"];

    static bool Foreign(StoryObject obj, string file, string label, List<(string File, string Label)> catFiles)
    {
        var name = FileCaption(file);
        if (!BuildingRx.IsMatch(name)) return false;
        var own = OwnWords(obj, catFiles);
        return own.Count > 0 && !own.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    static List<string> OwnWords(StoryObject obj, List<(string File, string Label)> catFiles)
    {
        var cat = catFiles.FirstOrDefault(f => f.File == "#cat").Label ?? "";
        var head = Regex.Split(cat, @" in | \(")[0];
        return Regex.Matches(head.ToLowerInvariant(), "[a-z]{4,}").Select(m => m.Value).Where(w => !NameGeneric.Contains(w))
            .Concat(obj.Aliases.Prepend(obj.Name).SelectMany(n => Regex.Matches(n.ToLowerInvariant(), @"\p{L}{4,}").Select(m => m.Value[..Math.Min(5, m.Value.Length)])).Where(w => !BuildingRx.IsMatch(w)))
            .Distinct().ToList();
    }
}
