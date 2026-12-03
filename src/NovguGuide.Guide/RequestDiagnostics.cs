using System.Text.Json.Nodes;

namespace NovguGuide.Guide;

public static class RequestDiagnostics
{
    static readonly AsyncLocal<JsonObject?> Current = new();

    public static JsonObject Begin() => Current.Value = new JsonObject();

    public static JsonObject? Snapshot => Current.Value;

    public static void Set(string key, JsonNode? value)
    {
        if (Current.Value is { } bag) lock (bag) bag[key] = value;
    }

    public static void Note(string text)
    {
        if (Current.Value is not { } bag) return;
        lock (bag)
        {
            if (bag["notes"] is not JsonArray notes) bag["notes"] = notes = new JsonArray();
            notes.Add(text);
        }
    }
}
