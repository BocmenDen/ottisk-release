using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Places;

public static class CatalogSearch
{
    static readonly HashSet<string> Generic = new(StringComparer.Ordinal)
    {
        "церковь", "собор", "монастырь", "храм", "часовня", "башня", "музей", "ворота", "улица", "площадь", "мост", "памятник", "кремль",
        "церкви", "храма", "собора", "монастыря", "св", "святого", "святой", "великого", "великий",
        "church", "cathedral", "monastery", "chapel", "tower", "museum", "gate", "gates", "bridge", "square", "street", "of", "the", "and", "in", "saint", "st", "holy",
    };

    static readonly HashSet<string> Service = new(StringComparer.Ordinal)
    {
        "и", "в", "во", "на", "с", "со", "у", "о", "об", "к", "ко", "по", "за", "из", "от", "до", "при", "под", "над", "для", "а", "of", "the", "and", "in", "on", "at", "to",
    };

    public static bool OnlyServiceWords(string query) => Words(query).All(w => Service.Contains(w) || w.Length < 2);

    static string Canon(string w) => w switch { "st" or "sv" => "saint", _ => w };

    static List<string> Words(string? s) => TextNorm.Normalize(s).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Canon).ToList();

    static double WordScore(string q, string w)
    {
        if (q == w) return 1;
        if (q.Length >= 3 && w.StartsWith(q, StringComparison.Ordinal)) return 0.85;
        if (q.Length >= 5 && w.Length >= 5)
        {
            int common = 0;
            while (common < Math.Min(q.Length, w.Length) && q[common] == w[common]) common++;
            if (common >= Math.Max(4, Math.Min(q.Length, w.Length) - 2)) return 0.7;
        }
        if (q.Length > 4 && w.Length > 4 && Math.Abs(q.Length - w.Length) <= 2)
        {
            int max = q.Length <= 7 ? 1 : 2;
            if (Edit(q, w, max) <= max) return 0.5;

            if (w.Length > q.Length && Edit(q, w[..q.Length], max) <= max && q.Length >= 6) return 0.4;
        }
        return 0;
    }

    static int Edit(string a, string b, int limit)
    {
        var prev = new int[b.Length + 1]; var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i; int rowMin = cur[0];
            for (int j = 1; j <= b.Length; j++)
            {
                cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                rowMin = Math.Min(rowMin, cur[j]);
            }
            if (rowMin > limit) return limit + 1;
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    public static double NameScore(string query, string name)
    {
        var qAll = Words(query);
        var nWords = Words(name);
        if (qAll.Count == 0 || nWords.Count == 0) return 0;
        if (string.Join(' ', qAll) == string.Join(' ', nWords)) return 100;
        var targets = nWords.Where(w => !Service.Contains(w)).ToList();
        if (targets.Count == 0) return 0;

        if (qAll.Count == 1 && qAll[0].Length == 2) return targets[0].StartsWith(qAll[0], StringComparison.Ordinal) ? 80 : 0;

        var meaningful = qAll.Where(w => !Service.Contains(w) && w.Length >= 2).ToList();
        if (meaningful.Count == 0) return 0;
        var q = meaningful.Where(w => !Generic.Contains(w)).ToList();
        if (q.Count == 0) q = meaningful;
        double sum = 0;
        foreach (var w in q)
        {
            double best = targets.Max(n => WordScore(w, n));
            if (best == 0) return 0;
            sum += best;
        }
        double avg = sum / q.Count;
        string joinedQ = string.Join(' ', qAll), joinedN = string.Join(' ', nWords);
        if (joinedN.StartsWith(joinedQ, StringComparison.Ordinal)) return 80;
        double bonus = qAll.Count > q.Count && qAll.Where(Generic.Contains).All(g => nWords.Contains(g)) ? 0.1 : 0;

        double cover = Math.Min(1, (double)q.Count / nWords.Count(n => !Generic.Contains(n)).Clamp1());
        return 60 * Math.Min(1, avg + bonus) * (0.7 + 0.3 * cover);
    }

    static int Clamp1(this int n) => Math.Max(1, n);

    public static List<CatalogItem> Rank(IEnumerable<CatalogItem> items, string query, int limit, IReadOnlyDictionary<string, string[]>? extraAliases = null)
    {
        var scored = new List<(CatalogItem Item, double Score)>();
        foreach (var i in items.DistinctBy(x => x.Object.Id))
        {
            var o = i.Object;
            var names = new[] { o.Name }.Concat(o.Aliases).Concat(extraAliases is not null && extraAliases.TryGetValue(o.Id, out var x) ? x : []).Append(PlaceNames.En(o.Id, o.Name)).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct();
            double s = 0;
            foreach (var n in names) s = Math.Max(s, NameScore(query, n));
            if (s <= 0) continue;
            s += (i.Significance ?? 0) * 6 + (o.Heritage is > 0 and <= 4 ? 1 : 0) + (o.Sitelinks is { } sl ? Math.Min(4, sl / 10.0) : 0);
            scored.Add((i, s));
        }
        return scored.OrderByDescending(x => x.Score).ThenBy(x => x.Item.Object.Name, StringComparer.Ordinal).Take(limit).Select(x => x.Item).ToList();
    }
}
