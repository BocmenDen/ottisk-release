using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Server;

public static class GuideHost
{

    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? customize = null, Action<IServiceCollection, GuideOptions>? overrideServices = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        customize?.Invoke(builder);

        var options = builder.Configuration.GetSection("Guide").Get<GuideOptions>() ?? new GuideOptions();
        var limits = options.Limits;

        builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(j => GuideJson.Configure(j.SerializerOptions));
        builder.Services.Configure<RouteHandlerOptions>(r => r.ThrowOnBadRequest = true);
        builder.Services.Configure<FormOptions>(f => f.MultipartBodyLengthLimit = limits.MaxPhotoBytes + 1024 * 1024);
        builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = limits.MaxPhotoBytes + 2 * 1024 * 1024);
        ConfigureHotSwap(builder);
        builder.Services.AddOpenApi(o => o.AddDocumentTransformer((doc, _, _) =>
        {
            doc.Info.Title = "NovguGuide AI Guide API";
            doc.Info.Version = "v1";
            doc.Info.Description = "Stateless API ИИ-гида: распознавание, поиск мест, рассказ, маршруты. Ошибки — Problem Details с полями code и traceId.";
            return Task.CompletedTask;
        }));
        builder.Services.AddRateLimiter(r =>
        {
            r.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
                ctx.Request.Path.StartsWithSegments("/health")
                    ? RateLimitPartition.GetNoLimiter("health")
                    : RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = Math.Max(1, limits.RequestsPerMinute), Window = TimeSpan.FromMinutes(1), QueueLimit = 0,
                    }));
            r.OnRejected = async (ctx, ct) =>
            {
                ctx.HttpContext.Response.Headers.RetryAfter = "60";
                await Problems.WriteAsync(ctx.HttpContext, 429, "rate_limited", "Слишком много запросов. Повторите позже.", null);
            };
        });
        WebHosting.AddServices(builder);
        builder.Services.AddGuide(options);

        var story = options.Story.LoadSecrets(builder.Environment.ContentRootPath);
        if (!Path.IsPathRooted(story.CacheDir)) story.CacheDir = Path.Combine(builder.Environment.ContentRootPath, story.CacheDir);
        builder.Services.AddSingleton(story);
        builder.Services.AddSingleton(sp =>
        {
            var http = NovguGuide.Guide.Providers.OutboundProxy.Client(options.Proxy, TimeSpan.FromSeconds(20));
            http.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
            return new PlaceDescriber(http, options, sp.GetRequiredService<ILogger<PlaceDescriber>>());
        });
        builder.Services.AddSingleton(sp => new V1.ProxyHealth(options, sp.GetRequiredService<ILogger<V1.ProxyHealth>>()));
        builder.Services.AddSingleton(sp =>
        {
            var http = NovguGuide.Guide.Providers.OutboundProxy.Client(options.Proxy, TimeSpan.FromSeconds(20));
            http.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
            return new PlacePhotos(http, options, sp.GetRequiredService<ILogger<PlacePhotos>>());
        });
        builder.Services.AddSingleton(sp =>
        {
            var http = NovguGuide.Guide.Providers.OutboundProxy.Client(options.Proxy, TimeSpan.FromSeconds(30));
            http.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
            return new PlaceFame(http, options, sp.GetRequiredService<ILogger<PlaceFame>>());
        });
        builder.Services.AddSingleton(sp =>
        {
            var http = NovguGuide.Guide.Providers.OutboundProxy.Client(options.Proxy, TimeSpan.FromSeconds(10));
            http.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
            return new PhotoDuplicates(http, sp.GetRequiredService<ILogger<PhotoDuplicates>>());
        });
        builder.Services.AddSingleton(sp =>
        {
            var http = NovguGuide.Guide.Providers.OutboundProxy.Client(options.Proxy, TimeSpan.FromSeconds(10));
            http.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
            return new PhotoCheck(http, sp.GetRequiredService<ILogger<PhotoCheck>>());
        });
        builder.Services.AddSingleton(sp => new StoryEngine(story, builder.Configuration.GetSection("Guide").Get<GuideOptions>() ?? new GuideOptions(),
            sp.GetRequiredService<ProviderSet>().Catalog, sp.GetRequiredService<ILogger<StoryEngine>>(), describer: sp.GetRequiredService<PlaceDescriber>(),
            photos: sp.GetRequiredService<PlacePhotos>(), duplicates: sp.GetRequiredService<PhotoDuplicates>(), historicImages: sp.GetRequiredService<ProviderSet>().Images,
                check: sp.GetRequiredService<PhotoCheck>(), about: sp.GetRequiredService<PlaceAbout>(), web: sp.GetRequiredService<WebPhotos>(), focus: sp.GetRequiredService<FocusFinder>()));
        builder.Services.AddSingleton(sp => new FocusFinder(new HttpClient { Timeout = TimeSpan.FromSeconds(60) }, options, sp.GetRequiredService<ILogger<FocusFinder>>()));
        builder.Services.AddSingleton(sp => new WebPhotos(new HttpClient { Timeout = TimeSpan.FromSeconds(60) }, options, sp.GetRequiredService<ILogger<WebPhotos>>()));
        overrideServices?.Invoke(builder.Services, options);

        var app = builder.Build();

        if (options.Catalog.CityRadiusMeters > 0)
            app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(async () =>
            {
                try
                {
                    if (app.Services.GetRequiredService<ProviderSet>().Catalog is OsmCatalog osm && await osm.CityAsync(app.Lifetime.ApplicationStopping) is { } city)
                    {

                        var fame = app.Services.GetRequiredService<PlaceFame>();
                        PlaceValue.SitelinksLookup = fame.Sitelinks;
                        PlaceValue.ViewsLookup = fame.Views;
                        PlaceValue.PhotoLookup = app.Services.GetRequiredService<PlacePhotos>().Known;
                        PlaceNames.LabelLookup = fame.Label;
                        await fame.WarmAsync(city.Select(c => c.Object));
                        await app.Services.GetRequiredService<PlacePhotos>().WarmAsync(city.Select(c => c.Object));
                    }
                }
                catch (Exception ex) { app.Logger.LogWarning("Прогрев каталога города не удался: {Message}", ex.Message); }
            }));
        WebHosting.UseForwarded(app);
        var web = WebHosting.WebRoot(app);
        if (web is not null) WebHosting.UseStatic(app, web);
        app.UseMiddleware<ErrorAndTimeoutMiddleware>();
        app.UseRateLimiter();
        app.MapOpenApi("/openapi/{documentName}.json");
        MapEndpoints(app, options, web is null);
        V1.V1Endpoints.Map(app, options);
        WebHosting.MapFallback(app, web);
        return app;
    }

    static void ConfigureHotSwap(WebApplicationBuilder builder)
    {
        var shutdown = builder.Configuration.GetValue<int?>("Server:ShutdownSeconds");
        if (shutdown is > 0) builder.Services.Configure<HostOptions>(h => h.ShutdownTimeout = TimeSpan.FromSeconds(shutdown.Value));
        if (!builder.Configuration.GetValue<bool>("Server:ReusePort") || !OperatingSystem.IsLinux()) return;
        builder.WebHost.UseSockets(o => o.CreateBoundListenSocket = endpoint =>
        {
            var socket = endpoint is System.Net.IPEndPoint ip
                ? new System.Net.Sockets.Socket(ip.AddressFamily, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp)
                : new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
            if (endpoint is System.Net.IPEndPoint { AddressFamily: System.Net.Sockets.AddressFamily.InterNetworkV6 }) socket.DualMode = true;

            socket.SetRawSocketOption(1, 15, BitConverter.GetBytes(1));
            socket.Bind(endpoint);
            return socket;
        });
    }

    static void MapEndpoints(WebApplication app, GuideOptions options, bool rootInfo)
    {

        if (rootInfo) app.MapGet("/", () => Results.Json(new { name = "NovguGuide AI Guide API", mode = options.Mode.ToString().ToLowerInvariant(), openApi = "/openapi/v1.json" }))
            .ExcludeFromDescription();

        var api = app.MapGroup("/api/v1");
        api.MapPost("/objects/recognize", async (HttpContext http, IFormFile? photo, [FromForm] string? lat, [FromForm] string? lon, [FromForm] string? lang, PhotoProcessor processor,
                NovguGuide.Guide.Providers.IObjectCatalog catalog, PlacePhotos? placePhotos, PhotoSearch search, PlaceHints hints, PlaceAbout about, CancellationToken ct) =>
            {
                V1Lang.Set(lang);
                var result = await V1.V1Endpoints.RecognizeByPhotoSearchAsync(http, photo, lat, lon, options, processor, search, catalog, placePhotos, ct, hints, about);
                return V1Lang.IsEn ? V1.LanguageResult.English(result) : V1.LanguageResult.Russian(result);
            })
            .DisableAntiforgery()
            .WithTags("objects").WithSummary("Распознать объект по фото и GPS: multipart photo, lat?, lon?, lang? → { status, candidates: Place[] }")
            .Produces<RecognizeResultV1>().ProducesProblem(400).ProducesProblem(413).ProducesProblem(415).ProducesProblem(422).ProducesProblem(503);
    }
}
