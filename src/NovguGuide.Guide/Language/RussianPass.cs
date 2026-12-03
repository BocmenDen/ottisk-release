using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Language;

public sealed class RussianPass
{

    static readonly HashSet<string> TextKeys = new(StringComparer.Ordinal)
    {
        "text", "title", "caption", "essence", "reason", "see", "look", "answer", "who", "leftTitle", "rightTitle", "left", "right", "message", "warnings", "forYou", "status", "built", "type",
    };

    static readonly HashSet<string> Droppable = new(StringComparer.Ordinal) { "text", "essence", "reason", "see", "look", "answer", "who", "message", "warnings", "forYou" };

    public string? Subject { get; set; }

    public int Changed { get; private set; }

    public JsonNode? Fix(JsonNode? node)
    {
        if (V1Lang.Raw) return node;
        if (node is JsonObject root && (root["object"] ?? root["story"]?["object"]) is JsonObject so && so["name"]?.GetValue<string>() is { } sn)
            Subject ??= sn;
        Walk(node, null, Subject);
        return node;
    }

    void Walk(JsonNode? node, string? key, string? place)
    {
        switch (node)
        {
            case JsonArray a:
                for (int i = 0; i < a.Count; i++)
                {
                    if (a[i] is JsonValue v && v.TryGetValue(out string? s) && s is not null && key is not null && TextKeys.Contains(key))
                    {
                        var c = Text(key, s, place);
                        if (c != s) { a[i] = c; Changed++; }
                    }
                    else Walk(a[i], key, place);
                }

                if (key is not null && TextKeys.Contains(key))
                    for (int i = a.Count - 1; i >= 0; i--)
                        if (a[i] is JsonValue ev && ev.TryGetValue(out string? es) && es is { Length: 0 }) a.RemoveAt(i);
                break;
            case JsonObject o:
                if (o["name"] is JsonValue nv && nv.TryGetValue(out string? nm) && nm is not null) place = nm;
                foreach (var k in o.Select(kv => kv.Key).ToList())
                {
                    var child = o[k];
                    if (child is JsonValue v && v.TryGetValue(out string? s) && s is not null)
                    {
                        string? c = k switch
                        {
                            "title" when o["url"] is JsonValue u && u.TryGetValue(out string? url) => SourceTitle(s, url),
                            "name" => ForeignScript.HasCyrillic(s) ? ForeignScript.CleanRu(s) : s,
                            "address" => ForeignScript.Has(s) ? (ForeignScript.HasCyrillic(s) ? ForeignScript.CleanRu(s) : "") : s,
                            _ when TextKeys.Contains(k) => Text(k, s, place),
                            _ => null,
                        };
                        if (c is not null && c != s) { o[k] = c; Changed++; }
                    }
                    else Walk(child, k, place);
                }
                break;
        }
    }

    string Text(string key, string s, string? place)
    {
        if (!ForeignScript.Has(s)) return s;
        if (key == "caption") return Caption(s, place ?? Subject);

        if (!ForeignScript.HasCyrillic(s)) return Droppable.Contains(key) ? "" : s;
        return ForeignScript.CleanRu(s);
    }

    static string Caption(string text, string? place)
    {
        if (ForeignScript.HasCyrillic(text))
        {
            var cleaned = ForeignScript.CleanRu(text);
            return cleaned.Length >= 3 ? cleaned : place ?? "";
        }
        var year = Regex.Match(text, @"\b(1[0-9]\d\d|20\d\d)\b");
        return place is null ? "" : year.Success ? $"{place} ({year.Value})" : place;
    }

    static string SourceTitle(string title, string url)
    {
        if (!ForeignScript.Has(title)) return title;
        if (ForeignScript.HasCyrillic(title)) { var c = ForeignScript.CleanRu(title); if (c.Length >= 3) return c; }
        return Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : "";
    }
}
