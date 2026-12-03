using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Story;

public sealed class RouteCaptions(StoryLlm llm, StoryOptions options)
{

    public static string Stem(string word) => word.ToLowerInvariant()[..Math.Min(5, word.Length)];

    public async Task ApplyAsync(StoryResult r, StoryProfile p, Func<double> clock, CancellationToken ct)
    {
        var pts = r.Routes?.SelectMany(x => x.Points).Where(x => x.Extract.Length > 0).DistinctBy(x => x.Name).ToList() ?? [];
        if (pts.Count == 0) return;
        var ids = pts.Select((x, i) => (Id: $"p{i + 1}", P: x)).ToList();
        var interests = p.Interests.Count > 0 ? string.Join(", ", p.Interests.Select(i => StoryBlocks.InterestName.GetValueOrDefault(i, i))) : "особых интересов не указал";
        var system = "Ты пишешь рекомендации «куда дальше» к точкам на карте для одного посетителя, который только что осмотрел объект. " +
                     "Для каждой точки — see: 1–2 фразы, всего до 30 слов, которые ПРЯМО говорят, почему эта точка будет интересна именно ему: " +
                     "что там конкретно (из выдержки) и как это связано с его интересами или с объектом, который он только что видел (связь — только если она следует из выдержки: тот же век, тот же заказчик, та же тема, продолжение истории). " +
                     "Формула: ПОЧЕМУ ВАМ (явно назови интерес посетителя или связь с только что осмотренным объектом) + ЧТО ТАМ (конкретный факт из выдержки). " +
                     "Примеры формы: «Если вам интересна архитектура — здесь …», «Продолжение истории, которую вы только что услышали: …», «Для любителя икон: …». " +
                     "Если связи с интересами нет — скажи прямо, чем место выделяется (самое старое, единственное, главное) — только если это есть в выдержке. Без шаблона «Посетите…», «Это место…». " +
                     "Все факты, имена, даты и числа — только из выдержки к точке; ничего не добавляй и не обещай того, чего в выдержке нет. " +
                     $"Язык: {(p.Style == "kids" ? StoryPrompts.StyleText(p) : "простой современный, на «вы», без архаизмов")}. " +
                     "Для маршрута — why: одна фраза, чем этот маршрут хорош именно для этого посетителя. Верни только JSON.";
        var user = new System.Text.StringBuilder();
        user.Append($"Посетитель только что осмотрел: {r.ObjectName}. Его интересы: {interests}.\n\nТочки:\n");
        foreach (var (id, pt) in ids) user.Append($"{id}. {pt.Name} ({pt.Kind}, ~{pt.Meters} м; {pt.Reason}): {pt.Extract}\n");
        user.Append("\nМаршруты:\n");
        for (int i = 0; i < r.Routes!.Count; i++) user.Append($"r{i + 1}. {r.Routes[i].Title}: {string.Join(" → ", r.Routes[i].Points.Where(x => x.OnRoute).Select(x => x.Name))}\n");
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["points"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject { ["id"] = new JsonObject { ["type"] = "string" }, ["see"] = new JsonObject { ["type"] = "string" } } } },
                ["routes"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject { ["id"] = new JsonObject { ["type"] = "string" }, ["why"] = new JsonObject { ["type"] = "string" } } } },
            },
        };
        try
        {
            var call = await llm.JsonWholeAsync(options.FastModel, options.QueryReasoning, system, user.ToString(), schema, "route_captions", 2500, 0.3, clock, ct);
            r.LlmCalls += call.Attempts;
            Directory.CreateDirectory(options.CacheDir);
            File.WriteAllText(Path.Combine(options.CacheDir, "last-routes-raw.txt"), call.Text);
            var root = StoryService.Tolerant(CardJson.StripFence(call.Text));
            static string Sv(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var x) ? x.Trim() : "";

            static string Field(JsonObject o, string field) => new[] { field, "see", "why", "text", "description", "recommendation", "caption" }.Select(f => Sv(o[f])).FirstOrDefault(x => x.Length > 0) ?? "";
            IEnumerable<(string Id, string Text)> Pairs(JsonNode? n, string field) => n switch
            {
                JsonArray a => a.OfType<JsonObject>().Select(o => (Sv(o["id"]), Field(o, field))),
                JsonObject o => o.Select(kv => (kv.Key, kv.Value is JsonObject oo ? Field(oo, field) : Sv(kv.Value))),
                _ => [],
            };
            static HashSet<string> St(string x) => System.Text.RegularExpressions.Regex.Matches(x, @"\p{L}{4,}").Select(m => Stem(m.Value)).ToHashSet();

            var frame = St("загляните зайдите зайти стоит стоить увидите увидеть узнаете узнать посмотрите посмотреть полюбуйтесь полюбоваться " +
                           "интересно интересный интересна интересует интересуетесь интересам интересов понравится любите любителям ценителям вашему вашим вашей " +
                           "если особенно именно здесь сюда рядом дальше после этого место места точка продолжение продолжить связь связан тема теме тему " +
                           "только только-что осмотрели видели который которая которое также можно будет может " + interests + " " + r.ObjectName);
            int replaced = 0;

            var pointsNode = root?["points"] ?? (root is JsonObject ro && ro.Any(kv => kv.Key.Length > 1 && kv.Key[0] == 'p' && char.IsDigit(kv.Key[1])) ? root : null);
            foreach (var (id, text) in Pairs(pointsNode, "see"))
            {
                var pt = ids.FirstOrDefault(x => x.Id == id).P;
                if (pt is null || text.Length == 0) continue;
                var src = St(pt.Extract + " " + pt.Name + " " + pt.Kind);
                var facts = St(text).Where(w => !frame.Contains(w)).ToList();

                var numsOk = System.Text.RegularExpressions.Regex.Matches(text, @"\d+").All(m => pt.Extract.Contains(m.Value));
                var names = System.Text.RegularExpressions.Regex.Matches(text, @"(?<=[^.!?«\s]\s+)\p{Lu}\p{Ll}{3,}").Select(m => Stem(m.Value));
                var allowedNames = St(pt.Extract + " " + pt.Name + " " + r.ObjectName);
                var namesOk = names.All(allowedNames.Contains);
                if (facts.Count > 0 && facts.Count(src.Contains) / (double)facts.Count >= 0.5 && numsOk && namesOk)
                    foreach (var same in r.Routes.SelectMany(x => x.Points).Where(x => x.Name == pt.Name)) same.See = text;
                else replaced++;
            }
            foreach (var (id, text) in Pairs(root?["routes"], "why"))
                if (int.TryParse(id.TrimStart('r'), out var n) && n >= 1 && n <= r.Routes.Count && text.Length > 0) r.Routes[n - 1].Why = text;
            if (replaced > 0) r.Warnings.Add($"Подписи точек без опоры на выдержку заменены выдержкой: {replaced}.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { r.Warnings.Add("Подписи маршрутов: " + ex.Message); }

        foreach (var pt in r.Routes!.SelectMany(x => x.Points).Where(x => x.See.Length == 0 || x.See == x.Extract))
        {
            var why = pt.Reason.Length > 0 ? char.ToUpperInvariant(pt.Reason[0]) + pt.Reason[1..] : "Рядом";
            pt.See = pt.Extract.Length > 0 ? $"{why}: {StoryService.FirstSentence(pt.Extract)}" : $"{why}: {pt.Kind} в {pt.Meters} м отсюда.";
        }
    }

}
