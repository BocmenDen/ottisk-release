using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace NovguGuide.Sdk.Yandex;

public sealed class ImageSearchHit
{

    [JsonPropertyName("pageTitle")] public string? PageTitle { get; set; }

    [JsonPropertyName("pageUrl")] public string? PageUrl { get; set; }

    [JsonPropertyName("passage")] public string? Passage { get; set; }

    [JsonPropertyName("host")] public string? Host { get; set; }

    [JsonPropertyName("url")] public string? ImageUrl { get; set; }
}

public sealed class YandexSearchException(int statusCode, string body)
    : Exception($"Yandex Search API: HTTP {statusCode}: {(body.Length > 300 ? body[..300] + "…" : body)}")
{

    public int StatusCode { get; } = statusCode;

    public string Body { get; } = body;
}

public sealed class YandexSearchClient(HttpClient http, YandexSearchOptions options)
{

    public async Task<IReadOnlyList<ImageSearchHit>> SearchByImageAsync(byte[] image, CancellationToken ct = default)
    {
        var body = await PostAsync("/image/search_by_image",
            new { folderId = options.FolderId, data = Convert.ToBase64String(image) }, ct);
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.TryGetProperty("images", out var images)
            ? images.Deserialize<List<ImageSearchHit>>() ?? []
            : [];
    }

    private async Task<string> PostAsync(string path, object payload, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(options.RequestTimeout);
        using var req = new HttpRequestMessage(HttpMethod.Post, options.BaseUrl.TrimEnd('/') + path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Api-Key", options.ApiKey);
        req.Content = JsonContent.Create(payload);
        using var resp = await http.SendAsync(req, timeout.Token);
        var body = await resp.Content.ReadAsStringAsync(timeout.Token);
        if (!resp.IsSuccessStatusCode) throw new YandexSearchException((int)resp.StatusCode, body);
        return body;
    }
}
