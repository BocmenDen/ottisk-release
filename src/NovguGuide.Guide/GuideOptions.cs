using System.Text.Json.Nodes;

namespace NovguGuide.Guide;

public enum GuideMode { Real, Mock }

public sealed class GuideOptions
{
    public GuideMode Mode { get; set; } = GuideMode.Real;
    public StorySettings Story { get; set; } = new();
    public LimitsOptions Limits { get; set; } = new();
    public YandexSettings Yandex { get; set; } = new();
    public PhotoSearchSettings PhotoSearch { get; set; } = new();
    public CatalogSettings Catalog { get; set; } = new();
    public SourcesSettings Sources { get; set; } = new();
    public ImagesSettings Images { get; set; } = new();
    public RoutingSettings Routing { get; set; } = new();
    public MockSettings Mock { get; set; } = new();

    public string UserAgent { get; set; } = "NovguGuide-AIGuide/1.0 (https://aiguide.bocmenden.ru)";

    public Providers.ProxySettings Proxy { get; set; } = new();
}

public sealed class StorySettings
{

    public string BaseUrl { get; set; } = "https://ollama.com/v1";
    public string Model { get; set; } = "gemma4:31b";
    public string FastModel { get; set; } = "gemma4:31b";

    public string Reasoning { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string TavilyApiKey { get; set; } = "";

    public SearchSettings Search { get; set; } = new();

    public string? SecretsFile { get; set; }
    public string CacheDir { get; set; } = "cache/story";

    public double MinIntervalSeconds { get; set; } = 0.5;

    public string City { get; set; } = "Великий Новгород";

    public int MaxConcurrent { get; set; } = 2;

    public int TimeoutSeconds { get; set; } = 600;

    public double PulseSeconds { get; set; } = 6;

    public double QuickSeconds { get; set; } = 4;

    public double WikimediaIntervalSeconds { get; set; } = 0.5;

    public double PhotoSearchSeconds { get; set; } = 25;
    public double PhotoVerifySeconds { get; set; } = 20;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(BaseUrl);

    public StorySettings LoadSecrets(string contentRoot)
    {
        if (string.IsNullOrWhiteSpace(SecretsFile)) return this;
        var path = Path.IsPathRooted(SecretsFile) ? SecretsFile : Path.GetFullPath(Path.Combine(contentRoot, SecretsFile));
        if (!File.Exists(path)) return this;
        var s = JsonNode.Parse(File.ReadAllText(path));
        if (string.IsNullOrWhiteSpace(ApiKey)) ApiKey = (string?)s?["ollama_api_key"] ?? "";
        if (string.IsNullOrWhiteSpace(TavilyApiKey)) TavilyApiKey = (string?)s?["tavily_api_key"] ?? "";
        return this;
    }
}

public sealed class SearchSettings
{

    public string Provider { get; set; } = "tavily";
    public string SearxngUrl { get; set; } = "http://127.0.0.1:8888";
}

public sealed class LimitsOptions
{
    public long MaxPhotoBytes { get; set; } = 10 * 1024 * 1024;
    public int MaxPhotoMegapixels { get; set; } = 50;

    public int PhotoMaxSide { get; set; } = 1600;
    public int RequestTimeoutSeconds { get; set; } = 180;

    public int RequestsPerMinute { get; set; } = 60;
}

public sealed class YandexSettings
{
    public string ApiKey { get; set; } = "";
    public string FolderId { get; set; } = "";
    public string BaseUrl { get; set; } = "https://searchapi.api.cloud.yandex.net/v2";

    public bool AllowPaidRequests { get; set; } = true;
    public bool UseImageSearch { get; set; } = true;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(FolderId);
}

public sealed class PhotoSearchSettings
{

    public string HomeWord { get; set; } = "новгород";

    public string AliasesPath { get; set; } = "data/place-aliases.json";

    public int DailyLimit { get; set; }

    public double TimeoutSeconds { get; set; } = 6;

    public double CacheHours { get; set; } = 24;

    public double AcceptScore { get; set; } = 1.0;
    public double AcceptRatio { get; set; } = 2.5;
    public double MaybeScore { get; set; } = 0.5;

    public double MinConfidence { get; set; } = 0.35;
}

public sealed class CatalogSettings
{

    public string Provider { get; set; } = "overpass";

    public string OverpassUrl { get; set; } = "https://maps.mail.ru/osm/tools/overpass/api/interpreter";

    public int OverpassRetryDelaySeconds { get; set; } = 5;
    public List<string> OverpassMirrors { get; set; } = ["https://overpass-api.de/api/interpreter", "https://overpass.private.coffee/api/interpreter"];
    public string NominatimUrl { get; set; } = "https://nominatim.openstreetmap.org";

    public int TimeoutSeconds { get; set; } = 15;

    public string CacheDir { get; set; } = "";

    public int CityRadiusMeters { get; set; } = 0;

    public int CityTimeoutSeconds { get; set; } = 180;
}

public sealed class SourcesSettings
{
    public bool Wikidata { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 20;
}

public sealed class ImagesSettings
{
    public bool PastVu { get; set; } = true;
    public string PastVuUrl { get; set; } = "https://api.pastvu.com/api2";
    public bool WikimediaCommons { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 20;
}

public sealed class RoutingSettings
{

    public double TableTimeoutSeconds { get; set; } = 1.2;

    public string Provider { get; set; } = "osrm";

    public string OsrmBaseUrl { get; set; } = "https://routing.openstreetmap.de/routed-foot";
    public string OsrmBikeUrl { get; set; } = "https://routing.openstreetmap.de/routed-bike";
    public string OsrmCarUrl { get; set; } = "https://routing.openstreetmap.de/routed-car";

    public int AlternativeTimeoutSeconds { get; set; } = 25;
    public double CenterLatitude { get; set; } = 58.5215;
    public double CenterLongitude { get; set; } = 31.2755;

    public bool AllowApproximateFallback { get; set; } = true;

    public int TimeoutSeconds { get; set; } = 6;
}

public sealed class MockSettings
{

    public bool RoutingAvailable { get; set; } = true;

    public bool Reconstruction { get; set; } = true;
}
