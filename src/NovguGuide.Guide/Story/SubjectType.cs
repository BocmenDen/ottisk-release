namespace NovguGuide.Guide.Story;

public static class SubjectType
{

    static readonly (string Type, string[] Words)[] Dictionary =
    [
        ("artifact", ["artifact", "иконостас", "предмет", "мебель", "врата", "крест", "скульпт", "надпис", "захорон", "гробниц", "реликви", "утварь", "колокол"]),
        ("fresco", ["fresco", "фреск", "роспис", "живопис", "мозаик", "mural"]),
        ("icon", ["icon", "икон"]),
        ("person", ["person", "человек", "персон", "личност", "люди"]),
        ("event", ["event", "событи"]),
        ("building_part", ["building_part", "часть", "придел", "элемент", "детал", "портал"]),
        ("building", ["building", "здани", "сооружен", "храм", "церк", "собор", "монастыр", "башн"]),
    ];

    public static string Normalize(string? raw)
    {
        var value = (raw ?? "").Trim().ToLowerInvariant();
        if (value == "building_part") return value;
        foreach (var (type, words) in Dictionary)
            if (words.Any(value.Contains)) return type;
        return "other";
    }
}
