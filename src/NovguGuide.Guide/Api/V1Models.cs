using System.Text.Json.Serialization;

namespace NovguGuide.Guide.Api;

public sealed class ProfileV1
{
    public List<string>? Interests { get; set; }

    public bool? Museums { get; set; }
    public string? Style { get; set; }
    public string? Depth { get; set; }

    public bool? WithChild { get; set; }
    public string? Transport { get; set; }
    public int? TimeBudgetMinutes { get; set; }
    public string? Language { get; set; }
}

public sealed class SeenV1
{
    public List<string>? ObjectIds { get; set; }
    public List<string>? FactIds { get; set; }
}

public sealed class StoryRequestV1
{
    public string? ObjectId { get; set; }
    public ProfileV1? Profile { get; set; }
    public SeenV1? Seen { get; set; }
}

public sealed class LatLonV1
{
    public double? Lat { get; set; }
    public double? Lon { get; set; }
}

public sealed class RouteRequestV1
{
    public LatLonV1? Origin { get; set; }
    public ProfileV1? Profile { get; set; }
    public SeenV1? Seen { get; set; }

    public List<string>? Include { get; set; }

    public int? TimeBudgetMinutes { get; set; }
}

public sealed class RouteSuggestRequestV1
{
    public LatLonV1? Origin { get; set; }
    public ProfileV1? Profile { get; set; }
    public SeenV1? Seen { get; set; }

    public List<string>? MustInclude { get; set; }

    public int? TimeBudgetMinutes { get; set; }
}

public sealed class StartsRequestV1
{
    public LatLonV1? Origin { get; set; }
    public ProfileV1? Profile { get; set; }
    public SeenV1? Seen { get; set; }
}

public sealed record TimeSpanV1(string Open, string Close);

public sealed class HoursV1
{

    public Dictionary<string, List<TimeSpanV1>?>? Week { get; set; }
    public List<string> Exceptions { get; set; } = [];
    public string Text { get; set; } = "";

    public string Source { get; set; } = "openstreetmap";
    public string? Url { get; set; }
    public string? CheckedAt { get; set; }
}

