using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Story;

public static class SourceFit
{

    static readonly string[] Generic = ["собор", "церковь", "церкви", "храм", "музей", "великий", "великого", "новгород", "новгородский", "улице", "улица", "монастырь", "монастыря", "памятник", "святой", "свято"];

    static List<string> Stems(string name) => Regex.Matches(name.ToLowerInvariant().Replace('ё', 'е'), @"[а-я]{4,}").Select(m => m.Value)
        .Where(w => !Generic.Contains(w)).Select(w => w[..Math.Min(w.Length, w.Length >= 7 ? 6 : 4)]).Distinct().ToList();

    static string Plain(string text) => text.ToLowerInvariant().Replace('ё', 'е');

    static bool Names(StoryObject obj, string text)
    {
        var names = obj.Aliases.Prepend(obj.Name).Select(Stems).Where(s => s.Count > 0).ToList();
        return names.Count == 0 ? text.Contains(Plain(obj.Name)) : names.Any(stems => stems.All(text.Contains));
    }

    public static List<string> Marks(StoryObject obj)
    {
        var marks = Stems(obj.Place ?? "").Concat(Stems(obj.Hint?.Split(',')[0] ?? "")).ToList();
        if (marks.Any(m => m.StartsWith("крем", StringComparison.Ordinal))) marks.Add("детин");
        return marks.Except(Stems(obj.Name)).ToList();
    }

    public static bool Page(StoryObject obj, string title, IEnumerable<string> parts)
    {
        var head = Plain(title);
        var texts = parts.Select(p => head + " " + Plain(p)).DefaultIfEmpty(head).ToList();
        var identified = obj.Id.StartsWith("wd:") || obj.WikipediaTitle is not null;
        var marks = identified ? [] : Marks(obj);
        if (marks.Count == 0) return Names(obj, string.Join(" ", texts));

        return texts.Any(t => Names(obj, t) && marks.Any(t.Contains));
    }
}
