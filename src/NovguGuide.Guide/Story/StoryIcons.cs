using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Story;

public static class StoryIcons
{
    public const string Block = "inside";
    public const string Silence = "Об иконах этого места источники молчат.";

    static readonly Regex About = new(@"\bикон(?!ограф)|иконостас|фреск|роспис|мозаик|деисус", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool Wanted(StoryProfile p) => p.Interests.Contains("icons") || p.Interests.Contains("frescoes");

    public static bool HasMaterial(IEnumerable<StoryFragment> fragments) => Sentences(fragments).Any();

    static IEnumerable<(string Text, int Source)> Sentences(IEnumerable<StoryFragment> fragments) =>
        fragments.SelectMany(f => StoryChecks.Sentences(f.Text).Select(s => (Text: s.Trim(), Source: f.N)))
            .Where(s => About.IsMatch(s.Text) && s.Text.Length is >= 40 and <= 300);

    public static void Ensure(List<StoryStep> steps, StoryProfile p, IReadOnlyList<StoryFragment> fragments)
    {
        if (!Wanted(p)) return;
        var present = steps.FirstOrDefault(s => s.Block == Block);
        if (present is not null && (About.IsMatch(present.Text) || (present.Items ?? []).Any(i => About.IsMatch(i.Title + " " + i.Text)))) return;
        var found = Sentences(fragments).DistinctBy(s => s.Text).Take(3).ToList();
        var step = new StoryStep
        {
            Block = Block, Title = "Иконы и фрески", Form = "text", ForWhom = "вы выбрали интерес «иконы»",
            Text = found.Count == 0 ? Silence : string.Join(" ", found.Select(s => $"{s.Text.TrimEnd('.')} [{s.Source}].")),
        };
        if (present is not null) steps[steps.IndexOf(present)] = step;
        else steps.Insert(Math.Max(0, steps.Count - (steps.Count > 1 && steps[^1].Block == "findit" ? 1 : 0)), step);
        for (var i = 0; i < steps.Count; i++) steps[i].Id = $"s{i + 1}";
    }
}
