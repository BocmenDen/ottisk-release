using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace NovguGuide.Guide.Photos;

public sealed partial class WebPhotos
{
    sealed record Candidate(string Url, string Page, string Site, string Caption, string Subject);

    sealed class Picture(Candidate candidate, byte[] jpeg, long pixels, ulong hash)
    {
        public Candidate Candidate = candidate;
        public byte[] Jpeg = jpeg;
        public long Pixels = pixels;
        public ulong Hash = hash;

        public HashSet<string> Sites = [];
    }

    internal static HttpClient PublicWeb(string userAgent)
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            MaxAutomaticRedirections = 4,
            UseProxy = false,
            ConnectCallback = async (context, ct) =>
            {
                var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
                var address = addresses.FirstOrDefault(IsPublic) ?? throw new HttpRequestException("Адрес не публичный.");
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try { await socket.ConnectAsync(address, context.DnsEndPoint.Port, ct); }
                catch { socket.Dispose(); throw; }
                return new NetworkStream(socket, ownsSocket: true);
            },
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        return client;
    }

    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return false;
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal || address.IsIPv6Multicast || address.Equals(IPAddress.IPv6Any));
        var b = address.GetAddressBytes();
        return !(b[0] is 0 or 10 or 127 || b[0] >= 224 || b[0] == 100 && b[1] is >= 64 and < 128 || b[0] == 169 && b[1] == 254
                 || b[0] == 172 && b[1] is >= 16 and < 32 || b[0] == 192 && b[1] == 168);
    }

    async Task<TavilyResult<List<TavilyHit>>?> SearchAsync(StoryObject obj, string query, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return await search.SearchAsync(query, 10, ct, SearchSeconds, pageText: true); }
            catch (ProviderException ex)
            {
                log.LogInformation("Web photos {ObjectId}: search attempt {Attempt} failed: {Code} {Reason}", obj.Id, attempt, ex.Code, ex.Message);
                if (attempt >= 2) return null;
            }
        }
    }

    async Task<List<Candidate>> FromPagesAsync(StoryObject obj, IReadOnlyList<string> queries, Func<string, string?> names, bool subjectPages,
        List<WebPhotoLog>? journal, CancellationToken ct)
    {
        var subject = new KnowledgeSubject { Name = obj.Name, Aliases = obj.Aliases };
        var cityWord = obj.City.Split(' ').Last();
        var city = cityWord[..Math.Min(cityWord.Length, 6)];
        var searches = await Task.WhenAll(queries.Select(q => SearchAsync(obj, q, ct)));
        if (searches.All(s => s is null)) throw ProviderException.Unavailable(TavilySource.Name, "поиск страниц не ответил");

        var hits = searches.OfType<TavilyResult<List<TavilyHit>>>().SelectMany(s => s.Value.Select((h, i) => (h, i))).OrderBy(x => x.i).Select(x => x.h).DistinctBy(h => h.Url).Where(h => !h.Url.Contains("wikipedia.org") && !h.Url.Contains("wikimedia.org"));
        var pages = new List<TavilyHit>();
        foreach (var hit in hits)
        {
            var text = hit.Title + " " + hit.Content;
            var about = !subjectPages ? StoryChecks.Mentions(text, subject)
                : StoryChecks.Mentions(hit.Title, subject) || StoryChecks.Sentences(hit.Content).Count(s => StoryChecks.Mentions(s, subject)) >= AboutSentences;
            if (!about || !text.Contains(city, StringComparison.OrdinalIgnoreCase)) journal?.Add(new(hit.Url, "1: страница не про этот объект и город"));
            else if (pages.All(p => FragmentSelector.Host(p.Url) != FragmentSelector.Host(hit.Url)) && pages.Count < MaxPages) pages.Add(hit);
        }
        var found = await Task.WhenAll(pages.Select(async page =>
        {
            try { return Images(page.Url, await web.GetStringAsync(page.Url, ct), names, subjectPages ? page.Title : null, journal); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException && !ct.IsCancellationRequested)
            {
                journal?.Add(new(page.Url, "страница не открылась"));
                return [];
            }
        }));

        return found.SelectMany(list => list.Select((c, i) => (c, i))).OrderBy(x => x.i).Select(x => x.c).DistinctBy(c => c.Url).ToList();
    }

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex ImageTag();
    [GeneratedRegex(@"\b(src|data-src|data-original|alt|title)\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase)] private static partial Regex Attribute();
    [GeneratedRegex(@"<figcaption[^>]*>(.*?)</figcaption>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex FigureCaption();
    [GeneratedRegex(@"<script.*?</script>|<style.*?</style>|<[^>]+>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Markup();
    [GeneratedRegex(@"\blogo\d*\b|[_\-]logo|logo[_\-]|advlogo|banner|sprite|counter|avatar|button|placeholder|nophoto|no_photo|pixel", RegexOptions.IgnoreCase)] private static partial Regex Decoration();

    [GeneratedRegex(@"<a[^>]*href\s*=\s*[""']([^""']+\.(?:jpe?g|png|webp))[""'][^>]*>(?:(?!</a>)[\s\S])*$", RegexOptions.IgnoreCase)] private static partial Regex WrappingLink();

    static string Plain(string html) => Regex.Replace(WebUtility.HtmlDecode(Markup().Replace(html, " ")), @"\s+", " ").Trim();

    static List<Candidate> Images(string page, string html, Func<string, string?> names, string? pageTitle, List<WebPhotoLog>? journal)
    {
        var result = new List<Candidate>();
        var baseUri = new Uri(page);
        foreach (Match tag in ImageTag().Matches(html))
        {
            var attributes = Attribute().Matches(tag.Value)
                .GroupBy(a => a.Groups[1].Value.ToLowerInvariant())
                .ToDictionary(g => g.Key, g => WebUtility.HtmlDecode(g.First().Groups[2].Success ? g.First().Groups[2].Value : g.First().Groups[3].Value));
            var src = attributes.GetValueOrDefault("data-original") ?? attributes.GetValueOrDefault("data-src") ?? attributes.GetValueOrDefault("src");

            var before = html[Math.Max(0, tag.Index - 400)..tag.Index];
            if (WrappingLink().Match(before) is { Success: true } link) src = WebUtility.HtmlDecode(link.Groups[1].Value);
            if (string.IsNullOrWhiteSpace(src) || src.StartsWith("data:") || !Uri.TryCreate(baseUri, src.Trim(), out var url)) continue;

            if (url.Scheme != Uri.UriSchemeHttps || !Regex.IsMatch(url.AbsolutePath, @"\.(jpe?g|png|webp)$", RegexOptions.IgnoreCase)) continue;
            var file = Uri.UnescapeDataString(url.Segments[^1]);
            var alt = Plain(attributes.GetValueOrDefault("alt") ?? "");
            var title = Plain(attributes.GetValueOrDefault("title") ?? "");
            if (Decoration().IsMatch(file + " " + alt)) { journal?.Add(new(url.AbsoluteUri, "2: логотип или баннер")); continue; }
            var after = html.Substring(tag.Index + tag.Length, Math.Min(600, html.Length - tag.Index - tag.Length));
            var next = after.IndexOf("<img", StringComparison.OrdinalIgnoreCase);
            if (next >= 0) after = after[..next];
            var figure = FigureCaption().Match(after) is { Success: true } f ? Plain(f.Groups[1].Value) : "";
            var near = Plain(after);
            near = near[..Math.Min(near.Length, 160)];
            var name = Regex.Replace(Path.GetFileNameWithoutExtension(file), @"[_\-+.]+", " ");
            var caption = new[] { figure, alt, title, name, near }.FirstOrDefault(t => t.Length > 0 && names(t) is not null);
            if (caption is null && pageTitle is not null && names(pageTitle) is not null && result.All(c => c.Caption != pageTitle)
               ) caption = pageTitle;
            if (caption is null) { journal?.Add(new(url.AbsoluteUri, "2: подпись и имя файла не называют объект или предмет")); continue; }
            result.Add(new Candidate(url.AbsoluteUri, page, FragmentSelector.Host(page), caption.Length > 140 ? TextNorm.Truncate(caption, 140) : caption, names(caption)!));
        }
        return result;
    }

    internal static IEnumerable<PoolPhoto> PageImages(string page, string html, KnowledgeSubject subject) =>
        Images(page, html, text => StoryChecks.Mentions(text, subject) ? subject.Name : null, null, null).Select(c => new PoolPhoto(c.Url, c.Page, c.Caption, c.Site, null));

    async Task<List<Picture>> DownloadAsync(List<Candidate> candidates, List<WebPhotoLog>? journal, CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(4);
        var loaded = await Task.WhenAll(candidates.Take(MaxDownloads).Select(async c =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var picture = await PictureAsync(c, ct);
                if (picture is null) journal?.Add(new(c.Url, "2: мелкая, вытянутая или не открылась"));
                return picture;
            }
            finally { gate.Release(); }
        }));
        var result = new List<Picture>();
        foreach (var p in loaded.OfType<Picture>())
        {
            if (result.FirstOrDefault(r => PhotoDuplicates.Similar(r.Hash, p.Hash)) is not { } same) { result.Add(p); continue; }
            journal?.Add(new(p.Candidate.Url, "повтор снимка (dHash)"));
            if (p.Candidate.Site != same.Candidate.Site) same.Sites.Add(p.Candidate.Site);
            if (p.Pixels > same.Pixels)
            {
                same.Sites.Add(same.Candidate.Site);
                (same.Candidate, same.Jpeg, same.Pixels) = (p.Candidate, p.Jpeg, p.Pixels);
                same.Sites.Remove(p.Candidate.Site);
            }
        }
        return result;
    }

    async Task<Picture?> PictureAsync(Candidate candidate, CancellationToken ct)
    {
        try
        {
            using var response = await web.GetAsync(candidate.Url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxImageBytes) return null;
            await response.Content.LoadIntoBufferAsync(MaxImageBytes, ct);
            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            using var codec = SKCodec.Create(new MemoryStream(bytes));
            if (codec is null) return null;
            var (width, height) = (codec.Info.Width, codec.Info.Height);
            if (Math.Max(width, height) < 400 || Math.Min(width, height) < 250 || (long)width * height > 50_000_000
                || width > height * 2.4 || height > width * 2.4) return null;
            using var source = SKBitmap.Decode(bytes);
            if (source is null) return null;
            var scale = Math.Min(1.0, (double)ModelSide / Math.Max(width, height));
            using var small = source.Resize(new SKImageInfo((int)(width * scale), (int)(height * scale)), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            if (small is null) return null;
            using var jpeg = small.Encode(SKEncodedImageFormat.Jpeg, 80);
            var data = jpeg.ToArray();
            return PhotoDuplicates.DHash(data) is { } hash ? new Picture(candidate, data, (long)width * height, hash) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException && !ct.IsCancellationRequested) { return null; }
    }
}
