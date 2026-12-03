using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Places;

public static partial class PlaceNames
{
    static readonly ConcurrentDictionary<string, (string? En, string? Qid)> byId = new();
    static readonly ConcurrentDictionary<string, string> byName = new();

    public static Func<string, string?>? LabelLookup { get; set; }

    public static void Register(string id, string name, string? nameEn, string? qid)
    {
        byId[id] = (string.IsNullOrWhiteSpace(nameEn) ? null : nameEn.Trim(), qid);
        byName.TryAdd(name, id);
    }

    public static string City { get; set; } = "";

    public static string En(string? id, string name)
    {
        if (!HasCyrillic(name)) return name;
        if (id is null && byName.TryGetValue(name, out var found)) id = found;
        if (id is not null && byId.TryGetValue(id, out var known))
        {
            if (known.En is { } en && !HasCyrillic(en)) return StripCity(en);
            if (known.Qid is { } q && LabelLookup?.Invoke(q) is { } label && !HasCyrillic(label)) return StripCity(label);
        }
        return TranslitName(name);
    }

    public static string StripCity(string en)
    {
        var stem = City.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        if (stem is null) return en;
        var lat = Translit(stem);

        var root = Regex.Escape(lat.Length > 5 ? lat[..5] : lat);
        var m = Regex.Match(en, $@"^(.{{3,}}?)(?:,| in| of)(?: the)? [^,]*\b{root}\w*\b[^,]*$");
        return m.Success ? m.Groups[1].Value.Trim() : en;
    }

    public static string TranslitName(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count == 0) return name;
        string? prefix = Lead.TryGetValue(words[0].ToLowerInvariant(), out var lead) && words.Count > 1 ? lead : null;
        if (prefix is not null) words.RemoveAt(0);
        var parts = words.Select(w => Generic.TryGetValue(w.ToLowerInvariant(), out var g) ? g : Capital(Translit(w))).ToList();
        var body = string.Join(' ', parts);
        return prefix is null ? body : $"{prefix} {body}";
    }

    static string Capital(string s) => s.Length > 0 && char.IsLower(s[0]) && !Small.Contains(s) ? char.ToUpperInvariant(s[0]) + s[1..] : s;
    static readonly HashSet<string> Small = ["na", "v", "vo", "i", "u", "s", "pod", "za", "pri"];

    static readonly Dictionary<string, string> Lead = new()
    {
        ["церковь"] = "Church of", ["храм"] = "Church of", ["часовня"] = "Chapel of", ["памятник"] = "Monument to",
        ["музей"] = "Museum of", ["собор"] = "Cathedral of", ["монастырь"] = "Monastery of", ["башня"] = "Tower", ["мост"] = "Bridge",
    };

    static readonly Dictionary<string, string> Generic = new()
    {
        ["собор"] = "Cathedral", ["церковь"] = "Church", ["монастырь"] = "Monastery", ["башня"] = "Tower", ["мост"] = "Bridge",
        ["кремль"] = "Kremlin", ["ворота"] = "Gate", ["палата"] = "Chamber", ["звонница"] = "Belfry", ["часовня"] = "Chapel",
        ["музей"] = "Museum", ["памятник"] = "Monument", ["площадь"] = "Square", ["набережная"] = "Embankment", ["парк"] = "Park",
        ["улица"] = "Street", ["двор"] = "Court", ["дворище"] = "Court",
    };

    public static bool HasCyrillic(string? s) => s is not null && Cyrillic().IsMatch(s);

    [GeneratedRegex("[А-Яа-яЁё]")] private static partial Regex Cyrillic();

    static readonly Dictionary<char, string> Map = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d", ['е'] = "e", ['ё'] = "yo", ['ж'] = "zh", ['з'] = "z",
        ['и'] = "i", ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m", ['н'] = "n", ['о'] = "o", ['п'] = "p", ['р'] = "r",
        ['с'] = "s", ['т'] = "t", ['у'] = "u", ['ф'] = "f", ['х'] = "kh", ['ц'] = "ts", ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "shch",
        ['ъ'] = "", ['ы'] = "y", ['ь'] = "", ['э'] = "e", ['ю'] = "yu", ['я'] = "ya",
    };

    public static string Translit(string s)
    {
        var sb = new StringBuilder(s.Length + 8);
        for (int i = 0; i < s.Length; i++)
        {
            var ch = s[i];
            var lower = char.ToLowerInvariant(ch);
            if (!Map.TryGetValue(lower, out var lat)) { sb.Append(ch); continue; }
            if (lat.Length == 0) continue;
            if (char.IsUpper(ch))
            {

                bool nextUpper = i + 1 < s.Length && char.IsUpper(s[i + 1]);
                lat = nextUpper ? lat.ToUpperInvariant() : char.ToUpperInvariant(lat[0]) + lat[1..];
            }
            sb.Append(lat);
        }
        return sb.ToString().Replace('«', '"').Replace('»', '"').Replace('№', '#');
    }
}
