using System.Text.RegularExpressions;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;
using NovguGuide.Sdk.Yandex;

namespace NovguGuide.Guide.Recognition;

public sealed record PhotoPoolItem(string Id, string Name, IReadOnlyList<string> Aliases, string Kind = "place", double? Lat = null, double? Lon = null);

public sealed record YandexScore(string ObjectId, double Score, int Support);

public enum PlaceFamily { Unknown, Sacral, Tower, Bridge, Rural, Museum, Monastery }

public static class YandexPhotoMatcher
{

    static readonly HashSet<string> Generic = new(StringComparer.Ordinal)
    {
        "церковь", "собор", "храм", "монастырь", "музей", "башня", "часовня", "колокольня", "звонница", "ворота", "памятник", "здание",
        "дом", "улица", "площадь", "мост", "парк", "кремль", "крепость", "детинец", "святого", "святой", "святая", "святых", "великого", "великий",
        "пресвятой", "пресвятая", "новгород", "новгородский", "новгородская", "новгорода", "россия", "russia", "church", "cathedral", "monastery", "museum",
        "tower", "novgorod", "veliky", "великомученика", "преподобного", "благоверного", "князя", "города", "области", "улице",
        "деревни", "деревня", "села", "село", "посёлка", "пустыни", "района", "район", "википедия", "wikipedia", "фото", "photo", "file", "category",
    };

    static readonly string[] Dedications =
    [
        "успен", "рождеств", "никол", "троиц", "преображ", "покров", "благовещ", "георг", "петр", "павл", "ильин", "михаил", "богоявл", "воздвиж", "вознесен",
        "введен", "сретен", "зачат", "спас", "параскев", "пятниц", "власи", "федор", "феодор", "иоанн", "иван", "дмитри", "климент", "кирик", "иулит", "улит",
        "варлаам", "антони", "воскресен", "казан", "знамен", "одигитри", "магдалин", "пантелеимон", "симеон", "лазар", "борис", "глеб", "андре", "сергие",
    ];

    static readonly string[] Endings =
    [
        "ами", "ями", "ого", "его", "ому", "ему", "ыми", "ими", "ой", "ей", "ом", "ем", "ых", "их", "ов", "ев", "ий", "ый", "ая", "яя", "ое", "ее", "ые", "ие",
        "ую", "юю", "ам", "ям", "ах", "ях", "ою", "ею", "а", "я", "ы", "и", "у", "ю", "е", "о", "ь", "й",
    ];

    public static string Key(string w)
    {
        var s = w;
        foreach (var e in Endings)
            if (w.EndsWith(e, StringComparison.Ordinal) && w.Length - e.Length >= 4) { s = w[..^e.Length]; break; }
        foreach (var d in Dedications)
            if (s.StartsWith(d, StringComparison.Ordinal)) return d;
        return s;
    }

    public static double HostWeight(string? host)
    {
        var h = (host ?? "").ToLowerInvariant();
        if (h.Contains("wikipedia.org") || h.Contains("wikidata.org") || h.Contains("wikivoyage")) return 1.0;
        if (h.Contains("commons.wikimedia") || h.Contains("wikimedia.org")) return 0.9;
        if (h.Contains("pastvu") || h.Contains("kudago") || h.Contains("culture.ru") || h.Contains("sobory.ru") || h.Contains("temples.ru")) return 0.8;
        if (h.Contains("instagram") || h.Contains("vk.com") || h.Contains("pinterest") || h.Contains("ok.ru") || h.Contains("avito") || h.Contains("ozon")
            || h.Contains("facebook") || h.Contains("aliexpress") || h.Contains("shutterstock") || h.Contains("alamy") || h.Contains("dreamstime")) return 0.3;
        return 0.6;
    }

    public static List<string> Distinctive(string name) => TextNorm.Normalize(name).Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Where(w => w.Length >= 4 && !Generic.Contains(w) && !Regex.IsMatch(w, @"^\d+$")).Select(Key).Distinct().ToList();

    static readonly (PlaceFamily Family, Regex Pattern)[] Vocabulary =
    [
        (PlaceFamily.Sacral, new(@"^(церк|храм|собор|часовн|костел|базилик|кафедрал)", RegexOptions.Compiled)),
        (PlaceFamily.Monastery, new(@"^(монастыр|лавр)", RegexOptions.Compiled)),
        (PlaceFamily.Museum, new(@"^(музе|заповедник)", RegexOptions.Compiled)),
        (PlaceFamily.Tower, new(@"^(башн|ворот|колокольн|звонниц|часозвон)", RegexOptions.Compiled)),
        (PlaceFamily.Bridge, new(@"^(мост)", RegexOptions.Compiled)),
        (PlaceFamily.Rural, new(@"^(изб[аыуе]$|усадьб|флигел|амбар|житниц|овин|гумн|рига$|кузниц|сарай|конюшн|колодец|колодц|мельниц|ветряк|баня$|бани$|сенник|хозяйствен)", RegexOptions.Compiled)),
    ];

