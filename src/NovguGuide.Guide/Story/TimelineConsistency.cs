using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Story;

public static partial class TimelineConsistency
{

    const double SameEvent = 0.5;

    static int Rank(string certainty) => certainty switch { "fact" => 3, "tradition" => 2, _ => 1 };

    public static int? Year(string date) => YearRe().Match(date) is { Success: true } m ? int.Parse(m.Value) : null;

    [GeneratedRegex(@"(?<!\d)(\d{3,4})(?!\d)")] private static partial Regex YearRe();

    public static List<StoryTimelineItem> Reconcile(IReadOnlyList<StoryTimelineItem> items)
    {
        var result = new List<StoryTimelineItem>();
        var dropped = new HashSet<int>();
        var version = new HashSet<int>();
        for (int i = 0; i < items.Count; i++)
        {
            if (dropped.Contains(i)) continue;
            for (int j = i + 1; j < items.Count; j++)
            {
                if (dropped.Contains(j) || version.Contains(j)) continue;
                if (FastText.Jaccard(items[i].Text, items[j].Text) < SameEvent) continue;
                var (yi, yj) = (Year(items[i].Date), Year(items[j].Date));
                if (yi is null || yj is null) continue;

                bool iMain = Rank(items[i].Certainty) != Rank(items[j].Certainty) ? Rank(items[i].Certainty) > Rank(items[j].Certainty) : items[i].SourceIds.Count >= items[j].SourceIds.Count;
                var (main, other) = iMain ? (i, j) : (j, i);
                if (yi == yj) { dropped.Add(other); foreach (var s in items[other].SourceIds) if (!items[main].SourceIds.Contains(s)) items[main].SourceIds.Add(s); }
                else version.Add(other);
                if (!iMain) break;
            }
        }
        for (int i = 0; i < items.Count; i++)
        {
            if (dropped.Contains(i)) continue;
            var it = items[i];
            if (version.Contains(i))
                result.Add(new StoryTimelineItem { Date = it.Date, Text = "По другой версии: " + Lower(it.Text), Certainty = "hypothesis", SourceIds = it.SourceIds, OldPhoto = it.OldPhoto });
            else result.Add(it);
        }
        return result;
    }

    static string Lower(string s) => s.Length > 1 && char.IsUpper(s[0]) && !char.IsUpper(s[1]) ? char.ToLowerInvariant(s[0]) + s[1..] : s;
}
