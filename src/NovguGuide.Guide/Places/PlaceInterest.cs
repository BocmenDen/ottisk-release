using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Places;

public static partial class PlaceInterest
{

    public static IReadOnlyList<ObjectCategory> Categories(Interest i) => i switch
    {
        Interest.Architecture => [ObjectCategory.Architecture, ObjectCategory.Temple, ObjectCategory.HistoricBuilding],
        Interest.HistoryPeople => [ObjectCategory.HistoricBuilding, ObjectCategory.Monument, ObjectCategory.Museum, ObjectCategory.Archaeology],
        Interest.Legends => [ObjectCategory.Temple, ObjectCategory.Monument, ObjectCategory.Archaeology],
        Interest.Art => [ObjectCategory.Temple, ObjectCategory.Museum],
        Interest.Traditions => [ObjectCategory.Temple, ObjectCategory.Museum],
        Interest.Museums => [ObjectCategory.Museum],
        _ => [],
    };

    public static string Label(Interest i, string language) => language == "en" ? i switch
    {
        Interest.Architecture => "architecture",
        Interest.HistoryPeople => "history and people",
        Interest.Legends => "legends",
        Interest.Art => "art",
        Interest.Curiosities => "curious facts",
        Interest.Traditions => "culture and traditions",
        Interest.Museums => "museums",
        _ => "",
    } : Label(i);

    public static string Label(Interest i) => i switch
    {
        Interest.Architecture => "архитектура",
        Interest.HistoryPeople => "история и люди",
        Interest.Legends => "легенды",
        Interest.Art => "искусство",
        Interest.Curiosities => "любопытные факты",
        Interest.Traditions => "культура и традиции",
        Interest.Museums => "музеи",
        _ => "",
    };

    public static Interest? FromKey(string key) => key.ToLowerInvariant() switch
    {
        "architecture" or "architecture_details" => Interest.Architecture,
        "history" or "people" or "war" or "historypeople" => Interest.HistoryPeople,
        "legends" => Interest.Legends,
        "icons" or "frescoes" or "art" or "iconsfrescoes" => Interest.Art,
        "curiosities" => Interest.Curiosities,
        "religion" or "daily_life" or "traditions" => Interest.Traditions,
        "museum" or "museums" => Interest.Museums,
        _ => null,
    };

    public static List<Interest> FromKeys(IEnumerable<string> keys) => keys.Select(FromKey).OfType<Interest>().Distinct().ToList();

    public static Interest? Match(CatalogItem c, IReadOnlyList<Interest> interests)
    {
        foreach (var i in interests)
            if (c.Object.Categories.Intersect(Categories(i)).Any()) return i;
        return null;
    }

    public static bool Fits(CatalogItem c, IReadOnlyList<Interest> interests) => interests.Count == 0
        ? c.Object.Categories.Contains(ObjectCategory.Temple) || c.Object.Categories.Contains(ObjectCategory.Monument)
        : Match(c, interests) is not null;

    public static HashSet<CatalogItem> Main(IReadOnlyCollection<CatalogItem> pool)
    {
        var take = Math.Max(3, pool.Count / 5);
        return pool.OrderByDescending(c => c.Significance ?? c.Popularity ?? 0).Take(take).ToHashSet();
    }

