using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace NovguGuide.Guide.Photos;

public sealed class FocusFinder(HttpClient model, GuideOptions guide, ILogger<FocusFinder> log)
{

    const int MaxQuestions = 12;
    const int MaxMarks = 4;
    const int ModelSide = 896;
    const long MaxImageBytes = 8 * 1024 * 1024;

    const double MinSide = 0.08, MinArea = 0.012, MaxArea = 0.25;

    const double MaxOverlap = 0.5;

    readonly StorySettings settings = guide.Story;
    readonly HttpClient web = WebPhotos.PublicWeb(guide.UserAgent);
    readonly ConcurrentDictionary<string, Task<MarkV1?>> running = new();
    readonly SemaphoreSlim gate = new(4);

    public bool IsConfigured => settings.IsConfigured;

    public async Task<List<BlockV1>> ApplyAsync(StoryV1 story, string objectName, TimeSpan wait, CancellationToken ct)
    {
        var wanted = new List<(BlockV1 Block, PhotoV1 Photo, string Label)>();
        var taken = new HashSet<string>();

        foreach (var block in story.Blocks.OrderBy(b => b.Id == "architecture" ? 0 : 1))
        {

            var cards = block.Form == "cards" ? block.Items.Where(i => i.Photo is null).Select(i => i.Title)
                .Where(t => !block.Look.Any(l => t.Contains(l, StringComparison.OrdinalIgnoreCase))) : [];
            var labels = block.Look.Concat(cards).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var photo = block.Photos.FirstOrDefault() ?? (block.Id == "architecture" ? story.Cover : null);
            if (labels.Count == 0 || photo is null || !taken.Add(photo.Url)) continue;
            wanted.AddRange(labels.Select(l => (block, photo, l)));
        }
        var asked = wanted.Take(MaxQuestions).Select(w => (w.Block, w.Photo, Answer: FindAsync(w.Photo.Url, w.Label, objectName))).ToList();
        try { await Task.WhenAll(asked.Select(a => a.Answer)).WaitAsync(wait, ct); }
        catch (TimeoutException) { }
        var changed = new List<BlockV1>();
        foreach (var group in asked.GroupBy(a => (a.Block, a.Photo)))
        {
            var marks = Distinct(group.Where(a => a.Answer.IsCompletedSuccessfully).Select(a => a.Answer.Result).OfType<MarkV1>()).Take(MaxMarks).ToList();
            if (marks.Count == 0) continue;
            var (block, photo) = group.Key;

            var marked = JsonSerializer.Deserialize<PhotoV1>(JsonSerializer.Serialize(photo, GuideJson.Options), GuideJson.Options)!;
            marked.Marks = marks;
            var at = block.Photos.IndexOf(photo);
            if (at >= 0) block.Photos[at] = marked; else block.Photos.Insert(0, marked);
            changed.Add(block);
        }
        return changed;
    }

    public static List<MarkV1> Distinct(IEnumerable<MarkV1> marks)
    {
        var kept = new List<MarkV1>();
        foreach (var m in marks)
            if (kept.All(k => Overlap(k, m) <= MaxOverlap)) kept.Add(m);
        return kept;
    }

    static double Overlap(MarkV1 a, MarkV1 b)
    {
        var width = Math.Max(0, Math.Min(a.X + a.W, b.X + b.W) - Math.Max(a.X, b.X));
        var height = Math.Max(0, Math.Min(a.Y + a.H, b.Y + b.H) - Math.Max(a.Y, b.Y));
        var common = width * height;
        return common / (a.W * a.H + b.W * b.H - common);
    }

