using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Language;

public static class V1Lang
{
    sealed class Holder { public string Lang = "ru"; public bool Raw; }
    static readonly AsyncLocal<Holder?> current = new();

    public static void Begin() => current.Value = new Holder();
    public static void Set(string? lang)
    {
        if (lang is null) return;
        var l = lang.Trim().ToLowerInvariant().StartsWith("en") ? "en" : "ru";
        if (current.Value is { } h) h.Lang = l; else current.Value = new Holder { Lang = l };
    }

    public static void SetRaw(bool raw) { if (current.Value is { } h) h.Raw = raw; }
    public static bool Raw => current.Value?.Raw ?? false;
    public static string Current => current.Value?.Lang ?? "ru";
    public static bool IsEn => Current == "en";
}

public sealed partial class EnglishPass
{

    public string? Subject { get; set; }

    public JsonNode? Fix(JsonNode? node)
    {

        if (node is JsonObject root && (root["object"] ?? root["story"]?["object"]) is JsonObject so && so["name"]?.GetValue<string>() is { } sn)
            Subject ??= PlaceNames.En(so["id"]?.GetValue<string>(), sn);
        Walk(node, Subject);
        return node;
    }

    void Walk(JsonNode? node, string? place)
    {
        switch (node)
        {
            case JsonArray a:
                foreach (var x in a) Walk(x, place);
                break;
            case JsonObject o:
                if (o["name"] is JsonValue nv && nv.TryGetValue(out string? name) && name is not null)
                {
                    var id = o["id"] is JsonValue iv && iv.TryGetValue(out string? s) ? s : null;
                    var en = PlaceNames.En(id, name);
                    o["name"] = en;
                    place = en;
                }
                foreach (var key in o.Select(kv => kv.Key).ToList())
                {
                    var child = o[key];
                    if (child is JsonValue v && v.TryGetValue(out string? text) && text is not null && PlaceNames.HasCyrillic(text))
                        o[key] = Field(key, text, place);
                    else Walk(child, place);
                }
                break;
        }
    }

    string Field(string key, string text, string? place) => key switch
    {
        "address" => PlaceNames.Translit(text),
        "caption" => Caption(text, place ?? Subject),
        "author" => Author(text),
        "title" => Title(text),
        _ => PlaceNames.Translit(text),
    };

    static string Caption(string text, string? place)
    {
        var year = Year().Match(text) is { Success: true } m ? $" ({m.Value})" : "";
        return place is null ? PlaceNames.Translit(text) : place + year;
    }

    static string Author(string text)
    {
        if (PastVu().Match(text) is { Success: true } m) return $"PastVu, photo no. {m.Groups[1].Value}";
        if (text.StartsWith("иллюстрация статьи Википедии", StringComparison.OrdinalIgnoreCase)) return "illustration from the Wikipedia article";
        if (text.StartsWith("иллюстрация", StringComparison.OrdinalIgnoreCase)) return "illustration from Wikimedia Commons";
        return PlaceNames.Translit(text);
    }

    static string Title(string text)
    {
        var t = text.Trim();
        if (WikiSuffix().Match(t) is { Success: true } m) return "Wikipedia (Russian): " + PlaceNames.Translit(m.Groups[1].Value.Trim());
        return PlaceNames.En(null, t);
    }

    [GeneratedRegex(@"\b(1[0-9]{3}|20[0-9]{2})\b")] private static partial Regex Year();
    [GeneratedRegex(@"PastVu,\s*\S+\s*№\s*(\d+)")] private static partial Regex PastVu();
    [GeneratedRegex(@"^(.*)\s+[—-]\s+Википедия$")] private static partial Regex WikiSuffix();

    public static string Error(string code, string message)
    {
        if (!PlaceNames.HasCyrillic(message)) return message;
        foreach (var (re, en) in Errors)
            if (re.Match(message) is { Success: true } m)
                return Regex.Replace(en, @"\$(\d)", g => m.Groups[int.Parse(g.Groups[1].Value)].Value);
        return code switch
        {
            "validation_failed" => "The request is invalid.",
            "not_found" or "object_not_found" => "The place was not found.",
            "request_timeout" => "The request took too long.",
            "payload_too_large" => "The request is too large.",
            "unsupported_media_type" => "Unsupported Content-Type.",
            "internal_error" => "Internal server error.",
            _ when code.StartsWith("provider") => "An external service failed. Please try again later.",
            _ => "The request could not be processed.",
        };
    }

    static readonly (Regex, string)[] Errors =
    [
        (new(@"^Координаты вне диапазона"), "Coordinates are out of range."),
        (new(@"^Профиль заполнен неверно"), "The profile is invalid."),
        (new(@"^radius вне диапазона"), "radius is out of range."),
        (new(@"^Нужен query или lat и lon"), "Either query or lat and lon is required."),
        (new(@"^include — не больше (\d+)"), "include: at most $1 place IDs."),
        (new(@"^(\S+) вернул (\d+)"), "$1 returned $2."),
        (new(@"^Запрос не уложился в (\d+) с"), "The request did not finish within $1 s."),
        (new(@"^Тело запроса не является корректным JSON[^(]*(\(поле ([^)]+)\))?"), "The request body is not valid JSON of the expected shape."),
        (new(@"^Тело запроса больше допустимого"), "The request body is too large."),
        (new(@"^Неподдерживаемый Content-Type"), "Unsupported Content-Type."),
        (new(@"^Внутренняя ошибка сервера"), "Internal server error."),
        (new(@"^Объект .* не найден|не найден"), "The place was not found."),
        (new(@"^Фото больше (\d+) МБ"), "The photo is larger than $1 MB."),
    ];
}
