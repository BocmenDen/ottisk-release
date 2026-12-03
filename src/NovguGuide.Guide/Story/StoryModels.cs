using System.Text.Json.Serialization;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Story;

public enum StoryObjectType { Church, Museum, Monument, Monastery, Civil, Fortress, Archaeology, Minor }

public sealed class StoryObject
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Aliases { get; set; } = [];
    public StoryObjectType Type { get; set; } = StoryObjectType.Minor;
    public string City { get; set; } = "Великий Новгород";

    public string? WikipediaTitle { get; set; }
    public GeoPoint? Location { get; set; }

    public string? Hint { get; set; }

    public string? Place { get; set; }

    public ObjectRef ToRef() => new()
    {
        Id = Id, Name = Name, Aliases = [.. Aliases], Location = Location,
        SourceRefs = WikipediaTitle is null ? [] : [$"wikipedia:ru:{WikipediaTitle}"],
    };
}

public sealed class StoryProfile
{

    public List<string> Interests { get; set; } = [];

    public List<string> PlaceKeys { get; set; } = [];
    public string? Wish { get; set; }

    public string Style { get; set; } = "guide";

    public string Depth { get; set; } = "medium";

    public string Knowledge { get; set; } = "novice";

    public string Legends { get; set; } = "some";
    public bool WithChild { get; set; }
    public int? ChildAge { get; set; }
    public string Language { get; set; } = "ru";
    public List<string> SeenFactIds { get; set; } = [];

    public string Key() => $"{string.Join("+", Interests)}|{string.Join("+", PlaceKeys)}|{Wish}|{Style}|{Depth}|{Knowledge}|{Legends}|{WithChild}|{ChildAge}|{Language}";
}

public sealed class CachedPage
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string Query { get; set; } = "";
    public double SearchScore { get; set; }
    public bool IsWikipedia { get; set; }
    public DateTimeOffset FetchedAt { get; set; }

    public List<string> Windows { get; set; } = [];
}

public sealed class ObjectSourceCache
{
    public string ObjectId { get; set; } = "";
    public List<string> Queries { get; set; } = [];

    public List<string> CoveredInterests { get; set; } = [];
    public List<CachedPage> Pages { get; set; } = [];
    public DateTimeOffset UpdatedAt { get; set; }

    public Dictionary<string, DateTimeOffset> RetryAt { get; set; } = [];
}

public sealed record StoryFragment(int N, string Url, string Title, string Text);

public sealed class KnowledgeSubject
{
    public string Name { get; set; } = "";
    public List<string> Aliases { get; set; } = [];

    public string Type { get => type; set => type = SubjectType.Normalize(value); }
    string type = "other";

    public string Preservation { get; set; } = "unknown";

    public string Location { get; set; } = "";
    public string Date { get; set; } = "";
    public List<int> SourceIds { get; set; } = [];
}

public sealed class KnowledgeFact
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";

    public string Certainty { get; set; } = "fact";
    public List<int> SourceIds { get; set; } = [];
}

public sealed class KnowledgeEvent
{
    public string Date { get; set; } = "";
    public int? Year { get; set; }
    public string Text { get; set; } = "";

    public string Certainty { get; set; } = "fact";
    public List<int> SourceIds { get; set; } = [];
}

public sealed class KnowledgeConflict
{
    public string Topic { get; set; } = "";
    public string Description { get; set; } = "";
    public List<int> SourceIds { get; set; } = [];
}

public sealed class KnowledgeConcept
{

    public string Concept { get; set; } = "";

    public string Status { get; set; } = "unknown";
    public string Value { get; set; } = "";
    public List<int> SourceIds { get; set; } = [];
}

public sealed class ObjectKnowledge
{
    public string ObjectId { get; set; } = "";

    public List<string> SourceUrls { get; set; } = [];
    public List<KnowledgeSubject> Subjects { get; set; } = [];
    public List<KnowledgeFact> Facts { get; set; } = [];
    public List<KnowledgeEvent> Events { get; set; } = [];
    public List<KnowledgeFact> Traditions { get; set; } = [];
    public List<KnowledgeConflict> Conflicts { get; set; } = [];
    public List<KnowledgeConcept> Basics { get; set; } = [];

