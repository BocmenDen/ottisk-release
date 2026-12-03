using Microsoft.Extensions.Caching.Memory;
using NovguGuide.Guide;
using NovguGuide.Guide.Mock;
using NovguGuide.Guide.Providers;
using NovguGuide.Sdk;
using NovguGuide.Sdk.Yandex;

namespace NovguGuide.Server;

public sealed class ProviderSet
{
    public required IObjectCatalog Catalog { get; init; }
    public required IReadOnlyList<IHistoricalImageProvider> Images { get; init; }
    public IRoutingProvider? Routing { get; init; }
}

public static class GuideRegistration
{
    public const string HttpClientName = "guide-external";

    public static IServiceCollection AddGuide(this IServiceCollection s, GuideOptions o)
    {
        s.AddSingleton(o);
        s.AddMemoryCache(m => m.SizeLimit = null);
        s.AddHttpClient(HttpClientName, c =>
        {
            c.DefaultRequestHeaders.UserAgent.ParseAdd(o.UserAgent);
            c.Timeout = Timeout.InfiniteTimeSpan;
        }).ConfigurePrimaryHttpMessageHandler(() => OutboundProxy.Handler(o.Proxy) ?? new SocketsHttpHandler());

        s.AddSingleton(sp => o.Mode == GuideMode.Mock ? BuildMock(o) : BuildReal(o, sp));
        s.AddSingleton(sp => sp.GetRequiredService<ProviderSet>().Catalog);

        s.AddSingleton<PhotoProcessor>();
        s.AddSingleton(_ => new PaidCallCounter(string.IsNullOrWhiteSpace(o.Catalog.CacheDir) ? null : Path.Combine(o.Catalog.CacheDir, "photo-search-calls.json")));
        s.AddSingleton(sp =>
        {
            var web = sp.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName);
            YandexSearchClient? yandex = o.Yandex.IsConfigured
                ? new YandexSearchClient(web, new YandexSearchOptions { ApiKey = o.Yandex.ApiKey, FolderId = o.Yandex.FolderId, BaseUrl = o.Yandex.BaseUrl, RequestTimeout = TimeSpan.FromSeconds(Math.Max(1, o.PhotoSearch.TimeoutSeconds + 1)) })
                : null;
            var outside = new ExternalPlaceFinder(web, sp.GetRequiredService<ILogger<ExternalPlaceFinder>>());
            return new PhotoSearch(o, yandex, sp.GetRequiredService<ProviderSet>().Catalog, outside,
                sp.GetRequiredService<IMemoryCache>(), sp.GetRequiredService<PaidCallCounter>(), sp.GetRequiredService<ILogger<PhotoSearch>>());
        });
        s.AddSingleton<DiscoveryService>();
        s.AddSingleton<PlaceHints>();
        s.AddSingleton<PlaceAbout>();
        s.AddSingleton(sp => new RouteService(o, sp.GetRequiredService<IObjectCatalog>(), sp.GetRequiredService<ProviderSet>().Routing,
            sp.GetRequiredService<ILogger<RouteService>>()));
        return s;
    }

    static ProviderSet BuildMock(GuideOptions o)
    {
        var demo = new DemoData();
        return new ProviderSet { Catalog = new MockCatalog(demo), Images = [new MockHistoricalImages(demo)], Routing = new MockRouting(o.Mock.RoutingAvailable) };
    }

    static ProviderSet BuildReal(GuideOptions o, IServiceProvider sp)
    {
        var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName);
        var images = new List<IHistoricalImageProvider>();
        if (o.Images.PastVu) images.Add(new PastVuImages(http, o));
        if (o.Images.WikimediaCommons) images.Add(new CommonsImages(http, o));
        return new ProviderSet
        {
            Catalog = new OsmCatalog(http, o, sp.GetRequiredService<IMemoryCache>()),
            Images = images,
            Routing = o.Routing.Provider.Equals("osrm", StringComparison.OrdinalIgnoreCase) ? new OsrmRouting(http, o) : null,
        };
    }
}