    public Task<MarkV1?> FindAsync(string url, string detail, string objectName)
    {
        var key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"v4|{url}|{detail.ToLowerInvariant()}")))[..24].ToLowerInvariant();
        var file = Path.Combine(settings.CacheDir, "focus", key + ".json");
        if (File.Exists(file))
        {
            var saved = JsonSerializer.Deserialize<MarkV1?>(File.ReadAllText(file));
            if (saved is not null) saved.Label = detail;
            return Task.FromResult(saved);
        }
        return running.GetOrAdd(key, _ => Task.Run(async () =>
        {
            await gate.WaitAsync();
            try
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                if (await PictureAsync(url, limit.Token) is not { } jpeg) return null;
                var focus = Read(await AskAsync(jpeg, Where(detail, objectName), limit.Token), detail);
                if (focus is not null && !Yes((await AskAsync(Crop(jpeg, focus), Check(detail, objectName), limit.Token))?["yes"])) focus = null;
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await File.WriteAllTextAsync(file, JsonSerializer.Serialize(focus));
                return focus;
            }
            catch (Exception ex) when (ex is ProviderException or HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidOperationException)
            {
                log.LogInformation("Photo focus failed: {Error}", ex.GetType().Name);
                return null;
            }
            finally { gate.Release(); running.TryRemove(key, out var _); }
        }));
    }

    static bool Yes(JsonNode? n) => n is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    static byte[] Crop(byte[] jpeg, MarkV1 f)
    {
        using var source = SKBitmap.Decode(jpeg);
        var area = SKRectI.Create((int)((f.X - 0.02) * source.Width), (int)((f.Y - 0.02) * source.Height), (int)((f.W + 0.04) * source.Width), (int)((f.H + 0.04) * source.Height));
        area.Intersect(SKRectI.Create(source.Width, source.Height));
        using var part = new SKBitmap();
        if (!source.ExtractSubset(part, area)) return jpeg;
        using var encoded = part.Encode(SKEncodedImageFormat.Jpeg, 85);
        return encoded.ToArray();
    }

    public static MarkV1? Read(JsonNode? answer, string label)
    {
        if (!Yes(answer?["found"]) || !Yes(answer?["sure"]) || answer!["box"] is not JsonArray { Count: 4 } box) return null;
        var c = box.Select(n => n is JsonValue v && v.TryGetValue<double>(out var d) ? d / 1000 : -1).ToArray();
        if (c.Any(v => v is < 0 or > 1)) return null;
        double w = c[2] - c[0], h = c[3] - c[1];
        if (w < MinSide || h < MinSide || w * h < MinArea || w * h > MaxArea) return null;
        return new MarkV1 { X = Math.Round(c[0], 3), Y = Math.Round(c[1], 3), W = Math.Round(w, 3), H = Math.Round(h, 3), Label = label };
    }

    async Task<byte[]?> PictureAsync(string url, CancellationToken ct)
    {
        using var response = await web.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxImageBytes) return null;
        await response.Content.LoadIntoBufferAsync(MaxImageBytes, ct);
        using var source = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync(ct));
        if (source is null) return null;
        var scale = Math.Min(1.0, (double)ModelSide / Math.Max(source.Width, source.Height));
        using var small = source.Resize(new SKImageInfo((int)(source.Width * scale), (int)(source.Height * scale)), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var jpeg = small?.Encode(SKEncodedImageFormat.Jpeg, 85);
        return jpeg?.ToArray();
    }

    static string Where(string detail, string objectName) => $$"""
        На фотографии — «{{objectName}}» или его часть. Покажи, где на ней «{{detail}}».
        Ответь только JSON {"found":true,"sure":true,"box":[x1,y1,x2,y2]} — левый верхний и правый нижний угол рамки в долях от 0 до 1000 по ширине и высоте.
        Отмечается только конкретный видимый предмет: купол, вход, окно, фигура, надпись и т. п. Если названо несколько таких предметов рядом — одна рамка вокруг них.
        found = false, если этого на фото не видно; если названо свойство или отсутствие чего-то (гладкие стены, без декора, цвет, фактура, стиль), а не предмет; если названо целое (ансамбль, композиция, фасад, общий вид, всё здание) или рамка заняла бы большую часть снимка; если это событие или устройство внутри стен.
        sure = true только если ты уверен, что рамка стоит именно на этом, а не на похожем рядом.
        """;

    static string Check(string detail, string objectName) => $$"""
        Это фрагмент фотографии («{{objectName}}»). Показано ли на нём крупно и в основном именно «{{detail}}» — так, что человек сразу это увидит?
        Ответь только JSON {"yes":true} или {"yes":false}. Если на фрагменте в основном другое, видна лишь малая часть или ты сомневаешься — false.
        """;

    async Task<JsonNode?> AskAsync(byte[] jpeg, string text, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["model"] = settings.FastModel, ["temperature"] = 0, ["max_tokens"] = 200, ["response_format"] = new JsonObject { ["type"] = "json_object" },
            ["messages"] = new JsonArray(new JsonObject
            {
                ["role"] = "user",
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text },
                    new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + Convert.ToBase64String(jpeg) } }),
            }),
        };
        if (!string.IsNullOrWhiteSpace(settings.Reasoning)) body["reasoning_effort"] = settings.Reasoning;
        var root = await HttpJson.SendAsync(model, "cloud-llm", () =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"{settings.BaseUrl.TrimEnd('/')}/chat/completions") { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new("Bearer", settings.ApiKey);
            return request;
        }, 45, ct);
        return JsonNode.Parse(CardJson.StripFence(root["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "{}"));
    }
}
