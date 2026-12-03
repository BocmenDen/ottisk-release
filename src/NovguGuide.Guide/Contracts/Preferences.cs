using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Contracts;

public enum NarrativeStyle { Story, Facts, Academic, Kids }
public enum TextLength { Short, Medium, Detailed }
public enum Complexity { Simple, Standard, Advanced }
public enum DateDensity { Minimal, Key, Detailed }
public enum LegendDensity { None, Low, Medium, High }
public enum TimelineImageMode { None, ArchivalOnly, ArchivalOrReconstruction }
public enum Popularity { Any, Popular, HiddenGems }
public enum QuizDifficulty { Easy, Medium, Hard }

public enum Transport { Walk, Bike, Car }

public enum Interest { Architecture, HistoryPeople, Legends, Art, Curiosities, Traditions, Museums }

public enum Presentation { Story, Brief }

public sealed class TopicWeights
{
    public double History { get; set; } = 3;
    public double Legends { get; set; } = 3;
    public double Architecture { get; set; } = 3;
    public double Culture { get; set; } = 3;
    public double Archaeology { get; set; } = 3;
    public double People { get; set; } = 3;
    public double Curiosities { get; set; } = 3;

    public double Get(Topic t) => t switch
    {
        Topic.History => History, Topic.Legends => Legends, Topic.Architecture => Architecture, Topic.Culture => Culture,
        Topic.Archaeology => Archaeology, Topic.People => People, Topic.Curiosities => Curiosities, _ => 3,
    };

    public IEnumerable<(string Name, double Value)> All() =>
    [
        ("history", History), ("legends", Legends), ("architecture", Architecture), ("culture", Culture),
        ("archaeology", Archaeology), ("people", People), ("curiosities", Curiosities),
    ];
}

public sealed class Preferences
{
    public string Language { get; set; } = "ru";
    public List<ObjectCategory> ObjectCategories { get; set; } = [];

    TopicWeights _topicWeights = new();
    NarrativeStyle _narrativeStyle = NarrativeStyle.Story;
    TextLength _textLength = TextLength.Medium;
    Complexity _complexity = Complexity.Standard;
    LegendDensity _legendDensity = LegendDensity.Medium;
    public TopicWeights TopicWeights { get => _topicWeights; set { _topicWeights = value; Explicit.Add(nameof(TopicWeights)); } }
    public NarrativeStyle NarrativeStyle { get => _narrativeStyle; set { _narrativeStyle = value; Explicit.Add(nameof(NarrativeStyle)); } }
    public TextLength TextLength { get => _textLength; set { _textLength = value; Explicit.Add(nameof(TextLength)); } }
    public Complexity Complexity { get => _complexity; set { _complexity = value; Explicit.Add(nameof(Complexity)); } }
    public DateDensity DateDensity { get; set; } = DateDensity.Key;
    public LegendDensity LegendDensity { get => _legendDensity; set { _legendDensity = value; Explicit.Add(nameof(LegendDensity)); } }
    public bool IncludeTimeline { get; set; } = true;
    public TimelineImageMode TimelineImageMode { get; set; } = TimelineImageMode.ArchivalOnly;
    public int TimelineMaxEvents { get; set; } = 5;
    public Popularity Popularity { get; set; } = Popularity.Any;
    public int RoutePointCount { get; set; } = 5;
    public bool AvoidViewed { get; set; } = true;
    public bool AvoidPreviousRoutePoints { get; set; } = true;
    public int WalkingRadiusMeters { get; set; } = 3000;
    public int? MaxWalkingMinutes { get; set; }

    public Transport? Transport { get; set; }

    public int? TimeBudgetMinutes { get; set; }

    public List<Interest> Interests { get; set; } = [];

    public Presentation? Presentation { get; set; }

    public bool WithKids { get; set; }

    public bool StepFree { get; set; }
    public QuizDifficulty QuizDifficulty { get; set; } = QuizDifficulty.Medium;

