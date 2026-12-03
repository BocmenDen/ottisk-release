using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Story;

public sealed partial class SearxngSource(HttpClient search, HttpClient pages, string baseUrl, IWebSearch fallback, ILogger? log = null) : IWebSearch
{
    const int PageSeconds = 8;
    const long MaxPageBytes = 3 * 1024 * 1024;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(baseUrl);

    public async Task<TavilyResult<List<TavilyHit>>> SearchAsync(string query, int maxResults, CancellationToken ct, int timeoutSeconds = 45, bool pageText = false)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var node = await HttpJson.GetAsync(search, "searxng", $"{baseUrl.TrimEnd('/')}/search?format=json&categories=general&language=ru-RU&q={Uri.EscapeDataString(query)}",
                Math.Min(timeoutSeconds, 15), ct);
            var hits = (node["results"]?.AsArray() ?? [])
                .Select(r => (Url: r?["url"]?.GetValue<string>() ?? "", Title: r?["title"]?.GetValue<string>() ?? "", Content: r?["content"]?.GetValue<string>() ?? ""))
                .Where(r => r.Url.Length > 0 && !Excluded(r.Url)).DistinctBy(r => r.Url).Take(maxResults)

                .Select((r, place) => new TavilyHit(r.Url, r.Title, r.Content, Math.Round(0.9 - 0.06 * place, 2), query)).ToList();
            if (hits.Count > 0)
            {
                if (pageText)
                {
                    var texts = (await ExtractAsync(hits.Select(h => h.Url).ToList(), ct)).Value.ToDictionary(p => p.Url, p => p.RawContent);
                    hits = hits.Select(h => texts.TryGetValue(h.Url, out var text) ? h with { Content = text } : h).ToList();
                }
                return new(hits, Math.Round(clock.Elapsed.TotalSeconds, 2), false, "searxng");
            }
            log?.LogInformation("SearXNG: пустая выдача, запрос уходит в запасной поиск");
        }
        catch (ProviderException ex) { log?.LogInformation("SearXNG не ответил: {Code} {Reason}", ex.Code, ex.Message); }
        return await fallback.SearchAsync(query, maxResults, ct, timeoutSeconds, pageText);
    }

    public async Task<TavilyResult<List<TavilyPage>>> ExtractAsync(IReadOnlyList<string> urls, CancellationToken ct, int timeoutSeconds = 45)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var found = await Task.WhenAll(urls.Select(async url =>
        {
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(PageSeconds));
                using var response = await pages.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
                if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType is { } type && !type.Contains("html")) return null;
                await response.Content.LoadIntoBufferAsync(MaxPageBytes, limit.Token);
                var html = Decode(await response.Content.ReadAsByteArrayAsync(limit.Token), response.Content.Headers.ContentType?.CharSet);
                var text = PageText(html);
                return text.Length > 0 ? new TavilyPage(url, text) : null;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidOperationException && !ct.IsCancellationRequested) { return null; }
        }));
        return new(found.OfType<TavilyPage>().ToList(), Math.Round(clock.Elapsed.TotalSeconds, 2), false);
    }

    static bool Excluded(string address) => Uri.TryCreate(address, UriKind.Absolute, out var u)
        && TavilySource.ExcludeDomains.Any(d => u.Host.Equals(d, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + d, StringComparison.OrdinalIgnoreCase));

    static string Decode(byte[] bytes, string? charset)
    {
        charset ??= Charset().Match(Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 3000))) is { Success: true } m ? m.Groups[1].Value : null;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try { return Encoding.GetEncoding(charset?.Trim('"', '\'') ?? "utf-8").GetString(bytes); }
        catch (ArgumentException) { return Encoding.UTF8.GetString(bytes); }
    }

    [GeneratedRegex(@"charset\s*=\s*[""']?([\w\-]+)", RegexOptions.IgnoreCase)] private static partial Regex Charset();
    [GeneratedRegex(@"<!--.*?-->|<(script|style|noscript|svg|nav|header|footer|aside|form|select|button)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Chrome();
    [GeneratedRegex(@"<(article|main)\b[^>]*>(.*)</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Body();
    [GeneratedRegex(@"</?(p|div|br|li|ul|ol|h[1-6]|tr|table|section|blockquote)\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex Break();
    [GeneratedRegex(@"<[^>]+>", RegexOptions.Singleline)] private static partial Regex Tag();

    public static string PageText(string html)
    {
        var clean = Chrome().Replace(html, " ");
        if (Body().Match(clean) is { Success: true } body && body.Groups[2].Length > 1500) clean = body.Groups[2].Value;
        var lines = Tag().Replace(Break().Replace(clean, "\n"), " ").Split('\n')
            .Select(l => Regex.Replace(WebUtility.HtmlDecode(l), @"\s+", " ").Trim())

            .Where(l => l.Length >= 60 || l.Length >= 25 && l.IndexOfAny(['.', '!', '?']) >= 0);
        var text = string.Join("\n", lines.Distinct());
        return text.Length > 60_000 ? text[..60_000] : text;
    }
}
