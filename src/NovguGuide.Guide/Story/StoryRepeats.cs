using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Story;

public static class StoryRepeats
{
    public const string ChronologyBlock = "history";

    public static int Remove(List<StoryStep> steps, List<string> warnings)
    {
        var events = steps.Where(s => s.Block == ChronologyBlock).SelectMany(s => s.Items ?? [])
            .Select(i => $"{i.Date} {StoryChecks.StripCites(i.Text)}").ToList();
        if (events.Count == 0) return 0;
        int removed = 0;
        foreach (var step in steps.Where(s => s.Block != ChronologyBlock))
        {
            if (step.Items is { Count: > 0 } items)
                removed += items.RemoveAll(i => events.Any(e => SameEvent(e, $"{i.Date} {i.Title} {StoryChecks.StripCites(i.Text)}")));
            var sentences = StoryChecks.Sentences(step.Text);
            var kept = sentences.Where(s => !events.Any(e => SameEvent(e, StoryChecks.StripCites(s)))).ToList();
            if (kept.Count == sentences.Count || kept.Count == 0) continue;
            removed += sentences.Count - kept.Count;
            step.Text = string.Join(" ", kept);
        }
        if (removed > 0) warnings.Add($"Повторы событий хронологии убраны: {removed}.");
        return removed;
    }

    public static bool SameEvent(string chronology, string other)
    {
        var similarity = FastText.Jaccard(chronology, other);
        if (similarity >= 0.5) return true;
        var years = Years(chronology);
        return similarity >= 0.25 && Years(other).Any(years.Contains);
    }

    static HashSet<string> Years(string text) => Regex.Matches(text, @"\b\d{3,4}\b").Select(m => m.Value).ToHashSet();
}
