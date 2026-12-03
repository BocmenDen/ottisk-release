using System.Text.Json.Serialization;

namespace NovguGuide.Guide.Contracts;

public sealed record GeoPoint(double Latitude, double Longitude)
{
    public override string ToString() => FormattableString.Invariant($"{Latitude:F5},{Longitude:F5}");
}

public enum ObjectCategory { Temple, Monument, Museum, Architecture, Archaeology, HistoricBuilding, PublicSpace, Other, Viewpoint }

public sealed class ObjectRef
{

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Aliases { get; set; } = [];
    public List<ObjectCategory> Categories { get; set; } = [];
    public GeoPoint? Location { get; set; }
    public string? Address { get; set; }

    [JsonIgnore] public string? Area { get; set; }

    public List<string> SourceRefs { get; set; } = [];
    public string? Thumbnail { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? OpeningHours { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? OpeningHoursChecked { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? OpeningHoursText => OpeningHours is null ? null : StoryHours.Human(OpeningHours);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Website { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? KindHint { get; set; }

    [JsonIgnore] public int? Heritage { get; set; }

    [JsonIgnore] public string? Built { get; set; }

    [JsonIgnore] public int? Sitelinks { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? CandidateScore { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? Evidence { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? DistanceMeters { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsDemo { get; set; }

    public ObjectRef Plain() => new()
    {
        Id = Id, Name = Name, Aliases = [.. Aliases], Categories = [.. Categories], Location = Location, Address = Address,
        SourceRefs = [.. SourceRefs], Thumbnail = Thumbnail, IsDemo = IsDemo, OpeningHours = OpeningHours, OpeningHoursChecked = OpeningHoursChecked, Website = Website,
        KindHint = KindHint, Heritage = Heritage, Built = Built, Sitelinks = Sitelinks, Area = Area,
    };
}

public sealed class History
{
    public List<ViewedObject> ViewedObjects { get; set; } = [];
    public List<PreviousRoute> PreviousRoutes { get; set; } = [];
}

public sealed class ViewedObject
{
    public string ObjectId { get; set; } = "";
    public DateTimeOffset ViewedAt { get; set; }
    public ObjectRef? Object { get; set; }
}

public sealed class PreviousRoute
{
    public string RouteId { get; set; } = "";
    public List<string> PointIds { get; set; } = [];
    public List<ObjectRef>? Points { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class Source
{
    public string Id { get; set; } = "";
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Publisher { get; set; }
    public DateTimeOffset RetrievedAt { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? PublishedAt { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsDemo { get; set; }

    public int Tier { get; set; } = 3;
}

public enum FactKind { Fact, Legend, Disputed }

public enum Topic { History, Legends, Architecture, Culture, Archaeology, People, Curiosities }

public sealed class Fact
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public FactKind Kind { get; set; } = FactKind.Fact;
    public List<string> SourceIds { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DateLabel { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Topic? Topic { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? YearFrom { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? YearTo { get; set; }

    public int Reliability { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Visible { get; set; }
}

public sealed class TimelineEvent
{
    public string Id { get; set; } = "";

    public string DateLabel { get; set; } = "";
    public int? YearFrom { get; set; }
    public int? YearTo { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> SourceIds { get; set; } = [];
    public ImageAsset? Image { get; set; }
}

public enum ImageStatus { Available, Unavailable }
public enum ImageKind { Archival, Modern, Reconstruction, Mock }

public sealed class ImageAsset
{
    public ImageStatus Status { get; set; }
    public ImageKind Kind { get; set; }
    public string? Url { get; set; }
    public string Caption { get; set; } = "";
    public List<string> SourceIds { get; set; } = [];
    public string? Attribution { get; set; }
    public string? License { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? YearFrom { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? YearTo { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PageUrl { get; set; }
    public List<string> Warnings { get; set; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public GeoPoint? ShotFrom { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ShotDirection { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Description { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? EventId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? EventTitle { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? StandHint { get; set; }

    public static ImageAsset Unavailable(string reason) => new() { Status = ImageStatus.Unavailable, Kind = ImageKind.Archival, Caption = "", Warnings = [reason] };
}

public sealed class Timeline
{
    public List<TimelineEvent> Events { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

public enum RecognitionStatus { Recognized, Ambiguous, NotFound }

public enum RoutingStatus { Verified, Approximate, Unavailable }

public sealed class RoutePoint
{
    public int Order { get; set; }
    public ObjectRef Object { get; set; } = new();
    public string Reason { get; set; } = "";

    public int InterestLevel { get; set; } = 1;

    [JsonIgnore] public double Interest { get; set; }
    public double? DistanceFromPreviousMeters { get; set; }
    public double? DurationFromPreviousSeconds { get; set; }

    public int Stop { get; set; }

    [JsonIgnore] public int VisitMinutes { get; set; }

    public string? LegHint { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Transition { get; set; }
}

public sealed class RouteStop
{
    public int Order { get; set; }
    public string Name { get; set; } = "";
    public List<string> PointIds { get; set; } = [];
    public int VisitMinutes { get; set; }
}

public sealed class SuggestedPoint
{
    public ObjectRef Object { get; set; } = new();
    public int InterestLevel { get; set; } = 1;
    public string Reason { get; set; } = "";
    public int VisitMinutes { get; set; }

    public bool Preselected { get; set; }

    public bool Required { get; set; }
}

public sealed class RouteSuggestion
{
    public List<SuggestedPoint> Points { get; set; } = [];

    [JsonIgnore] public Route? Route { get; set; }

    [JsonIgnore] public bool SparseHere { get; set; }
    public string? Message { get; set; }
    public List<string> Warnings { get; set; } = [];
}

public sealed class RouteAlternative
{
    public Transport Transport { get; set; }
    public List<string> PointNames { get; set; } = [];
    public int EstimatedMinutes { get; set; }
}

public sealed class GeoJsonLineString
{
    public string Type { get; set; } = "LineString";
    public List<double[]> Coordinates { get; set; } = [];
}

public sealed class Route
{
    public string Id { get; set; } = "";
    public GeoPoint Origin { get; set; } = new(0, 0);
    public List<RoutePoint> Points { get; set; } = [];
    public GeoJsonLineString? Geometry { get; set; }
    public double? TotalDistanceMeters { get; set; }
    public double? TotalDurationSeconds { get; set; }

    [JsonIgnore] public double? ReturnSeconds { get; set; }
    [JsonIgnore] public double? ReturnMeters { get; set; }
    public RoutingStatus RoutingStatus { get; set; }

    public List<string> Warnings { get; set; } = [];
    public Transport Transport { get; set; }
    public int? TimeBudgetMinutes { get; set; }

    public bool IsLoop { get; set; }
    public List<RouteStop> Stops { get; set; } = [];
    public double? TotalVisitSeconds { get; set; }

    public int? EstimatedTotalMinutes { get; set; }

    public string? Message { get; set; }
    public RouteAlternative? Alternative { get; set; }

    [JsonIgnore] public string Language { get; set; } = "ru";
}
