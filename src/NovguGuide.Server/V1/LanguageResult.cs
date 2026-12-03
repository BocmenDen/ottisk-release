using System.Text.Json;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Server.V1;

public static class LanguageResult
{
    public static object Russian(object? value) => Apply(value, node => { if (!V1Lang.Raw) new RussianPass().Fix(node); });

    public static object English(object? value) => Apply(value, node => new EnglishPass().Fix(node));

    static object Apply(object? value, Action<System.Text.Json.Nodes.JsonNode?> fix)
    {
        if (value is null || value is IResult) return value!;
        var node = JsonSerializer.SerializeToNode(value, value.GetType(), GuideJson.Options);
        fix(node);
        return Results.Json(node, GuideJson.Options);
    }
}
