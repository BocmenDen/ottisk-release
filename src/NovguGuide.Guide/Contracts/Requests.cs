using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace NovguGuide.Guide.Contracts;

public static class GuideJson
{
    public static readonly JsonSerializerOptions Options = Configure(new JsonSerializerOptions(JsonSerializerDefaults.Web));

    public static JsonSerializerOptions Configure(JsonSerializerOptions o)
    {
        o.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        o.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All);
        o.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        return o;
    }
}

public static class InputLimits
{
    public const int MaxViewedObjects = 1000;
    public const int MaxPreviousRoutes = 200;
    public const int MaxPointsPerRoute = 50;
    public const int MaxQueryLength = 200;
    public const int MaxSearchLimit = 50;
    public const int MaxNearbyLimit = 50;
    public const int MaxNearbyRadius = 20000;
    public const int MaxMaterials = 100;
    public const int MaxFactsPerMaterial = 200;
    public const int MaxTextLength = 20000;
    public const int MaxQuestions = 20;
    public const int MaxResearchFacts = 300;
    public const int MaxResearchSources = 100;
}

public sealed class SearchRequest
{
    public string Query { get; set; } = "";
    public GeoPoint? Location { get; set; }
    public string? City { get; set; }
    public int Limit { get; set; } = 10;
}

public sealed class SearchResult
{
    public List<ObjectRef> Items { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

public sealed class NearbyRequest
{
    public GeoPoint? Location { get; set; }
    public int RadiusMeters { get; set; } = 1000;
    public int Limit { get; set; } = 10;
    public Preferences? Preferences { get; set; }
    public History? History { get; set; }
}

public sealed class NearbyItem
{
    public ObjectRef Object { get; set; } = new();
    public double DistanceMeters { get; set; }
    public List<string> Reasons { get; set; } = [];
    public bool Viewed { get; set; }
}

public sealed class NearbyResult
{
    public List<NearbyItem> Items { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

public sealed class RouteConstraints
{

    public string? StartObjectId { get; set; }

    public List<string> ExcludeObjectIds { get; set; } = [];

    public bool AllowRepeats { get; set; }

    public List<string> MustVisitObjectIds { get; set; } = [];

    public bool OnlyMustVisit { get; set; }

    public GeoPoint? Finish { get; set; }
}

public sealed class RouteRequest
{
    public GeoPoint? Origin { get; set; }
    public Preferences? Preferences { get; set; }
    public History? History { get; set; }
    public RouteConstraints? Constraints { get; set; }
}
