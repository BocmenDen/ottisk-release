using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Story;

public sealed class OpenAiStream(HttpClient http, string baseUrl, string apiKey)
{
    public const string Name = "cloud-llm";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(baseUrl) && !string.IsNullOrWhiteSpace(apiKey);

    public async Task<LlmStreamStats> ChatAsync(string model, string? reasoningEffort, string system, string user, int maxTokens, double temperature,
        Action<string> onPiece, Func<double> clock, int timeoutSeconds, CancellationToken ct, JsonObject? responseFormat = null)
    {
        var body = new JsonObject
        {
            ["model"] = model, ["stream"] = true, ["temperature"] = temperature, ["max_tokens"] = maxTokens,
            ["stream_options"] = new JsonObject { ["include_usage"] = true },
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = system }, new JsonObject { ["role"] = "user", ["content"] = user }),
        };
        if (!string.IsNullOrWhiteSpace(reasoningEffort)) body["reasoning_effort"] = reasoningEffort;
        if (responseFormat is not null) body["response_format"] = responseFormat;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        var stats = new LlmStreamStats();
        var started = clock();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/chat/completions")
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!resp.IsSuccessStatusCode)
            {
                var code = (int)resp.StatusCode;

                throw code == 429 ? ProviderException.RateLimited(Name, $"{Name}: лимит запросов (429).") : ProviderException.Unavailable(Name, $"{Name} вернул {code}.");
            }
            await using var stream = await resp.Content.ReadAsStreamAsync(timeout.Token);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var tail = new StringBuilder();
            while (await reader.ReadLineAsync(timeout.Token) is { } line)
            {

                if (!line.StartsWith("data:", StringComparison.Ordinal)) { if (tail.Length < 2000) tail.Append(line); continue; }
                var data = line[5..].Trim();
                if (data == "[DONE]") break;
                JsonNode? d;
                try { d = JsonNode.Parse(data); } catch (JsonException) { continue; }
                var choice = d?["choices"]?.AsArray().FirstOrDefault();
                if (choice?["delta"]?["content"]?.GetValue<string>() is { Length: > 0 } piece)
                {
                    stats.FirstTokenAt ??= Math.Round(clock(), 2);
                    onPiece(piece);
                }
                if (choice?["finish_reason"]?.GetValue<string>() is { Length: > 0 } fin) stats.DoneReason = fin == "length" ? "length" : "stop";
                if (d?["usage"] is JsonObject u)
                {
                    stats.PromptTokens = u["prompt_tokens"]?.GetValue<int>();
                    stats.OutputTokens = u["completion_tokens"]?.GetValue<int>();
                    var total = u["total_tokens"]?.GetValue<int>();
                    if (total is int t && stats.PromptTokens is int pt && stats.OutputTokens is int ot && t > pt + ot) stats.ReasoningTokens = t - pt - ot;
                }
            }

            if (stats.DoneReason is null && System.Text.RegularExpressions.Regex.Match(tail.ToString(), @"""code""\s*:\s*(\d+)") is { Success: true } em)
                stats.StreamError = em.Groups[1].Value;
            stats.DoneReason ??= "aborted";
            var end = clock();
            stats.PromptSeconds = Math.Round((stats.FirstTokenAt ?? end) - started, 1);
            stats.OutputSeconds = Math.Round(end - (stats.FirstTokenAt ?? end), 1);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw ProviderException.Timeout(Name, $"{Name} не ответил за {timeoutSeconds} с.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw ProviderException.Unavailable(Name, $"{Name} недоступен.", ex);
        }
        return stats;
    }
}
