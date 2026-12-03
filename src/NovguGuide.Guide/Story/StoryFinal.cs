using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Story;

public static class StoryFinal
{

    const double Same = 0.5;

    static bool Apart(StoryStep s) => s.Block is "history" or "findit" || s.Form == "quote";

    static int Words(string text) => FastText.WordCount(StoryChecks.StripCites(text));

    public static int Count(IEnumerable<StoryStep> steps) =>
        steps.Sum(s => Words(s.Text) + (s.Items ?? []).Sum(i => Words($"{i.Title} {i.Text} {i.Value} {i.Answer}")));

    public static int RemoveRepeats(IReadOnlyList<StoryStep> steps, IEnumerable<StoryStep>? told = null)
    {
        var seen = (told ?? []).Where(s => !Apart(s)).SelectMany(Said).ToList();
        var removed = 0;
        foreach (var step in steps.Where(s => !Apart(s)))
        {
            var sentences = StoryChecks.Sentences(step.Text).ToList();
            var kept = sentences.Where(x => !seen.Any(y => FastText.Jaccard(y, StoryChecks.StripCites(x)) >= Same)).ToList();
            if (kept.Count > 0 && kept.Count < sentences.Count) { removed += sentences.Count - kept.Count; step.Text = string.Join(" ", kept); }
            seen.AddRange(Said(step));
        }
        return removed;
    }

    static IEnumerable<string> Said(StoryStep s) => StoryChecks.Sentences(s.Text).Concat((s.Items ?? []).SelectMany(i => StoryChecks.Sentences(i.Text)))
        .Select(StoryChecks.StripCites);

    public static void Fit(List<StoryStep> steps, int maxExtras, int maxSteps)
    {
        while (steps.Count > maxSteps && steps.Skip(1).LastOrDefault(s => s.Block is null) is { } spare) steps.Remove(spare);
        var extras = 0;
        foreach (var s in steps.Where(s => s.Extras is not null)) { s.Extras = s.Extras!.Take(Math.Max(0, maxExtras - extras)).ToList(); extras += s.Extras.Count; }
    }
}
