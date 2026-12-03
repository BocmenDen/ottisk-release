using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Story;

public static class StoryBlockAssembly
{
    const int MinBlockWords = 25;

    public static void Apply(StoryResult r, IReadOnlyList<StoryFragment> fragments)
    {
        var plan = r.BlockPlan!;
        foreach (var st in r.Steps)
        {
            var spec = plan.Blocks.FirstOrDefault(b => b.Id == st.Block)
                       ?? plan.Blocks.FirstOrDefault(b => st.Title is { Length: > 0 } t && string.Equals(t.Trim(), b.Title, StringComparison.OrdinalIgnoreCase));
            if (spec is null) { st.Block = null; st.Items = null; continue; }
            st.Block = spec.Id; st.Form = spec.Form; st.ForWhom = spec.ForWhom;
            if (spec.Form == "text") st.Items = null;
        }

        foreach (var dup in r.Steps.Where(s => s.Block is not null).GroupBy(s => s.Block).SelectMany(g => g.Skip(1)).ToList()) { dup.Block = null; dup.Form = null; dup.ForWhom = null; dup.Items = null; }
        StoryBlocks.Validate(r.Steps, fragments, r.Warnings);
        StoryRepeats.Remove(r.Steps, r.Warnings);

        r.Steps.RemoveAll(s => s.Block is not null && s.Block != "hook" && s.Form != "quote" && (s.Items?.Count ?? 0) < (s.Form == "text" ? 1 : 2)
                               && FastText.WordCount(StoryChecks.StripCites(s.Text)) < MinBlockWords);
        r.Steps.RemoveAll(s => s.Block is not null && s.Form != "text" && (s.Items?.Count ?? 0) == 0 && FastText.WordCount(StoryChecks.StripCites(s.Text)) < MinBlockWords);
        DistinctTitles(r.Steps, plan);
        foreach (var last in plan.Blocks.Where(b => b.Last))
            if (r.Steps.FirstOrDefault(s => s.Block == last.Id) is { } ls && r.Steps[^1] != ls) { r.Steps.Remove(ls); r.Steps.Add(ls); }
        for (var i = 0; i < r.Steps.Count; i++) r.Steps[i].Id = $"s{i + 1}";

        if (!r.VisualBlocks.Contains(StoryIcons.Block)) StoryIcons.Ensure(r.Steps, r.Profile, fragments);
        var missing = plan.Blocks.Where(b => r.Steps.All(s => s.Block != b.Id)).Select(b => b.Title).ToList();
        if (missing.Count > 0) r.Warnings.Add("Блоки из плана не появились в рассказе: " + string.Join(", ", missing) + ".");
        r.Note = StoryBlocks.MissingNote(plan, r.Profile.Style);
    }

    static void DistinctTitles(List<StoryStep> steps, StoryBlockPlan plan)
    {
        static HashSet<string> Words(string title) => title.ToLowerInvariant().Replace('ё', 'е').Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim('«', '»', ',', '.', ':', '!', '?', '—')).Where(w => w.Length >= 4).Select(w => w[..Math.Min(5, w.Length)]).ToHashSet();
        var seen = new List<HashSet<string>>();
        foreach (var step in steps.Where(s => s.Title is { Length: > 0 }))
        {
            var words = Words(step.Title!);
            if (words.Count > 0 && seen.Any(other => words.Count(other.Contains) >= Math.Min(2, Math.Min(words.Count, other.Count))))
                step.Title = plan.Blocks.FirstOrDefault(b => b.Id == step.Block)?.Title ?? "";
            else seen.Add(words);
        }
    }
}
