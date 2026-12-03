using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Story;

public sealed class StoryTranslator(StoryLlm llm, string model, string reasoning, string style = "guide")
{
    readonly Dictionary<string, string> memo = new(StringComparer.Ordinal);
    const int BatchChars = 4000;

    sealed record Slot(string Text, Action<string> Set);

    public async Task<StoryObjectV1> ObjectAsync(StoryObjectV1 o, CancellationToken ct)
    {
        var slots = new List<Slot>();
        Add(slots, o.Type, v => o.Type = v);
        Add(slots, o.Built, v => o.Built = v);
        Add(slots, o.Status, v => o.Status = v);
        await RunAsync(slots, ct);
        return o;
    }

    public async Task BlocksAsync(IEnumerable<BlockV1> blocks, CancellationToken ct)
    {
        var slots = new List<Slot>();
        foreach (var b in blocks) AddBlock(slots, b);
        await RunAsync(slots, ct);
    }

    public async Task StoryAsync(StoryV1 s, CancellationToken ct)
    {
        var slots = new List<Slot>();
        Add(slots, s.Object.Type, v => s.Object.Type = v);
        Add(slots, s.Object.Built, v => s.Object.Built = v);
        Add(slots, s.Object.Status, v => s.Object.Status = v);
        Add(slots, s.Essence, v => s.Essence = v);
        foreach (var b in s.Blocks) AddBlock(slots, b);
        foreach (var t in s.Timeline) { Add(slots, t.Date, v => t.Date = v); Add(slots, t.Text, v => t.Text = v); }
        foreach (var f in s.Facts) Add(slots, f.Text, v => f.Text = v);
        if (s.Map is { } map)
        {
            Add(slots, map.Title, v => map.Title = v);
            foreach (var p in map.Points) { Add(slots, p.Reason, v => p.Reason = v); Add(slots, p.See, v => p.See = v); }
        }
        for (int i = 0; i < s.Warnings.Count; i++) { var n = i; Add(slots, s.Warnings[n], v => s.Warnings[n] = v); }
        await RunAsync(slots, ct);
    }

    static void AddBlock(List<Slot> slots, BlockV1 b)
    {
        Add(slots, b.Title, v => b.Title = v);
        Add(slots, b.ForYou, v => b.ForYou = v);
        Add(slots, b.Text, v => b.Text = v);
        for (int i = 0; i < b.Look.Count; i++) { var n = i; Add(slots, b.Look[n], v => b.Look[n] = v); }
        foreach (var it in b.Items)
        {
            Add(slots, it.Title, v => it.Title = v); Add(slots, it.Text, v => it.Text = v); Add(slots, it.Date, v => it.Date = v);
            Add(slots, it.Value, v => it.Value = v); Add(slots, it.Answer, v => it.Answer = v);
        }
        foreach (var e in b.Extras)
        {
            Add(slots, e.Text, v => e.Text = v); Add(slots, e.Who, v => e.Who = v); Add(slots, e.Value, v => e.Value = v);
            Add(slots, e.Caption, v => e.Caption = v); Add(slots, e.LeftTitle, v => e.LeftTitle = v); Add(slots, e.Left, v => e.Left = v);
            Add(slots, e.RightTitle, v => e.RightTitle = v); Add(slots, e.Right, v => e.Right = v); Add(slots, e.Answer, v => e.Answer = v);
        }
    }

    static readonly Regex Cyrillic = new(@"\p{IsCyrillic}", RegexOptions.Compiled);

    static void Add(List<Slot> slots, string? text, Action<string> set)
    {
        if (string.IsNullOrWhiteSpace(text) || !Cyrillic.IsMatch(text)) return;
        slots.Add(new Slot(text, set));
    }

