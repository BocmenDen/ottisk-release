using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Language;

public static partial class ForeignScript
{

    [GeneratedRegex(@"[԰-֏Ⴀ-ჿͰ-Ͽἀ-῿֐-ۿऀ-ॿ぀-ヿ㐀-鿿가-힯]+")]
    private static partial Regex Scripts();

    [GeneratedRegex(@"[A-Za-zÀ-ɏ]{4,}")]
    private static partial Regex Latin();

    [GeneratedRegex(@"[Ѐ-ӿ]")]
    private static partial Regex Cyrillic();

    [GeneratedRegex(@"\s*\(([^()]*)\)")]
    private static partial Regex Parens();

    static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        "unesco", "pastvu", "wikipedia", "wikimedia", "commons", "wikidata", "openstreetmap", "kudago",
    };

    static readonly HashSet<string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        "арм", "англ", "нем", "лат", "греч", "груз", "фр", "франц", "итал", "швед", "польск", "исп", "ивр", "араб", "тур", "укр", "белорус", "дат", "норв",
        "голл", "нидерл", "эст", "лит", "латыш", "фин", "кит", "яп", "др", "древнегреч", "древнерус", "осм", "перс", "санскр", "от", "оригинал", "ср",
    };

    [GeneratedRegex(@"https?://\S+|osm:(?:node|way|relation)/\d+|wd:Q\d+|demo:[a-z0-9-]+")]
    private static partial Regex Tokens();

    static string Mask(string s, List<string> keep) => Tokens().Replace(s, m => { keep.Add(m.Value); return "\uE000" + (keep.Count - 1) + "\uE001"; });
    static string Unmask(string s, List<string> keep) => Regex.Replace(s, "\uE000(\\d+)\uE001", m => keep[int.Parse(m.Groups[1].Value)]);

    static bool IsAllowedLatin(string w) => Allowed.Contains(w) || Regex.IsMatch(w, "^[IVXLCDM]+$");

    public static bool HasCyrillic(string? s) => s is not null && Cyrillic().IsMatch(s);

    public static bool Has(string? s)
    {
        if (s is null) return false;
        var t = Mask(s, []);
        return Scripts().IsMatch(t) || Latin().Matches(t).Any(m => !IsAllowedLatin(m.Value));
    }

    public static bool IsAlien(string? s) => Has(s) && !HasCyrillic(s);

    public static string CleanRu(string text)
    {
        if (!Has(text)) return text;
        var keep = new List<string>();
        text = Mask(text, keep);

        var s = Parens().Replace(text, m =>
        {
            var inner = m.Groups[1].Value;
            if (!Has(inner)) return m.Value;
            var rest = StripForeign(inner);
            var words = Regex.Matches(rest, @"[А-Яа-яЁё]+\.?").Select(x => x.Value.TrimEnd('.')).ToList();
            bool onlyLabels = words.Count == 0 || words.All(w => Labels.Contains(w.ToLowerInvariant()));
            return onlyLabels ? "" : " (" + rest.Trim(' ', ',', ';', '.') + ")";
        });

        s = StripForeign(s);

        s = Regex.Replace(s, @"(?<![\p{L}\d])['’]\p{L}{1,2}(?![\p{L}\d])", "");
        s = Regex.Replace(s, @"[«""“„]\s*[»""”“]", "");
        s = Regex.Replace(s, @"\(\s*\)", "");
        s = Regex.Replace(s, @"\s+([,.;:!?)»])", "$1");
        s = Regex.Replace(s, @"([(«])\s+", "$1");
        s = Regex.Replace(s, @"([,;:])\s*(?=[,;:])", "");
        s = Regex.Replace(s, @"\s{2,}", " ").Trim();
        s = Regex.Replace(s, @"^[,;:.\s—–-]+", "");
        s = Regex.Replace(s, @"[,;:\s—–-]+$", "");
        return Unmask(s, keep);
    }

    static string StripForeign(string s)
    {
        s = Scripts().Replace(s, "");
        return Latin().Replace(s, m => IsAllowedLatin(m.Value) ? m.Value : "");
    }
}