public sealed class PlaceV1
{
    public string Id { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? Confidence { get; set; }
    public string Name { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Hint { get; set; }

    public string Kind { get; set; } = "place";
    public double? Lat { get; set; }
    public double? Lon { get; set; }
    public string? Address { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public string? Area { get; set; }
    public string? Photo { get; set; }
    public string? Website { get; set; }
    public HoursV1? Hours { get; set; }

    public string? About { get; set; }
}

public sealed class PhotoV1
{
    public string Url { get; set; } = "";
    public string? Page { get; set; }
    public string? Caption { get; set; }
    public string? Author { get; set; }
    public string? License { get; set; }
    public int? Year { get; set; }
    public bool Verified { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<MarkV1>? Marks { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Thumb { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Width { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Height { get; set; }
}

public sealed class MarkV1
{
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }
    public string Label { get; set; } = "";
}

public sealed class GalleryItemV1
{

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Year { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Caption { get; set; }
    public PhotoV1 Photo { get; set; } = new();
}

public sealed class RecognizeResultV1
{

    public string Status { get; set; } = "not_found";
    public List<PlaceV1> Candidates { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Source { get; set; }
}

public sealed class ObjectsResultV1
{
    public List<PlaceV1> Objects { get; set; } = [];

    public bool Pending { get; set; }
}

public sealed class StoryObjectV1
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Type { get; set; }
    public string? Built { get; set; }
    public string? Status { get; set; }
    public string? Address { get; set; }
    public string? Website { get; set; }
    public double? Lat { get; set; }
    public double? Lon { get; set; }
}

public sealed class BlockItemV1
{
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public string? Date { get; set; }
    public string? Value { get; set; }
    public string? Answer { get; set; }

    public string Mark { get; set; } = "fact";
    public PhotoV1? Photo { get; set; }
}

public sealed class ExtraV1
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

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Answer { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public PhotoV1? Then { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public PhotoV1? Now { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Title { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<GalleryItemV1>? Items { get; set; }
}

public sealed class BlockV1
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string? ForYou { get; set; }

    public string Form { get; set; } = "text";
    public string Text { get; set; } = "";
    public List<string> Look { get; set; } = [];
    public List<BlockItemV1> Items { get; set; } = [];
    public List<ExtraV1> Extras { get; set; } = [];
    public List<PhotoV1> Photos { get; set; } = [];
}

public sealed class TimelineItemV1
{

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public PhotoV1? Photo { get; set; }
    public string Date { get; set; } = "";
    public string Text { get; set; } = "";
    public string Mark { get; set; } = "fact";
    public List<int> Sources { get; set; } = [];
}

public sealed class FactV1
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public string Mark { get; set; } = "fact";
    public List<int> Sources { get; set; } = [];
}

public sealed class MapPointV1
{
    public PlaceV1 Place { get; set; } = new();

    public int Level { get; set; } = 1;
    public string Reason { get; set; } = "";
    public string See { get; set; } = "";
    public bool OnRoute { get; set; }
    public int? Order { get; set; }
    public string? Source { get; set; }
}

public sealed class MapV1
{
    public string Title { get; set; } = "";
    public List<MapPointV1> Points { get; set; } = [];
}

public sealed class SourceV1
{
    public int N { get; set; }
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
}

public sealed class StoryV1
{
    public StoryObjectV1 Object { get; set; } = new();
    public string? Essence { get; set; }
    public PhotoV1? Cover { get; set; }
    public List<BlockV1> Blocks { get; set; } = [];
    public List<TimelineItemV1> Timeline { get; set; } = [];
    public List<FactV1> Facts { get; set; } = [];
    public List<PhotoV1> Gallery { get; set; } = [];
    public MapV1? Map { get; set; }
    public List<SourceV1> Sources { get; set; } = [];
    public List<string> Warnings { get; set; } = [];

    public bool Sparse { get; set; }
}

public sealed class RoutePointV1
{
    public PlaceV1 Place { get; set; } = new();
    public int Level { get; set; } = 1;
    public string Reason { get; set; } = "";

    public int WalkMinutes { get; set; }
    public int WalkMeters { get; set; }

    public int VisitMinutes { get; set; }
}

public sealed class RouteStopV1
{
    public int Order { get; set; }
    public string Name { get; set; } = "";

    public int VisitMinutes { get; set; }

    public int? LegMinutes { get; set; }
    public int? LegMeters { get; set; }

    public int? WalkMinutes { get; set; }
    public int? WalkMeters { get; set; }

    public int? TotalMinutes { get; set; }
    public List<RoutePointV1> Places { get; set; } = [];

    public List<RoutePointV1> Points { get; set; } = [];
}

public sealed class RouteV1
{
    public List<RouteStopV1> Stops { get; set; } = [];

    public int ReturnMinutes { get; set; }
    public int ReturnMeters { get; set; }

    public int? WalkMinutes { get; set; }

    public int VisitMinutes { get; set; }

    public int? TotalMinutes { get; set; }

    public int? TotalMeters { get; set; }

    public List<double[]>? Geometry { get; set; }
    public string? Message { get; set; }
    public List<string> Warnings { get; set; } = [];
}

public sealed class SuggestPointV1
{
    public PlaceV1 Place { get; set; } = new();
    public int Level { get; set; } = 1;
    public string Reason { get; set; } = "";
    public string See { get; set; } = "";
    public int VisitMinutes { get; set; }
    public bool Preselected { get; set; }

    public bool Required { get; set; }
}

public sealed class EstimateV1
{
    public int Stops { get; set; }
    public int Places { get; set; }
    public int WalkMinutes { get; set; }
    public int VisitMinutes { get; set; }
    public int TotalMinutes { get; set; }
    public int TotalMeters { get; set; }
}

public sealed class StartExampleV1
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
}

public sealed class StartV1
{
    public LatLonV1 Center { get; set; } = new();
    public string Title { get; set; } = "";

    public int Count { get; set; }
    public List<StartExampleV1> Examples { get; set; } = [];

    public int WalkMinutes { get; set; }
    public int CarMinutes { get; set; }
}

public sealed class StartsV1
{
    public List<StartV1> Starts { get; set; } = [];
}

public sealed class RouteSuggestV1
{
    public List<SuggestPointV1> Points { get; set; } = [];
    public EstimateV1? Estimate { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<StartV1>? Starts { get; set; }
    public string? Message { get; set; }
    public List<string> Warnings { get; set; } = [];
}

public sealed class ErrorV1
{
    public string Code { get; set; } = "";
    public string Message { get; set; } = "";
    public string TraceId { get; set; } = "";
}