    static string StyleNote(string style) => style switch
    {
        "chronicle" => " The source is written as an old Russian chronicle. Render it as an English chronicler of the Middle Ages would: annalistic entries that open with the date (\"In the year 1045 …\"; \"In that same year …\"), " +
                       "events strung together with \"And …\" (\"And he laid the foundation, and set up …, and it came to pass …\"), third person, past tense, a measured solemn tone, a few archaic words (thus, whereof, did build, ere long, was consecrated, \"it is told that\" for legends) — " +
                       "never more than one or two per sentence and never anything a modern reader cannot follow. No Russianisms, no transliterated archaic words (not \"bysti\", \"grad\", \"leto\"), no modern slang; do not invent signs, speeches or details.",
        "kids" => " The source is a text for a child, written as a game of detective work. Keep and even strengthen that voice in English: short punchy sentences (up to 12 words), speak to the child as \"you\", " +
                  "use hooks such as \"Imagine …\", \"Can you spot …?\", \"Guess what …\", \"Look closely!\", keep every question, task and riddle a question, task or riddle (translate answers as answers), explain hard words in simple ones. " +
                  "Do not make it babyish and do not add facts, numbers or sizes.",
        "art" => " The source is for an art and culture lover: keep a thoughtful, precise tone and the exact art terms.",
        "basic" => " The source is a plain neutral reference text: keep it neutral, plain and factual.",
        _ => " The source is spoken by a tour guide standing at the site: keep a lively spoken tone, with addresses such as \"notice …\", \"look up at …\".",
    };

    string Prompt =>
        "You translate texts of a city-guide app from Russian into natural, simple English. Translate every item faithfully: " +
        "do not add, drop or explain facts, names, dates or numbers. Keep citation markers like [1] or [2, 3] exactly where they are. " +
        "Personal names and place names — the usual English form if there is one, otherwise transliteration. " +
        "Centuries in Roman numerals become ordinal words (\"XV век\" → \"15th century\"). Keep the tone (a child-friendly text stays child-friendly). " +
        StyleNote(style) + " Return only JSON: {\"items\":[{\"id\":\"…\",\"text\":\"…\"}]} with the same ids.";

    async Task RunAsync(List<Slot> slots, CancellationToken ct)
    {
        foreach (var s in slots.Where(s => memo.ContainsKey(s.Text))) s.Set(memo[s.Text]);
        var todo = slots.Where(s => !memo.ContainsKey(s.Text)).Select(s => s.Text).Distinct().ToList();
        var batch = new List<string>();
        var size = 0;
        foreach (var t in todo)
        {
            if (batch.Count > 0 && size + t.Length > BatchChars) { await TranslateAsync(batch, ct); batch = []; size = 0; }
            batch.Add(t); size += t.Length;
        }
        if (batch.Count > 0) await TranslateAsync(batch, ct);
        foreach (var s in slots.Where(s => memo.ContainsKey(s.Text))) s.Set(memo[s.Text]);
    }

    static readonly Regex Cite = new(@"\[\d+(?:\s*,\s*\d+)*\]", RegexOptions.Compiled);

    async Task TranslateAsync(List<string> texts, CancellationToken ct)
    {
        var user = new StringBuilder("Translate each item:\n");
        var input = new JsonArray(texts.Select((t, i) => (JsonNode)new JsonObject { ["id"] = $"t{i + 1}", ["text"] = t }).ToArray());

        user.Append(input.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        var schema = StoryLlm.Obj(new JsonObject { ["items"] = StoryLlm.Arr(StoryLlm.Obj(new JsonObject { ["id"] = StoryLlm.Str(), ["text"] = StoryLlm.Str() })) });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var call = await llm.JsonWholeAsync(model, reasoning, Prompt, user.ToString(), schema, "translation",
            Math.Min(16000, 1000 + texts.Sum(t => t.Length) / 2), 0.1, () => Math.Round(sw.Elapsed.TotalSeconds, 2), ct);
        var root = JsonNode.Parse(StripFence(call.Text));
        var arr = (root as JsonArray ?? root?["items"] as JsonArray) ?? [];
        foreach (var it in arr.OfType<JsonObject>())
        {
            var idStr = it["id"]?.ToString() ?? "";
            if (!int.TryParse(idStr.TrimStart('t'), out var n) || n < 1 || n > texts.Count) continue;
            var src = texts[n - 1];
            var en = it["text"]?.ToString()?.Trim() ?? "";
            if (en.Length == 0) continue;

            var want = Cite.Matches(src).Select(m => m.Value).ToList();
            var got = Cite.Matches(en).Select(m => m.Value).ToList();
            if (!want.OrderBy(x => x).SequenceEqual(got.OrderBy(x => x)))
                en = (Cite.Replace(en, "").Trim() + (want.Count > 0 ? " " + string.Join(" ", want.Distinct()) : "")).Replace(" .", ".");
            memo[src] = en;
        }
    }

    static string StripFence(string t)
    {
        t = t.Trim();
        var m = Regex.Match(t, @"^```(?:json)?\s*(.*?)\s*```$", RegexOptions.Singleline);
        return m.Success ? m.Groups[1].Value : t;
    }
}