    public static string Reason(CatalogItem c, IReadOnlyList<Interest> interests, bool main, string language = "ru", string? about = null)
    {
        var en = language == "en";
        var kind = KindOf(c);
        var o = c.Object;

        var matching = interests.Where(i => PlaceValue.Match(c, [i]) > PlaceValue.NoMatch).OrderByDescending(i => PlaceValue.Match(c, [i])).ToList();
        var what = matching.Select(i => Confirmed(i, kind, about) ? What(i, kind, en) : null).FirstOrDefault(w => w is not null);

        if (kind == "building" && NameNoun(o.Name, en) is { } nn) what = nn;

        if (kind == "museum" && matching.Count > 0) what = MuseumWhat(about, en) ?? Noun(kind, en);
        var century = PlaceValue.Century(o.Built, en);
        var subject = what ?? (century is not null && kind == "temple" ? (en ? "a church" : "храм") : Noun(kind, en));

        if (century is not null && BuildingPhrase().IsMatch(subject))
            subject = en ? EnCentury(subject, century) : $"{subject} {century}";
        var n = Variant(o.Id);
        string[] mains = en
            ? ["one of the main sights nearby", "among the most notable places around", "a must-see in this part of town"]
            : ["одно из главных мест рядом", "из самых значимых мест вокруг", "стоит увидеть в этой части города"];
        string? qualifier = (PlaceValue.KnownSitelinks(o) ?? 0) >= 15 ? (en ? "one of the best-known sights of the city" : "одно из самых известных мест города")
            : o.Heritage is 1 or 2 ? (en ? "a heritage site of federal importance" : "памятник федерального значения")

            : main && century is null ? mains[n % mains.Length]
            : o.Heritage is 3 or 4 ? (en ? "a regional heritage site" : "памятник регионального значения")
            : null;
        if (what is null && qualifier is null && matching.Count == 0)
            return (en ? ["nearby, if you have time", "on the way, if time allows"] : new[] { "рядом, если будет время", "по пути, если останется время" })[n % 2];
        return qualifier is null ? subject : $"{subject} — {qualifier}";
    }

    static string EnCentury(string subject, string century)
    {
        var article = century.StartsWith("11") || century.StartsWith("18") || century.StartsWith("8") ? "an" : "a";
        var m = System.Text.RegularExpressions.Regex.Match(subject, @"\ban? (?:old |historic )?(church|building|fortress|monastery|monument)$");
        return m.Success ? subject[..m.Index] + $"{article} {century} {m.Groups[1].Value}" : $"{subject} ({century})";
    }

