using System.Text.Json.Serialization;

namespace NovguGuide.Guide.Story;

public sealed class FastFragment
{
    public int N { get; set; }
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string Host { get; set; } = "";
    public string Query { get; set; } = "";
    public double Score { get; set; }
    public string Text { get; set; } = "";
    [JsonIgnore] public List<string> Chunks { get; set; } = [];
    [JsonIgnore] public List<string> AllWindows { get; set; } = [];
    [JsonIgnore] public double TavilyScore { get; set; }
    [JsonIgnore] public bool IsOverview { get; set; }
}

public sealed class LlmStreamStats
{
    public int? PromptTokens { get; set; }
    public int? OutputTokens { get; set; }
    public string? DoneReason { get; set; }
    public double PromptSeconds { get; set; }
    public double OutputSeconds { get; set; }
    public int ThinkingChars { get; set; }

    public int? ReasoningTokens { get; set; }

    public string? StreamError { get; set; }
    public double? FirstTokenAt { get; set; }
}