    public List<StoryFragment> Sources { get; set; } = [];
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class StoryStep
{
    public string Id { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Title { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Gist { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? Anchors { get; set; }
    public string Text { get; set; } = "";
    public List<string> Topics { get; set; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Focus { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? Look { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Question { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? QuestionAnswer { get; set; }

    public string Status { get; set; } = "provisional";
    public List<StoryMedia> Media { get; set; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<StoryExtra>? Extras { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Block { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Form { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ForWhom { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<StoryBlockItem>? Items { get; set; }
}

public sealed class StoryIssue
{
    public string StepId { get; set; } = "";
    public string Sentence { get; set; } = "";

    public string Kind { get; set; } = "";
    public string Detail { get; set; } = "";
    public bool Critical { get; set; }

    [JsonIgnore] public string Original { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? FixedTo { get; set; }
}

public sealed class StoryRepair
{
    public string StepId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Before { get; set; } = "";
    public string After { get; set; } = "";
}

public sealed class StoryMedia
{
    public string Subject { get; set; } = "";
    public string? Url { get; set; }
    public string? PageUrl { get; set; }
    public string Caption { get; set; } = "";
    public string Source { get; set; } = "";

    public string Match { get; set; } = "probable";
    public string? License { get; set; }
}

public sealed class StoryTimelineItem
{
    public string Date { get; set; } = "";
    public string Text { get; set; } = "";

    public string Certainty { get; set; } = "fact";
    public List<int> SourceIds { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StoryMedia? OldPhoto { get; set; }
}

public sealed class StoryResult
{

    [System.Text.Json.Serialization.JsonIgnore] public List<PoolPhoto> Pool { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public HashSet<string> VisualBlocks { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore] public ObjectKnowledge? Knowledge { get; set; }
    public string ObjectId { get; set; } = "";
    public string ObjectName { get; set; } = "";
    public string Variant { get; set; } = "";
    public string ProfileName { get; set; } = "";
    public StoryProfile Profile { get; set; } = new();
    public List<StoryStep> Steps { get; set; } = [];
    public List<StoryFragment> Fragments { get; set; } = [];
    public List<StoryIssue> Issues { get; set; } = [];

    public List<StoryRepair> Repairs { get; set; } = [];
    public List<StoryTimelineItem> Timeline { get; set; } = [];
    public List<KnowledgeFact> ExtraFacts { get; set; } = [];
    public List<StoryMedia> Gallery { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<StoryRoute>? Routes { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StoryMedia? Cover { get; set; }
    public List<string> Warnings { get; set; } = [];
    public List<string> Queries { get; set; } = [];
    public Dictionary<string, double> Timings { get; set; } = [];
    public int LlmCalls { get; set; }
    public int TavilyCredits { get; set; }
    public bool SourcesFromCache { get; set; }
    public bool KnowledgeFromCache { get; set; }
    public string Model { get; set; } = "";
    public int Words { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StoryHeader? Header { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Essence { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<StoryNearby>? Nearby { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StoryBlockPlan? BlockPlan { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Note { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Raw { get; set; }
}

public sealed class StoryHeader
{
    public string Title { get; set; } = "";
    public string Type { get; set; } = "";

    public string Date { get; set; } = "";

    public string Status { get; set; } = "";
    public string Address { get; set; } = "";
    public string Website { get; set; } = "";
    public double? Lat { get; set; }
    public double? Lon { get; set; }

    public string Source { get; set; } = "";
}

public sealed class StoryNearby
{
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public int Meters { get; set; }
    public string See { get; set; } = "";
    public string? SourceUrl { get; set; }
    public string? Photo { get; set; }
}

public sealed class StoryExtra
{

    public string Type { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Text { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Who { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Value { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Caption { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? LeftTitle { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Left { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RightTitle { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Right { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<StoryExtraItem>? Items { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Answer { get; set; }
    public List<int> SourceIds { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StoryMedia? Then { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StoryMedia? Now { get; set; }
}

public sealed class StoryExtraItem
{
    public string Date { get; set; } = "";
    public string Text { get; set; } = "";
}