    static string? MuseumWhat(string? about, bool en)
    {
        if (about is null) return null;
        if (Frescoes().IsMatch(about)) return en ? "a collection of icons" : "собрание икон";
        if (System.Text.RegularExpressions.Regex.IsMatch(about, @"живопис|изобразительн|художествен|картин|painting|fine art|art museum|gallery", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return en ? "an art collection" : "художественное собрание";
        if (System.Text.RegularExpressions.Regex.IsMatch(about, @"истори|археолог|краевед|history|historical|archaeolog", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return en ? "an exhibition on local history" : "экспозиция об истории края";
        return null;
    }

    static bool Confirmed(Interest i, string kind, string? about) => (i, kind) switch
    {
        (Interest.Art, _) => about is not null && Frescoes().IsMatch(about),
        (Interest.Legends, _) => about is not null && Legend().IsMatch(about),
        _ => true,
    };

    [System.Text.RegularExpressions.GeneratedRegex(@"фреск|роспис|иконостас|икон[аыуе]?\b|fresco|mural|iconostas|\bicons?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex Frescoes();
    [System.Text.RegularExpressions.GeneratedRegex(@"предани|легенд|сказани|чудотвор|legend", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex Legend();

    public static string? NameNoun(string name, bool en = false) =>
        System.Text.RegularExpressions.Regex.IsMatch(name, "башн", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? (en ? "a tower" : "башня")
        : System.Text.RegularExpressions.Regex.IsMatch(name, @"ворот|врат[аы]?", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? (en ? "a gate" : "ворота")
        : System.Text.RegularExpressions.Regex.IsMatch(name, "звонниц|колоколь", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? (en ? "a belfry" : "звонница")
        : null;

    [System.Text.RegularExpressions.GeneratedRegex(@"(храма|здания|крепости|монастыря|памятник|храм|башня|ворота|звонница|church|building|fortress|monastery|ensemble|monument|tower|gate|belfry)$")]
    private static partial System.Text.RegularExpressions.Regex BuildingPhrase();

    public static string KindOf(CatalogItem c) => c.Object.Categories.Contains(ObjectCategory.Viewpoint) ? "viewpoint" : c.Object.KindHint ?? c.Object.Categories.Where(x => x != ObjectCategory.Other).Select(x => x switch
    {
        ObjectCategory.Temple => "temple", ObjectCategory.Museum => "museum", ObjectCategory.Monument => "monument",
        ObjectCategory.Architecture or ObjectCategory.HistoricBuilding => "building", ObjectCategory.Archaeology => "archaeology",
        ObjectCategory.Viewpoint => "viewpoint", ObjectCategory.PublicSpace => "square", _ => "place",
    }).FirstOrDefault() ?? "place";

    static int Variant(string id) { var h = 0; foreach (var ch in id) h = (h * 31 + ch) & 0x7fffffff; return h; }

    public static string Noun(string kind, bool en) => en ? kind switch
    {
        "temple" => "a historic church", "museum" => "a museum", "monument" => "a monument", "building" => "a historic building",
        "archaeology" => "an archaeological site", "viewpoint" => "a viewpoint", "fortress" => "a fortress", "monastery" => "a monastery",
        "square" => "a city square", _ => "a notable place",
    } : kind switch
    {
        "temple" => "старинный храм", "museum" => "музей", "monument" => "памятник", "building" => "историческое здание",
        "archaeology" => "место раскопок", "viewpoint" => "видовое место", "fortress" => "крепость", "monastery" => "монастырь",
        "square" => "городская площадь", _ => "заметное место",
    };

    static string What(Interest i, string kind, bool en) => (i, kind) switch
    {
        (Interest.Architecture, "temple") => en ? "the forms and masonry of an old church" : "формы и кладка старинного храма",
        (Interest.Architecture, "fortress") => en ? "fortress walls and towers" : "стены и башни крепости",
        (Interest.Architecture, "monastery") => en ? "a monastery ensemble" : "ансамбль монастыря",
        (Interest.Architecture, _) => en ? "architecture of a historic building" : "архитектура исторического здания",
        (Interest.HistoryPeople, "museum") => en ? "an exhibition on the city's history" : "экспозиция об истории города",
        (Interest.HistoryPeople, "monument") => en ? "a memorial to people and events" : "память о людях и событиях",
        (Interest.HistoryPeople, "archaeology") => en ? "excavations and traces of the old city" : "раскопки и следы древнего города",
        (Interest.HistoryPeople, "fortress") => en ? "where the city's history was made" : "место, где вершилась история города",
        (Interest.HistoryPeople, _) => en ? "a historic building" : "историческое здание",
        (Interest.Legends, "temple") => en ? "a church with legends" : "храм, о котором сложены предания",
        (Interest.Legends, "archaeology") => en ? "an ancient site with legends" : "древнее место с преданиями",
        (Interest.Legends, _) => en ? "a place with stories and legends" : "место с историями и преданиями",
        (Interest.Art, "museum") => en ? "a collection of icons" : "собрание икон",
        (Interest.Art, "temple") => en ? "frescoes and icons of the church" : "росписи и иконы храма",
        (Interest.Art, _) => en ? "frescoes and icons inside" : "росписи и иконы внутри",
        (Interest.Traditions, "temple") => en ? "a church and its traditions" : "храм и его традиции",
        (Interest.Traditions, "monastery") => en ? "a monastery and its way of life" : "монастырь и его уклад",
        (Interest.Traditions, "museum") => en ? "a museum exhibition" : "музейная экспозиция",
        (Interest.Museums, _) => en ? "a museum exhibition" : "музейная экспозиция",
        _ => en ? "matches your interest" : "по вашему интересу",
    };

    public static int Level(int rank, int count)
    {
        var n3 = count >= 6 ? 3 : 2;
        return rank < n3 ? 3 : rank < n3 + 3 ? 2 : 1;
    }
}
