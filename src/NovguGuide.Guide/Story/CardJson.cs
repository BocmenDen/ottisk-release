namespace NovguGuide.Guide.Story;

public static class CardJson
{

    public static string StripFence(string s)
    {
        s = s.Trim();
        if (!s.StartsWith("```")) return s;
        var nl = s.IndexOf('\n');
        var end = s.LastIndexOf("```", StringComparison.Ordinal);
        return nl > 0 && end > nl ? s[(nl + 1)..end] : s;
    }
}