    static PlaceFamily FamilyOfWord(string w)
    {
        foreach (var (f, p) in Vocabulary) if (p.IsMatch(w)) return f;
        return PlaceFamily.Unknown;
    }

    static bool IsContainer(PlaceFamily f) => f is PlaceFamily.Museum or PlaceFamily.Monastery;

    public static PlaceFamily FamilyOf(PhotoPoolItem o)
    {
        if (o.Kind is "museum") return PlaceFamily.Museum;
        if (o.Kind is "monastery" or "fortress") return PlaceFamily.Monastery;
        foreach (var w in TextNorm.Normalize(o.Name).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (FamilyOfWord(w) is var f and not PlaceFamily.Unknown) return f;
        return o.Kind switch { "temple" => PlaceFamily.Sacral, "tower" => PlaceFamily.Tower, _ => PlaceFamily.Unknown };
    }

    static double HomeShare(IReadOnlyList<ImageSearchHit> hits, string homeStem, int maxRank)
    {
        double all = 0, home = 0;
        for (int rank = 0; rank < Math.Min(hits.Count, maxRank); rank++)
        {
            var words = TextNorm.Normalize(hits[rank].PageTitle + " " + hits[rank].Passage).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double w = HostWeight(hits[rank].Host) / (1 + 0.15 * rank);
            all += w;
            if (words.Any(x => x.StartsWith(homeStem, StringComparison.Ordinal) || x.StartsWith("novgorod", StringComparison.Ordinal))) home += w;
        }
        return all <= 0 ? 0 : home / all;
    }

    static bool IsNear(PhotoPoolItem o, GeoPoint? at) => at is not null && o.Lat is { } la && o.Lon is { } lo
        && Geo.DistanceMeters(at, new GeoPoint(la, lo)) <= 2000;

    sealed record Prepared(PhotoPoolItem Item, List<List<string>> NameKeys, PlaceFamily Family, bool Container);

    const double Near = 700;

    public static List<YandexScore> Score(IReadOnlyList<ImageSearchHit> hits, IReadOnlyList<PhotoPoolItem> pool, int maxRank = 40,
        string homeStem = "новгород", GeoPoint? at = null)
    {
        var prepared = pool.Select(o =>
        {
            var keys = new[] { o.Name }.Concat(o.Aliases).Select(Distinctive).Where(k => k.Count > 0).ToList();
            var fam = FamilyOf(o);
            return new Prepared(o, keys, fam, IsContainer(fam));
        }).ToList();
        var df = new Dictionary<string, int>();
        foreach (var p in prepared)
            foreach (var k in p.NameKeys.SelectMany(x => x).Distinct()) df[k] = df.GetValueOrDefault(k) + 1;

        bool aboutHome = HomeShare(hits, homeStem, maxRank) >= 0.1;
        var score = new Dictionary<string, (double S, int N)>();
        var familyVotes = new Dictionary<PlaceFamily, double>();
        var containerMention = new Dictionary<string, double>();
        for (int rank = 0; rank < Math.Min(hits.Count, maxRank); rank++)
        {
            var h = hits[rank];
            var title = TextNorm.Normalize(h.PageTitle).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var passage = TextNorm.Normalize(h.Passage is { Length: > 400 } p0 ? p0[..400] : h.Passage).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var titleKeys = title.Select(Key).ToHashSet(StringComparer.Ordinal);
            var allKeys = titleKeys.Concat(passage.Select(Key)).ToHashSet(StringComparer.Ordinal);
            double w = HostWeight(h.Host) / (1 + 0.15 * rank);

            var titleFamilies = title.Select(FamilyOfWord).Where(f => f != PlaceFamily.Unknown).ToHashSet();
            foreach (var f in titleFamilies) familyVotes[f] = familyVotes.GetValueOrDefault(f) + w;
            foreach (var f in passage.Select(FamilyOfWord).Where(f => f != PlaceFamily.Unknown && !titleFamilies.Contains(f)).Distinct())
                familyVotes[f] = familyVotes.GetValueOrDefault(f) + 0.5 * w;

            foreach (var p in prepared)
            {
                double best = 0;
                foreach (var keys in p.NameKeys)
                {
                    bool inTitle = keys.All(titleKeys.Contains), inAll = inTitle || keys.All(allKeys.Contains);
                    if (!inAll) continue;
                    if (keys.Count < 2 && !aboutHome && !IsNear(p.Item, at)) continue;
                    double unique = keys.Any(k => df[k] == 1) ? 1 : 0;
                    double mult = 1 + 0.25 * (keys.Count - 1) + 0.5 * unique;
                    best = Math.Max(best, (inTitle ? 1.0 : 0.6) * mult);
                }
                if (best > 0)
                {
                    var cur = score.GetValueOrDefault(p.Item.Id);
                    score[p.Item.Id] = (cur.S + w * best, cur.N + 1);
                }
                if (p.Container && p.Item.Lat is not null)
                {
                    var rare = p.NameKeys.SelectMany(x => x).Distinct().Where(k => df[k] <= 2 && allKeys.Contains(k)).ToList();
                    if (rare.Any(k => df[k] == 1) || rare.Count >= 2) containerMention[p.Item.Id] = containerMention.GetValueOrDefault(p.Item.Id) + w;
                }
            }
        }

        var specific = familyVotes.Where(kv => !IsContainer(kv.Key)).ToList();
        var lead = PlaceFamily.Unknown;
        double leadVotes = 0, totalVotes = specific.Sum(kv => kv.Value);
        if (specific.Count > 0 && totalVotes >= 1.2)
        {
            var top = specific.OrderByDescending(kv => kv.Value).First();
            if (top.Value / totalVotes >= 0.45) (lead, leadVotes) = (top.Key, top.Value);
        }
        var byId = prepared.ToDictionary(p => p.Item.Id);
        var territories = containerMention.Where(kv => kv.Value >= 0.8).Select(kv => byId[kv.Key]).ToList();

        bool Inside(Prepared p, Prepared t) => p.Item.Lat is { } la && p.Item.Lon is { } lo && t.Item.Lat is { } ta && t.Item.Lon is { } tl
            && Geo.DistanceMeters(new GeoPoint(la, lo), new GeoPoint(ta, tl)) <= Near;

        var adjusted = new Dictionary<string, double>();
        foreach (var (id, (s, _)) in score)
        {
            var p = byId[id]; double v = s;
            if (lead != PlaceFamily.Unknown && p.Family != PlaceFamily.Unknown)
            {
                if (p.Container)
                {
                    if (familyVotes.GetValueOrDefault(p.Family) < 0.6 * leadVotes) v *= 0.5;
                }
                else if (p.Family == lead) v *= 1.15;
                else v *= 0.4;
            }
            if (territories.Count > 0 && !p.Container)
                v *= territories.Any(t => Inside(p, t)) ? 1.4 : 0.8;
            adjusted[id] = v;
        }

        foreach (var c in prepared.Where(p => p.Container && adjusted.ContainsKey(p.Item.Id)))
        {
            double bestInside = prepared.Where(p => !p.Container && adjusted.ContainsKey(p.Item.Id) && Inside(p, c)).Select(p => adjusted[p.Item.Id]).DefaultIfEmpty(0).Max();
            if (bestInside >= 0.12 * adjusted[c.Item.Id]) adjusted[c.Item.Id] = Math.Min(adjusted[c.Item.Id], bestInside * 0.9);
        }

        return adjusted.Select(kv => new YandexScore(kv.Key, Math.Round(kv.Value, 3), score[kv.Key].N))
            .OrderByDescending(x => x.Score).ThenBy(x => x.ObjectId, StringComparer.Ordinal).ToList();
    }

    public sealed class Thresholds
    {

        public double AcceptScore { get; set; } = 1.0;

        public double AcceptRatio { get; set; } = 2.5;

        public double MaybeScore { get; set; } = 0.5;
    }

    public static (string Status, List<(string Id, double Confidence)> Candidates) Decide(IReadOnlyList<YandexScore> scores, Thresholds t)
    {
        if (scores.Count == 0 || scores[0].Score < t.MaybeScore) return ("not_found", []);
        double top = scores[0].Score, second = scores.Count > 1 ? scores[1].Score : 0;
        double Conf(double s, double other) => Math.Round(Math.Clamp((1 - Math.Exp(-s / 1.5)) * (other <= 0 ? 1 : Math.Min(1, 0.5 + 0.5 * (1 - other / s))), 0, 0.99), 3);
        if (top >= t.AcceptScore && top >= t.AcceptRatio * second) return ("recognized", [(scores[0].ObjectId, Conf(top, second))]);
        var cands = scores.Where(s => s.Score >= t.MaybeScore && s.Score >= 0.4 * top).Take(3).Select((s, i) => (s.ObjectId, Conf(s.Score, i == 0 ? second : top))).ToList();
        return ("ambiguous", cands);
    }
}
