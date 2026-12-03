using System.Text.Json.Nodes;
using NovguGuide.Guide.Providers;
using SkiaSharp;

namespace NovguGuide.Guide.Photos;

public sealed class VisualPool
{
    const double PagesSeconds = 8, SubjectsSeconds = 10, PictureSeconds = 8;
    readonly HttpClient http;
    readonly GuideOptions guide;
    readonly StorySettings settings;
    readonly ILogger log;
    readonly HttpClient web;
    readonly IWebSearch search;

    public VisualPool(HttpClient http, GuideOptions guide, StorySettings settings, ILogger log)
    {
        this.http = http; this.guide = guide; this.settings = settings; this.log = log;
        web = WebPhotos.PublicWeb(guide.UserAgent);
        web.MaxResponseContentBufferSize = 8 * 1024 * 1024;
        search = WebSearchFactory.Create(http, settings.Search, settings.TavilyApiKey, settings.CacheDir, log);
    }

    public Task<List<PoolPhoto>> FromArchivesAsync(StoryObject obj, CancellationToken ct) =>
        SafeAsync("archives", async () => await DescribeAsync(obj, await new PhotoFinder(http, guide, settings.CacheDir).PoolAsync(obj, ct), ct), ct);

    public Task<List<PoolPhoto>> FromPagesAsync(StoryObject obj, IReadOnlyList<string> pages, CancellationToken ct) => SafeAsync("pages", async () =>
    {
        var subject = new KnowledgeSubject { Name = obj.Name, Aliases = obj.Aliases };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(PagesSeconds));
        var lists = await Task.WhenAll(pages.Where(u => !u.Contains("wikipedia.org") && !u.Contains("wikimedia.org")).Take(6)
            .Select(url => PageAsync(url, subject, 3, limit.Token)));
        return await DescribeAsync(obj, lists.SelectMany(x => x).DistinctBy(p => p.Url).Take(10).ToList(), ct);
    }, ct);

    public Task<List<PoolPhoto>> FromSubjectsAsync(StoryObject obj, ObjectKnowledge? knowledge, CancellationToken ct) => SafeAsync("subjects", async () =>
    {
        var subjects = (knowledge?.Subjects ?? []).Where(s => s.Type is "icon" or "fresco" or "building_part" or "artifact" && InteriorGallery.HasOwnWords(s.Name)).Take(5);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(SubjectsSeconds));
        var lists = await Task.WhenAll(subjects.Select(async subject =>
        {
            try
            {
                var hits = (await search.SearchAsync($"{subject.Name} {obj.Name} фото", 3, limit.Token, 8)).Value;
                var pages = await Task.WhenAll(hits.Where(h => !h.Url.Contains("wikipedia.org")).Take(2).Select(h => PageAsync(h.Url, subject, 2, limit.Token)));
                return pages.SelectMany(x => x).Take(2).ToList();
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidOperationException or ProviderException) { return []; }
        }));
        return await DescribeAsync(obj, lists.SelectMany(x => x).DistinctBy(p => p.Url).ToList(), ct);
    }, ct);

    async Task<List<PoolPhoto>> PageAsync(string url, KnowledgeSubject subject, int count, CancellationToken ct)
    {
        try { return WebPhotos.PageImages(url, await web.GetStringAsync(url, ct), subject).Take(count).ToList(); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidOperationException or UriFormatException) { return []; }
    }

    async Task<List<PoolPhoto>> SafeAsync(string from, Func<Task<List<PoolPhoto>>> load, CancellationToken ct)
    {
        try
        {
            var found = await load();
            log.LogInformation("Visual photos ({From}): {Count}", from, found.Count);
            return found;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogWarning("Visual photos ({From}) failed: {Error}", from, ex.GetType().Name);
            return [];
        }
    }

    async Task<List<PoolPhoto>> DescribeAsync(StoryObject obj, List<PoolPhoto> photos, CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(4);
        var loaded = (await Task.WhenAll(photos.Select(async p =>
        {
            await gate.WaitAsync(ct);
            try { return (Photo: p, Jpeg: await PictureAsync(p.Url, ct)); }
            finally { gate.Release(); }
        }))).Where(x => x.Jpeg is not null).ToList();
        var batches = await Task.WhenAll(loaded.Chunk(10).Select(async batch =>
        {
            var content = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = $$"""
                Это фотографии объекта «{{obj.Name}}». Для каждой коротко: shows — что на ней видно (до 20 слов: какие крупные части, предметы, фигуры); scale — "крупно" | "средне" | "издалека"; closeup — если один предмет или одна деталь занимает большую часть кадра, назови её (2–5 слов), иначе пусто; where — "снаружи" | "внутри" | "предмет" | "прочее" (карта, план, марка, другое место).
                Описывай только то, что видно. Ответь только JSON {"photos":[{"n":1,"shows":"…","scale":"…","closeup":"…","where":"…"}]}, по каждой фотографии.
                """ });
            for (var i = 0; i < batch.Length; i++)
            {
                content.Add(new JsonObject { ["type"] = "text", ["text"] = $"Фото {i + 1} (подпись: {batch[i].Photo.Caption})" });
                content.Add(new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + Convert.ToBase64String(batch[i].Jpeg!) } });
            }
            var body = new JsonObject
            {
                ["model"] = settings.FastModel, ["temperature"] = 0, ["max_tokens"] = 1500, ["response_format"] = new JsonObject { ["type"] = "json_object" },
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = content }),
            };
            try
            {
                var root = await HttpJson.SendAsync(http, "cloud-llm", () =>
                {
                    var request = new HttpRequestMessage(HttpMethod.Post, $"{settings.BaseUrl.TrimEnd('/')}/chat/completions") { Content = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json") };
                    request.Headers.Authorization = new("Bearer", settings.ApiKey);
                    return request;
                }, 40, ct);
                var answer = JsonNode.Parse(CardJson.StripFence(root["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "{}"));
                var result = new List<PoolPhoto>();
                foreach (var a in answer?["photos"] as JsonArray ?? [])
                {
                    var n = a?["n"]?.GetValue<int>() ?? 0;
                    if (n < 1 || n > batch.Length) continue;
                    var p = batch[n - 1].Photo;
                    (p.Shows, p.Scale, p.Where, p.CloseUp) = (a!["shows"]?.ToString() ?? "", a["scale"]?.ToString() ?? "", a["where"]?.ToString() ?? "", a["closeup"]?.ToString() ?? "");
                    if (p.Where != "прочее") result.Add(p);
                }
                return result;
            }
            catch (Exception ex) when (ex is ProviderException or System.Text.Json.JsonException or InvalidOperationException)
            {
                log.LogWarning("Visual photos description failed: {Error}", (ex as ProviderException)?.Code ?? ex.GetType().Name);
                return [];
            }
        }));
        return batches.SelectMany(x => x).ToList();
    }

    async Task<byte[]?> PictureAsync(string url, CancellationToken ct)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(PictureSeconds));
            var small = url.Contains("/thumb/") ? System.Text.RegularExpressions.Regex.Replace(url, @"/\d{3,4}px-", "/500px-") : url;
            using var source = SKBitmap.Decode(await web.GetByteArrayAsync(small, limit.Token));
            if (source is null || Math.Max(source.Width, source.Height) < 300) return null;
            var scale = Math.Min(1.0, 512.0 / Math.Max(source.Width, source.Height));
            using var resized = source.Resize(new SKImageInfo((int)(source.Width * scale), (int)(source.Height * scale)), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            using var jpeg = resized?.Encode(SKEncodedImageFormat.Jpeg, 80);
            return jpeg?.ToArray();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidOperationException) { return null; }
    }

    public static string Prompt(IReadOnlyList<PoolPhoto> photos) =>
        "\nФОТО ОБЪЕКТА (пронумерованы):\n" + string.Join("\n", photos.Select((p, i) => $"{i + 1}. [{p.Where}, {p.Scale}] {p.Caption} — на снимке: {p.Shows}")) +
        "\nБлоки architecture и inside пиши по этим фото: каждый пункт — крупная видимая деталь (купол, вход, окно, ярус, стена с башней, икона, фреска, фигура…), которая ВИДНА на одном из фото и описана во фрагментах; в поле photo_n пункта — номер этого фото. " +
        "title — название самой детали. Того, чего не видно ни на одном фото, и деталей другого вида, чем на фото, в эти два блока не включай; видимых деталей мало — пунктов меньше. look у этих блоков оставь пустым. Номера фото в тексте не упоминай. В прочих блоках photo_n = 0.\n";
}