    internal void TextLengthDerived(TextLength v) => _textLength = v;
    internal void NarrativeStyleDerived(NarrativeStyle v) => _narrativeStyle = v;
    internal void ComplexityDerived(Complexity v) => _complexity = v;
    internal void LegendDensityDerived(LegendDensity v) => _legendDensity = v;
    internal void TopicWeightsDerived(TopicWeights v) => _topicWeights = v;

    [System.Text.Json.Serialization.JsonIgnore]
    public HashSet<string> Explicit { get; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public List<ObjectCategory> PreferredCategories { get; set; } = [];

    public Preferences Clone()
    {
        var c = (Preferences)MemberwiseClone();
        c.PreferredCategories = [.. PreferredCategories];
        return c;
    }

    public (int Min, int Max) WordBudget => TextLength switch
    {
        TextLength.Short => (100, 180),
        TextLength.Detailed => (450, 800),
        _ => (200, 400),
    };
}

public static partial class PreferenceRules
{
    public const double TopicWeightMin = 0, TopicWeightMax = 5;
    public const int TimelineMaxEventsMin = 1, TimelineMaxEventsMax = 12;
    public const int RoutePointCountMin = 1, RoutePointCountMax = 20;
    public const int WalkingRadiusMin = 100, WalkingRadiusMax = 20000;
    public const int MaxWalkingMinutesMin = 5, MaxWalkingMinutesMax = 480;
    public const int TimeBudgetMin = 15, TimeBudgetMax = 600;

    public static Dictionary<string, string[]> Validate(Preferences? p, string prefix = "preferences")
    {
        var errors = new Dictionary<string, string[]>();
        if (p is null) return errors;
        void Add(string field, string message) => errors[$"{prefix}.{field}"] = [message];

        if (string.IsNullOrWhiteSpace(p.Language) || !Bcp47Re().IsMatch(p.Language)) Add("language", "Ожидается тег BCP 47, например ru или en-US.");
        if (p.TopicWeights is null) Add("topicWeights", "Поле не может быть null.");
        else
            foreach (var (name, value) in p.TopicWeights.All())
                if (double.IsNaN(value) || value < TopicWeightMin || value > TopicWeightMax)
                    Add($"topicWeights.{name}", $"Допустимо {TopicWeightMin}..{TopicWeightMax}.");
        if (p.ObjectCategories is null) Add("objectCategories", "Поле не может быть null.");
        else if (p.ObjectCategories.Distinct().Count() != p.ObjectCategories.Count) Add("objectCategories", "Категории не должны повторяться.");
        if (p.TimelineMaxEvents is < TimelineMaxEventsMin or > TimelineMaxEventsMax) Add("timelineMaxEvents", $"Допустимо {TimelineMaxEventsMin}..{TimelineMaxEventsMax}.");
        if (p.RoutePointCount is < RoutePointCountMin or > RoutePointCountMax) Add("routePointCount", $"Допустимо {RoutePointCountMin}..{RoutePointCountMax}.");
        if (p.WalkingRadiusMeters is < WalkingRadiusMin or > WalkingRadiusMax) Add("walkingRadiusMeters", $"Допустимо {WalkingRadiusMin}..{WalkingRadiusMax}.");
        if (p.MaxWalkingMinutes is { } m && m is < MaxWalkingMinutesMin or > MaxWalkingMinutesMax) Add("maxWalkingMinutes", $"Допустимо {MaxWalkingMinutesMin}..{MaxWalkingMinutesMax} или null.");
        if (p.TimeBudgetMinutes is { } tb && tb is < TimeBudgetMin or > TimeBudgetMax) Add("timeBudgetMinutes", $"Допустимо {TimeBudgetMin}..{TimeBudgetMax} или null.");
        if (p.Interests is null) Add("interests", "Поле не может быть null.");
        else if (p.Interests.Count > 2 || p.Interests.Distinct().Count() != p.Interests.Count) Add("interests", "Выберите 1–2 разных интереса.");
        return errors;
    }

    [GeneratedRegex(@"^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$")]
    private static partial Regex Bcp47Re();
}
