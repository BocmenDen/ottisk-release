using System.Text.RegularExpressions;
using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Places;

public static partial class PlaceValue
{

    public static Func<ObjectRef, int?>? SitelinksLookup { get; set; }

    public static Func<ObjectRef, int?>? ViewsLookup { get; set; }

    public static Func<string, string?>? PhotoLookup { get; set; }

    public static bool IsBare(CatalogItem c) => c.Object.Thumbnail is null && Sitelinks(c.Object) is null && PhotoLookup?.Invoke(c.Object.Id) is null
        && !c.Object.SourceRefs.Any(r => r.StartsWith("wikidata:") || r.StartsWith("wikipedia:"));

    static int? Sitelinks(ObjectRef o) => o.Sitelinks ?? SitelinksLookup?.Invoke(o);
    static int? Views(ObjectRef o) => ViewsLookup?.Invoke(o);
    public static int? KnownSitelinks(ObjectRef o) => Sitelinks(o);

    public static double Significance(CatalogItem c)
    {
        var tags = c.Significance ?? c.Popularity ?? 0.5;

        double? fame = Sitelinks(c.Object) is { } n ? Math.Clamp(Math.Log(1 + Math.Max(0, n - 1)) / Math.Log(40), 0, 1) : null;

        double? read = Views(c.Object) is { } v ? Math.Clamp(Math.Log10(1 + v) / 4.5, 0, 1) : null;
        var s = (fame, read) switch
        {
            ({ } f, { } r) => 0.4 * tags + 0.3 * f + 0.3 * r,
            ({ } f, null) => 0.55 * tags + 0.45 * f,
            (null, { } r) => 0.6 * tags + 0.4 * r,
            _ => tags,
        };
        if (c.Object.Heritage is 1 or 2) s += 0.05;
        return Math.Round(Math.Clamp(s, 0.05, 1), 3);
    }

    public static double Match(CatalogItem c, IReadOnlyList<Interest> interests)
    {

        if (interests.All(i => i == Interest.Curiosities)) return 1;
        var kind = PlaceInterest.KindOf(c);
        if (interests.Contains(Interest.Museums) && Strength(Interest.Museums, kind, c.Object.Categories, c.Object.Name) >= 1) return 1;
        double best = NoMatch;
        for (int i = 0; i < interests.Count; i++)
            best = Math.Max(best, (i == 0 ? 1 : 0.85) * Strength(interests[i], kind, c.Object.Categories, c.Object.Name));
        return best;
    }

    public const double NoMatch = 0.2;

    static double Strength(Interest i, string kind, IReadOnlyList<ObjectCategory> cats, string name) => i switch
    {
        Interest.Art => kind switch { "temple" => 1, "monastery" => 0.9, "museum" => 0.8, _ => cats.Contains(ObjectCategory.Temple) ? 0.9 : 0 },
        Interest.Architecture => kind switch { "temple" or "fortress" or "monastery" => 1, "building" => 0.8, _ => cats.Contains(ObjectCategory.Architecture) ? 0.8 : 0 },
        Interest.Museums => kind == "museum" ? (NotForVisitors().IsMatch(name) ? 0 : 1) : cats.Contains(ObjectCategory.Museum) ? 0.45 : 0,
        Interest.HistoryPeople => kind switch { "museum" or "fortress" or "archaeology" => 1, "monument" or "monastery" => 0.8, "building" => 0.6, _ => 0 },
        Interest.Legends => kind switch { "monastery" => 1, "temple" or "archaeology" => 0.8, "monument" or "fortress" => 0.6, _ => 0 },
        Interest.Traditions => kind switch { "temple" or "monastery" => 1, "museum" => 0.8, _ => cats.Contains(ObjectCategory.Temple) ? 0.9 : 0 },
        _ => 0,
    };

    public static bool IsTrifle(CatalogItem c) => PlaceInterest.KindOf(c) is "monument" or "place"
        && ((c.Significance ?? c.Popularity ?? 0.5) < 0.3

            || (c.Object.Heritage is null && Sitelinks(c.Object) is < 3 && (Views(c.Object) ?? 0) < 1500));

    public static bool MinorView(CatalogItem c) => PlaceInterest.KindOf(c) == "viewpoint" && !c.Object.SourceRefs.Any(r => r.StartsWith("wikidata:"));

    const double MuseumBoost = 2;

    public static bool WantedMuseum(CatalogItem c, IReadOnlyList<Interest> interests) => interests.Contains(Interest.Museums)
        && Strength(Interest.Museums, PlaceInterest.KindOf(c), c.Object.Categories, c.Object.Name) >= 1;

    public static double Value(CatalogItem c, IReadOnlyList<Interest> interests) =>
        Math.Round(Significance(c) * Match(c, interests) * (WantedMuseum(c, interests) ? MuseumBoost : 1), 4);

    [GeneratedRegex(@"архив|библиотек|культурн\w* центр|дом культуры|archive|library|cultural cent", RegexOptions.IgnoreCase)]
    private static partial Regex NotForVisitors();

    public static int Level(CatalogItem c, IReadOnlyList<Interest> interests)
    {
        if (IsBare(c)) return 1;
        var sig = Significance(c);
        var match = Match(c, interests);
        if (match >= 0.8 && sig >= 0.7) return 3;
        if (match >= 0.5 && sig >= 0.45 || match < 0.5 && sig >= 0.85) return 2;
        return 1;
    }

    public static int VisitMinutes(CatalogItem c, bool withKids = false)
    {
        var kind = PlaceInterest.KindOf(c);
        var sig = Significance(c);
        var big = Cathedral().IsMatch(c.Object.Name) || (Sitelinks(c.Object) ?? 0) >= 8;
        int m = kind switch
        {
            "museum" => sig >= 0.7 ? 60 : 40,
            "fortress" or "monastery" => sig >= 0.8 ? 45 : 30,
            "temple" => big ? (sig >= 0.8 ? 20 : 15) : 10,
            "archaeology" => 10,
            "building" => 8,
            "monument" or "viewpoint" or "square" => 5,
            _ => 5,
        };
        if (withKids && kind == "museum") m = m * 2 / 3;
        return m;
    }

    [GeneratedRegex(@"собор|лавра|cathedral", RegexOptions.IgnoreCase)] private static partial Regex Cathedral();

    public static string? Century(string? built, bool en = false)
    {
        if (string.IsNullOrWhiteSpace(built)) return null;
        int? c = null;
        var m = Regex.Match(built, @"(?<!\d)(\d{3,4})(?!\d)");
        if (m.Success) c = (int.Parse(m.Value) - 1) / 100 + 1;
        else if (Regex.Match(built, @"^\s*C(\d{1,2})\b", RegexOptions.IgnoreCase) is { Success: true } cm) c = int.Parse(cm.Groups[1].Value);
        if (c is not (>= 9 and <= 21)) return null;
        string[] roman = ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII", "XIII", "XIV", "XV", "XVI", "XVII", "XVIII", "XIX", "XX", "XXI"];
        if (!en) return roman[c.Value] + " века";
        var suffix = c.Value % 10 == 1 && c.Value != 11 ? "st" : c.Value % 10 == 2 && c.Value != 12 ? "nd" : c.Value % 10 == 3 && c.Value != 13 ? "rd" : "th";
        return $"{c.Value}{suffix}-century";
    }
}
