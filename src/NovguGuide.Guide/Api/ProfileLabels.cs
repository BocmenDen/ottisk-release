namespace NovguGuide.Guide.Api;

public static class ProfileLabels
{
    static readonly Dictionary<string, (string Ru, string En)> Labels = new()
    {
        ["interests"] = ("Что интереснее", "What interests you"),
        ["architecture"] = ("Архитектура", "Architecture"), ["historyPeople"] = ("История и люди", "History and people"),
        ["legends"] = ("Легенды", "Legends"), ["iconsFrescoes"] = ("Иконы и фрески", "Icons and frescoes"),
        ["interestArt"] = ("Искусство", "Art"), ["curiosities"] = ("Любопытные факты", "Curious facts"), ["traditions"] = ("Культура и традиции", "Culture and traditions"),
        ["style"] = ("Подача", "Style"),
        ["basic"] = ("Базовый", "Basic"), ["guide"] = ("Экскурсовод", "Tour guide"), ["kids"] = ("Для детей", "For children"),
        ["art"] = ("Ценитель искусства", "Art lover"), ["chronicle"] = ("Летописец", "Chronicler"),
        ["depth"] = ("Подробность", "Depth"),
        ["short"] = ("Коротко", "Short"), ["medium"] = ("Средне", "Medium"), ["detailed"] = ("Подробно", "Detailed"),
        ["withChild"] = ("Я с ребёнком", "I'm with a child"),
        ["transport"] = ("Как передвигаетесь", "Getting around"),
        ["museums"] = ("Музеи", "Museums"),
        ["walk"] = ("Пешком", "On foot"), ["car"] = ("Авто", "Car"),
        ["timeBudgetMinutes"] = ("Сколько времени", "How much time"),
        ["language"] = ("Язык", "Language"), ["ru"] = ("Русский", "Russian"), ["en"] = ("English", "English"),
    };

    public static string Get(string key, string language) => Labels.TryGetValue(key, out var l) ? (language == "en" ? l.En : l.Ru) : key;
}
