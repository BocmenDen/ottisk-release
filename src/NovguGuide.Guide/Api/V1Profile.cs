using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Api;

public sealed record Profile(IReadOnlyList<Interest> Interests, string Style, string Depth, Transport Transport, int TimeBudgetMinutes, string Language)
{

    public bool WithChild => Style == "kids";

    public static readonly string[] InterestKeys = ["architecture", "historyPeople", "legends", "art", "curiosities", "traditions", "museums"];

    IEnumerable<Interest> StoryInterests => Interests.Where(i => i != Interest.Museums);
    public static readonly string[] Styles = ["basic", "guide", "kids", "art", "chronicle"];
    public static readonly string[] Depths = ["short", "medium", "detailed"];
    public static readonly string[] Transports = ["walk", "car"];
    public static readonly string[] Languages = ["ru", "en"];

    public static Profile From(ProfileV1? p, int? routeBudgetMinutes = null)
    {
        p ??= new();
        if (p.Language is "en" or "ru") V1Lang.Set(p.Language);
        var errors = new Dictionary<string, string[]>();
        var interests = new List<Interest>();
        foreach (var key in p.Interests ?? [])
        {

            if (string.Equals(key, "viewsPhoto", StringComparison.OrdinalIgnoreCase)) continue;
            var i = string.Equals(key, "iconsFrescoes", StringComparison.OrdinalIgnoreCase) ? "art" : key;
            var idx = Array.FindIndex(InterestKeys, k => k.Equals(i, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) errors["profile.interests"] = [$"Допустимо: {string.Join(", ", InterestKeys)}."];
            else if (!interests.Contains((Interest)idx)) interests.Add((Interest)idx);
        }
        if (interests.Count > 2) errors["profile.interests"] = ["Не больше двух интересов."];

        if (p.Museums == true && !interests.Contains(Interest.Museums)) interests.Add(Interest.Museums);
        string Pick(string? v, string[] allowed, string def, string field)
        {
            if (v is null) return def;
            var hit = allowed.FirstOrDefault(a => a.Equals(v, StringComparison.OrdinalIgnoreCase));
            if (hit is null) errors[$"profile.{field}"] = [$"Допустимо: {string.Join(", ", allowed)}."];
            return hit ?? def;
        }
        var style = Pick(p.Style, Styles, "guide", "style");
        if (p.WithChild == true) style = "kids";
        if (language0(p) == "en" && style == "chronicle") style = "guide";
        var depth = Pick(p.Depth, Depths, "medium", "depth");
        var transport = Pick(p.Transport, Transports, "walk", "transport");
        var language = Pick(p.Language, Languages, "ru", "language");
        var budget = routeBudgetMinutes ?? p.TimeBudgetMinutes ?? 60;
        if (budget is < 15 or > 600) errors["profile.timeBudgetMinutes"] = ["От 15 до 600 минут."];
        if (errors.Count > 0) throw new GuideValidationException("Профиль заполнен неверно.", errors);
        return new(interests, style, depth, Enum.Parse<Transport>(transport, true), budget, language);
    }

    public static (string Main, string Second) StoryTopics(Interest i) => i switch
    {
        Interest.Architecture => ("architecture", "architecture_details"),
        Interest.HistoryPeople => ("creation", "people"),
        Interest.Legends => ("legends", "curiosities"),
        Interest.Art => ("icons", "frescoes"),
        Interest.Curiosities => ("curiosities", "curiosities"),
        Interest.Traditions => ("religion", "daily_life"),
        _ => ("museum", "creation"),
    };

    static string language0(ProfileV1 p) => string.Equals(p.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";

    public static string InterestLabel(Interest i, string language) =>
        ProfileLabels.Get(i switch { Interest.Art => "interestArt", Interest.Museums => "museums", _ => InterestKeys[(int)i] }, language);

    public string? ForYou(string? forWhom)
    {
        if (string.IsNullOrWhiteSpace(forWhom)) return null;
        var m = System.Text.RegularExpressions.Regex.Match(forWhom, "интерес «([^»]+)»");
        string? topic = m.Success ? StoryBlocks.InterestName.FirstOrDefault(kv => kv.Value == m.Groups[1].Value).Key ?? m.Groups[1].Value : null;
        if (topic is null && forWhom.Contains("предания") && Interests.Contains(Interest.Legends)) topic = "legends";
        if (topic is null) return null;

        foreach (var i in StoryInterests)
            if (StoryTopics(i).Main == topic) return InterestLabel(i, Language);
        foreach (var i in StoryInterests)
            if (StoryTopics(i).Second == topic) return InterestLabel(i, Language);
        return PlaceInterest.FromKey(topic) is { } any && any != Interest.Museums ? InterestLabel(any, Language) : null;
    }

    static List<string> Topics(IEnumerable<Interest> interests) =>
        interests.Select(i => StoryTopics(i).Main).Concat(interests.Select(i => StoryTopics(i).Second)).Distinct().Take(3).ToList();

    public StoryProfile ToStory(IEnumerable<string>? seenFactIds) => new()
    {
        Interests = Topics(StoryInterests),
        PlaceKeys = Topics(Interests),

        Style = Style,
        Depth = Depth,
        WithChild = WithChild,
        Legends = Interests.Contains(Interest.Legends) ? "more" : "some",
        Language = Language,
        SeenFactIds = seenFactIds?.ToList() ?? [],
    };

    public Preferences ToPreferences() => new()
    {
        Language = Language,
        Interests = [.. Interests],
        Transport = Transport,
        TimeBudgetMinutes = TimeBudgetMinutes,
        WithKids = WithChild,
    };
}
