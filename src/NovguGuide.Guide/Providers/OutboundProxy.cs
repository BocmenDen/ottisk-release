using System.Collections.Concurrent;
using System.Net;

namespace NovguGuide.Guide.Providers;

public sealed class ProxySettings
{

    public string Url { get; set; } = "";

    public List<string> Hosts { get; set; } = [];

    public List<string> FallbackHosts { get; set; } = ["wikipedia.org", "wikidata.org", "wikimedia.org", "pastvu.com"];

    public int Attempts { get; set; } = 8;
    public double TotalSeconds { get; set; } = 40;

    public IReadOnlyList<string> AlwaysHosts => Hosts.Count > 0 ? Hosts : ["api.tavily.com"];
}

public static class OutboundProxy
{
    static readonly string[] Schemes = ["http", "https", "socks4", "socks4a", "socks5"];

    public static (Uri Address, string User, string Password)? Parse(ProxySettings? s)
    {
        if (s is null || string.IsNullOrWhiteSpace(s.Url) || !Uri.TryCreate(s.Url.Trim(), UriKind.Absolute, out var raw)) return null;
        var scheme = raw.Scheme.ToLowerInvariant() == "socks5h" ? "socks5" : raw.Scheme.ToLowerInvariant();
        if (!Schemes.Contains(scheme) || raw.Host.Length == 0) return null;
        var parts = raw.UserInfo.Split(':', 2);
        var address = new UriBuilder(raw) { Scheme = scheme, UserName = "", Password = "", Path = "", Query = "", Fragment = "" }.Uri;
        return (address, Uri.UnescapeDataString(parts[0]), parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : "");
    }

    public static string Describe(ProxySettings? s) => Parse(s)?.Address.Scheme ?? "";

    public static HttpMessageHandler? Handler(ProxySettings? s) => Parse(s) is { } p ? new ProxyRouteHandler(s!, session => Sender(p, session)) : null;

    public static HttpClient Client(ProxySettings? s, TimeSpan timeout)
    {
        var client = Handler(s) is { } h ? new HttpClient(h) : new HttpClient();
        client.Timeout = timeout;
        return client;
    }

    public static string SessionUser(string user, string session) =>
        user.StartsWith("ep-", StringComparison.Ordinal) ? user.Split("-session-")[0] + "-session-" + session : user;

    static HttpMessageInvoker Sender((Uri Address, string User, string Password) p, string? session)
    {
        var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), AutomaticDecompression = DecompressionMethods.All, UseProxy = session is not null };
        if (session is not null)
        {
            var credentials = p.User.Length == 0 ? null : new NetworkCredential(SessionUser(p.User, session), p.Password);
            handler.Proxy = new WebProxy(p.Address) { Credentials = credentials };
        }
        return new HttpMessageInvoker(handler);
    }
}

public sealed class ProxyRouteHandler(ProxySettings settings, Func<string?, HttpMessageInvoker> createSender) : HttpMessageHandler
{
    readonly ConcurrentDictionary<string, HttpMessageInvoker> senders = new();
    string? goodSession;

    HttpMessageInvoker Sender(string? session) => senders.GetOrAdd(session ?? "", _ => createSender(session));

    static bool Matches(IEnumerable<string> hosts, string host) =>
        hosts.Select(h => h.Trim().TrimStart('.').ToLowerInvariant()).Any(h => h.Length > 0 && (host == h || host.EndsWith("." + h, StringComparison.Ordinal)));

    public static bool Blocked(HttpStatusCode status) => status is HttpStatusCode.Forbidden or HttpStatusCode.ProxyAuthenticationRequired or HttpStatusCode.TooManyRequests || (int)status >= 500;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var host = request.RequestUri!.Host.ToLowerInvariant();
        var body = request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(ct);
        if (Matches(settings.AlwaysHosts, host)) return await ThroughProxyAsync(request, body, ct);
        if (!Matches(settings.FallbackHosts, host)) return await Sender(null).SendAsync(Copy(request, body), ct);
        try
        {
            var direct = await Sender(null).SendAsync(Copy(request, body), ct);
            if (direct.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)) return direct;
            direct.Dispose();
        }
        catch (HttpRequestException) { }
        return await ThroughProxyAsync(request, body, ct);
    }

    async Task<HttpResponseMessage> ThroughProxyAsync(HttpRequestMessage request, byte[]? body, CancellationToken ct)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        HttpResponseMessage? refused = null;
        Exception? failure = null;
        for (int attempt = 1; attempt <= Math.Max(1, settings.Attempts); attempt++)
        {
            var left = TimeSpan.FromSeconds(settings.TotalSeconds) - clock.Elapsed;
            if (left <= TimeSpan.Zero) break;
            var session = attempt == 1 && goodSession is { } known ? known : Guid.NewGuid().ToString("N")[..8];
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(left);
            try
            {
                var response = await Sender(session).SendAsync(Copy(request, body), limit.Token);
                if (!Blocked(response.StatusCode)) { goodSession = session; return response; }
                refused?.Dispose();
                refused = response;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException || ex is OperationCanceledException && !ct.IsCancellationRequested) { failure = ex; }

            if (goodSession == session) goodSession = null;
            if (senders.TryRemove(session, out var old)) old.Dispose();
        }
        return refused ?? throw new HttpRequestException("Через прокси не получилось.", failure);
    }

    static HttpRequestMessage Copy(HttpRequestMessage request, byte[]? body)
    {
        var copy = new HttpRequestMessage(request.Method, request.RequestUri) { Version = request.Version };
        foreach (var header in request.Headers) copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
        if (body is null) return copy;
        copy.Content = new ByteArrayContent(body);
        foreach (var header in request.Content!.Headers) copy.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
        return copy;
    }
}
