using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Story;

public sealed class StoryService(HttpClient http, GuideOptions guide, StoryOptions options)
{
    readonly StoryLlm llm = new(http, options);
    public StorySources Sources { get; } = new(http, guide, options, new StoryLlm(http, options));
    readonly StoryEnrichment enrichment = new(new PhotoFinder(http, guide, options.CacheDir));
    readonly StoryRoutes routes = new(http, guide, options.CacheDir);

    public async Task<StoryResult> BuildAsync(StoryObject obj, StoryProfile p, string variant, string profileName, CancellationToken ct,
        bool parallelKnowledge = true, bool enrich = true, IReadOnlyList<StoryFragment>? fixedFragments = null,
        Func<StoryResult, Task>? onBlocks = null, Func<string, Task>? onStage = null, Func<StoryResult, Task>? onChecked = null)
    {

        var sw = Stopwatch.StartNew();
        double Now() => Math.Round(sw.Elapsed.TotalSeconds, 2);
        p.Style = StoryPrompts.NormStyle(p.Style);
        var r = new StoryResult { ObjectId = obj.Id, ObjectName = obj.Name, Variant = variant, ProfileName = profileName, Profile = p, Model = options.Model };

        var archives = options.Visual?.FromArchivesAsync(obj, ct);

        if (onStage is not null) await onStage("search");
        List<StoryFragment> fragments;
        ObjectSourceCache? cache = null;
        if (fixedFragments is not null) { fragments = [.. fixedFragments]; r.SourcesFromCache = true; }
        else
        {
            cache = await Sources.EnsureAsync(obj, p, Now, r, ct);
            fragments = StorySources.SelectFragments(obj, cache, p, options);
        }
        r.Fragments = fragments;
        r.Timings["sources"] = Now();
        if (onStage is not null && fragments.Count > 0) await onStage("read");
        if (fragments.Count == 0) { r.Warnings.Add("Не нашлось источников об объекте — рассказ не составлен."); return r; }

        var knowledge = Sources.LoadKnowledge(obj.Id);
        var stale = knowledge is null || fragments.Any(f => !knowledge.SourceUrls.Contains(f.Url));
        r.KnowledgeFromCache = !stale;
        Task<ObjectKnowledge?> kTask = Task.FromResult(knowledge);
        if (stale)
        {
            var kFragments = cache is null ? fragments
                : StorySources.SelectFragments(obj, cache, new StoryProfile { Depth = "detailed", Interests = cache.CoveredInterests.Where(i => i != "").Take(4).ToList() }, options);

            foreach (var f in fragments.Where(f => kFragments.All(x => x.Url != f.Url))) kFragments.Add(f with { N = kFragments.Count + 1 });
            kTask = Extract(obj, kFragments, Now, r, ct);
            if (!parallelKnowledge) { await kTask; r.Timings["knowledge"] = Now(); }
        }
        var warmKnowledge = parallelKnowledge && stale ? null : await kTask;

        var pagePhotos = options.Visual?.FromPagesAsync(obj, cache?.Pages.Select(x => x.Url).ToList() ?? [], ct);
        Task<StoryResult>? visual = null;
        var told = new TaskCompletionSource<List<StoryStep>>(TaskCreationOptions.RunContinuationsAsynchronously);

        var warnings = Warnings(warmKnowledge, fragments);
        var seen = warmKnowledge?.Facts.Where(f => p.SeenFactIds.Contains(f.Id)).Select(f => f.Text).ToList() ?? [];
        var user = StoryPrompts.NarratorUser(obj, p, fragments, warnings, seen, Known(warmKnowledge, fragments, p));
        var listKey = variant == "steps" || StoryPrompts.IsFlow(variant) ? "steps" : "paragraphs";
        if (variant == "flowx") user = StoryPrompts.ExtrasText(p) + "\n\n" + user;
        if (variant == "blocks")
        {

            r.BlockPlan = StoryBlocks.Build(p, fragments, warmKnowledge ?? Sources.LoadKnowledge(obj.Id), obj.Type);
            user = user.Replace("Если по интересу во фрагментах почти ничего нет, честно скажи об этом одной фразой в первом шаге и проведи сбалансированный рассказ, ничего не выдумывая.",
                "Если по интересу во фрагментах почти ничего нет, проведи сбалансированный рассказ, ничего не выдумывая.");
            if (options.Visual is not null && r.BlockPlan.Blocks.Where(b => b.Id is "architecture" or "inside" && b.Form == "cards").ToList() is { Count: > 0 } held)
            {
                visual = VisualBlocksAsync(obj, p, held, user, told.Task, archives!, pagePhotos!, kTask, fragments, Now, ct);
                r.VisualBlocks = held.Select(b => b.Id).ToHashSet();
                r.BlockPlan.Blocks.RemoveAll(held.Contains);
                r.BlockPlan.Held = held.Count;
            }
            user = StoryPrompts.ExtrasText(p) + "\n" + StoryBlocks.PromptText(r.BlockPlan, p) + Complement(r.VisualBlocks, r.BlockPlan.Held) + "\n" + user;
        }
        var firstText = new Regex($"\"{listKey}\"\\s*:\\s*\\[\\s*\\{{[^{{}}]*?\"text\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"", RegexOptions.Singleline);
        var narratorStarted = Now();
        if (onStage is not null) await onStage("write");
        LlmCall call;
        try
        {
            call = await llm.JsonAsync(options.Model, options.NarratorReasoning, StoryPrompts.NarratorSystem(variant), user, StoryPrompts.NarratorSchema(variant), "story",
                p.Depth == "detailed" ? 12000 : 9000, options.Temperature, Now, ct, mark: s => firstText.IsMatch(s));
        }
        catch (ProviderException ex)
        {
            r.Warnings.Add($"Рассказчик недоступен: {ex.Code}.");
            told.TrySetResult([]);
            r.Timings["done"] = Now();
            return r;
        }
        r.LlmCalls += call.Attempts;
        r.Raw = call.Text;
        r.Timings["narratorStart"] = narratorStarted;
        if (call.Stats.FirstTokenAt is double ft) r.Timings["firstToken"] = ft;
        if (call.MarkAt is double fs) r.Timings["firstStep"] = fs;
        r.Timings["text"] = Now();
        r.Timings["narratorSeconds"] = call.Seconds;
        if (call.Stats.DoneReason != "stop") r.Warnings.Add($"Рассказчик завершился: {call.Stats.DoneReason}.");
        try { r.Steps = Parse(call.Text, variant); }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {

            r.Warnings.Add($"Рассказчик вернул JSON не по схеме: {ex.Message}");
            try
            {
                call = await llm.JsonAsync(options.Model, options.NarratorReasoning, StoryPrompts.NarratorSystem(variant), user, StoryPrompts.NarratorSchema(variant), "story",
                    p.Depth == "detailed" ? 12000 : 9000, options.Temperature, Now, ct);
                r.LlmCalls += call.Attempts;
                r.Steps = Parse(call.Text, variant);
            }
            catch (Exception again) when (again is ProviderException or JsonException or InvalidOperationException) { r.Warnings.Add("Рассказчик не ответил по схеме и со второй попытки."); }
        }
        if (variant is "flowx" or "blocks") StoryExtras.Validate(r.Steps, fragments, p.Style, r.Warnings);
        if (variant == "blocks")
        {
            StoryBlockAssembly.Apply(r, fragments);
            try { r.Essence = Tolerant(CardJson.StripFence(call.Text))?["essence"] is JsonValue ev && ev.TryGetValue<string>(out var es) && es.Trim().Length > 0 ? es.Trim() : null; }
            catch (JsonException) { }
        }
        r.Words = Words(r.Steps);
        if (onStage is not null) await onStage("check");

        knowledge = await kTask;
        r.Knowledge = knowledge;
        r.Timings["knowledgeReady"] = Now();

        r.Issues = StoryChecks.Run(r.Steps, fragments, knowledge is null ? null : Renumber(knowledge, fragments), obj, p.Style);
        r.Timings["checked"] = Now();

        if (await Repair(r, fragments, Now, ct) > 0)
        {
            var fixedIssues = r.Issues.Where(i => i.FixedTo is not null).ToList();
            r.Issues = StoryChecks.Run(r.Steps, fragments, knowledge is null ? null : Renumber(knowledge, fragments), obj, p.Style);
            r.Repairs = fixedIssues.Select(i => new StoryRepair { StepId = i.StepId, Kind = i.Kind, Before = i.Original, After = i.FixedTo ?? "" }).ToList();
            r.Words = Words(r.Steps);
            r.Timings["repaired"] = Now();
        }

        if (variant == "blocks" && r.Steps.Count > 0)
        {
            var repeated = StoryFinal.RemoveRepeats(r.Steps);
            StoryFinal.Fit(r.Steps, p.Depth switch { "short" => 0, "detailed" => 3, _ => 2 }, r.BlockPlan!.StepsMax - r.BlockPlan.Held);
            r.Words = Words(r.Steps);
            r.Warnings.Add($"Финальная проверка: повторов убрано {repeated}, в тексте {r.Words}.");
        }

        told.TrySetResult(r.Steps.ToList());
        if (onChecked is not null && r.Steps.Count > 0) await onChecked(r);
        if (visual is not null)
        {
            var v = await visual;
            r.Pool = v.Pool; r.LlmCalls += v.LlmCalls; r.Warnings.AddRange(v.Warnings); r.Issues.AddRange(v.Issues);
            StoryFinal.RemoveRepeats(v.Steps, r.Steps);

            v.Steps.RemoveAll(s => (s.Items?.Count ?? 0) == 0);

            r.Steps.InsertRange(Math.Min(1, r.Steps.Count), v.Steps);
            r.Words = Words(r.Steps);
            r.Timings["visualReady"] = Now();
            if (onChecked is not null && r.Steps.Count > 0) await onChecked(r);
        }

        if (enrich)
        {
            if (onStage is not null) await onStage("photos");
            var routesTask = options.Routes ? routes.BuildAsync(obj, p, ct) : Task.FromResult(new List<StoryRoute>());

            var headerTask = variant == "blocks" ? routes.HeaderAsync(obj, knowledge, ct) : Task.FromResult<StoryHeader>(null!);
            await enrichment.RunAsync(obj, r, knowledge, p.SeenFactIds, ct);
            r.Timings["enriched"] = Now();

            if (onBlocks is not null) await onBlocks(r);
            if (options.Routes)
            {
                if (onStage is not null) await onStage("map");
                try { r.Routes = await routesTask; await Task.WhenAll(new RouteCaptions(llm, options).ApplyAsync(r, p, Now, ct), WebHours(r, obj, ct)); }
                catch (Exception ex) when (ex is not OperationCanceledException) { r.Warnings.Add("Маршруты не построены: " + ex.Message); }
                r.Timings["routes"] = Now();
            }
            if (variant == "blocks")
            {
                try { r.Header = await headerTask; } catch (Exception ex) when (ex is not OperationCanceledException) { r.Warnings.Add("Шапка: " + ex.Message); }
                r.Header ??= new StoryHeader { Title = obj.Name, Type = StoryPrompts.TypeName(obj.Type) };
                r.Nearby = StoryRoutes.Nearby(r.Routes, r.Header.Lat, r.Header.Lon);
            }
        }
        r.Timings["done"] = Now();
        return r;
    }

    async Task<StoryResult> VisualBlocksAsync(StoryObject obj, StoryProfile p, List<StoryBlockSpec> held, string user, Task<List<StoryStep>> told, Task<List<PoolPhoto>> archives, Task<List<PoolPhoto>> pages,
        Task<ObjectKnowledge?> kTask, IReadOnlyList<StoryFragment> fragments, Func<double> now, CancellationToken ct)
    {
        var v = new StoryResult { ObjectId = obj.Id, ObjectName = obj.Name, Profile = p, BlockPlan = new StoryBlockPlan { Blocks = held } };
        try
        {
            var knowledge = await kTask;
            var named = options.Visual!.FromSubjectsAsync(obj, knowledge, ct);
            v.Pool = (await archives).Concat(await pages).Concat(await named).DistinctBy(x => x.Url).ToList();
            var skeleton = "Напиши ТОЛЬКО блок-шаги ниже: без шага «Что перед вами», без других шагов и без essence; остальной рассказ пишется отдельно.\n" +
                string.Join("\n", held.Select(b => $"• Блок-шаг block = \"{b.Id}\", title = «{b.Title}»: text — 1–2 предложения о том, на что здесь смотреть, со ссылкой [n]; items — {b.Instruction}.")) +
                $"\nОБЪЁМ: text — одно предложение, text пункта — до {(p.Depth == "detailed" ? 22 : 15)} слов. Только то, что видно или хранится внутри." +
                "\nДОСТОВЕРНОСТЬ. Не придумывай даты и имена; ничего, чего нет во фрагментах.\n";
            var said = string.Join("\n", (await told.WaitAsync(ct)).Select(s => StoryChecks.StripCites($"{s.Title}: {s.Text} " + string.Join(" ", (s.Items ?? []).Select(i => $"{i.Title}. {i.Text}")))));
            async Task<List<StoryStep>> Draft(string extra, bool byPhotos)
            {
                var prompt = skeleton + extra + "\n" + user + (byPhotos && v.Pool.Count > 0 ? VisualPool.Prompt(v.Pool) : "");
                var call = await llm.JsonAsync(options.Model, options.NarratorReasoning, StoryPrompts.NarratorSystem("blocks"), prompt, StoryPrompts.NarratorSchema("blocks"), "story", 6000, options.Temperature, now, ct);
                v.LlmCalls += call.Attempts;
                var draft = new StoryResult { ObjectId = obj.Id, ObjectName = obj.Name, Profile = p, BlockPlan = v.BlockPlan, Steps = Parse(call.Text, "blocks"), Warnings = v.Warnings };
                StoryExtras.Validate(draft.Steps, fragments, p.Style, v.Warnings);
                StoryBlockAssembly.Apply(draft, fragments);
                return draft.Steps.Where(s => held.Any(b => b.Id == s.Block)).ToList();
            }
            v.Steps = await Draft("УЖЕ РАССКАЗАНО в других разделах. Дословно не повторяй; карточки дополняют рассказ: как деталь выглядит и где её разглядеть. Каждый блок-шаг ниже обязателен, даже если о деталях уже упоминали, — в нём не меньше двух карточек:\n" + said + "\n", byPhotos: true);

            if (held.Any(b => v.Steps.All(s => s.Block != b.Id)))
            {
                var again = await Draft("", byPhotos: false);
                v.Steps.AddRange(again.Where(s => v.Steps.All(x => x.Block != s.Block)));
            }
            for (var i = 0; i < v.Steps.Count; i++) v.Steps[i].Id = $"v{i + 1}";
            var verified = knowledge is null ? null : Renumber(knowledge, fragments);
            v.Issues = StoryChecks.Run(v.Steps, fragments, verified, obj, p.Style);
            if (await Repair(v, fragments, now, ct) > 0) v.Issues = StoryChecks.Run(v.Steps, fragments, verified, obj, p.Style);
        }
        catch (Exception ex) when (ex is ProviderException or JsonException or InvalidOperationException)
        {
            v.Warnings.Add($"Визуальные блоки не составлены: {(ex as ProviderException)?.Code ?? ex.GetType().Name}.");
        }
        return v;
    }

    static string Complement(IReadOnlySet<string> visual, int held) => held == 0 ? ""
        : $"Разделы {string.Join(" и ", visual.Select(b => b == "inside" ? "«Внутри»" : "«Архитектура»"))} с карточками деталей напишутся после тебя: перечень и описание видимых деталей (конструкция, материалы, купола, двери, предметы) оставь им, " +
          "а в своих шагах рассказывай, почему так сделано, о людях, событиях и значении.\n";

    static int Words(IEnumerable<StoryStep> steps) => steps.Sum(s => FastText.WordCount(StoryChecks.StripCites(s.Text))
        + (s.Items ?? []).Sum(i => FastText.WordCount(StoryChecks.StripCites($"{i.Title} {i.Text} {i.Value} {i.Answer}"))));

    static readonly HashSet<string> Repairable = ["relation", "invented_location", "legend_as_fact", "lost_as_existing", "bad_ref", "wrong_ref", "cliche", "moves_visitor", "foreign", "unfinished"];

    async Task<int> Repair(StoryResult r, IReadOnlyList<StoryFragment> fragments, Func<double> clock, CancellationToken ct)
    {

        bool Fixable(StoryIssue i) => Repairable.Contains(i.Kind) || (i.Kind == "unsupported" && !i.Detail.Contains("не предание"));
        var groups = r.Issues.Where(i => Fixable(i) && i.Original.Length > 0).GroupBy(i => (i.StepId, i.Original)).ToList();
        if (groups.Count == 0) return 0;
        var items = groups.Select((g, n) => ($"e{n + 1}", g.Key.Original, string.Join("; ", g.Select(i => i.Detail).Distinct()))).ToList();
        var cited = groups.SelectMany(g => StoryChecks.Cites(g.Key.Original)).ToHashSet();
        var src = fragments.Where(f => cited.Contains(f.N)).ToList();
        if (src.Count == 0) src = [.. fragments];
        try
        {
            var call = await llm.JsonWholeAsync(options.FastModel, options.QueryReasoning, StoryPrompts.EditorSystem, StoryPrompts.EditorUser(items, src),
                StoryPrompts.EditorSchema(), "edit", 3000, 0.1, clock, ct);
            r.LlmCalls += call.Attempts;
            Directory.CreateDirectory(options.CacheDir);

            try { File.WriteAllText(Path.Combine(options.CacheDir, "last-editor-raw.txt"), string.Join("\n", items.Select(x => $"{x.Item1}: {x.Item2}")) + "\n---\n" + call.Text); }
            catch (IOException) { }
            var root = JsonNode.Parse(CardJson.StripFence(call.Text));

            var fixes = (root is JsonArray ra ? ra : root?["fixes"]) is JsonArray arr
                ? arr.OfType<JsonObject>().GroupBy(o => o["id"]?.ToString() ?? "").ToDictionary(g => g.Key, g => g.First()["text"]?.ToString()?.Trim() ?? "")
                : (root as JsonObject ?? []).Where(kv => kv.Value is JsonValue).ToDictionary(kv => kv.Key, kv => kv.Value!.ToString().Trim());
            var count = 0;
            for (var n = 0; n < groups.Count; n++)
            {
                if (!fixes.TryGetValue(items[n].Item1, out var to)) continue;
                var (stepId, original) = groups[n].Key;
                var step = r.Steps.FirstOrDefault(s => s.Id == stepId);
                if (step is null || !step.Text.Contains(original)) continue;
                step.Text = Regex.Replace(step.Text.Replace(original, to), @"[ \t]{2,}", " ").Trim();
                foreach (var i in groups[n]) i.FixedTo = to;
                count++;
            }
            r.Steps.RemoveAll(s => s.Text.Trim().Length == 0);
            return count;
        }
        catch (Exception ex) when (ex is ProviderException or JsonException or InvalidOperationException)
        {
            r.Warnings.Add($"Редактор не сработал: {(ex as ProviderException)?.Code ?? ex.GetType().Name}.");
            return 0;
        }
    }

    public async Task<(ObjectKnowledge? Knowledge, StoryResult Log)> PrepareKnowledgeAsync(StoryObject obj, IEnumerable<StoryProfile> profiles, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var r = new StoryResult { ObjectId = obj.Id };
        var cache = Sources.LoadCache(obj.Id);
        if (cache is null) { r.Warnings.Add("нет кэша источников"); return (null, r); }
        var all = new List<StoryFragment>();
        foreach (var p in profiles.Prepend(new StoryProfile { Depth = "detailed", Interests = cache.CoveredInterests.Where(i => i != "").Take(4).ToList() }))
            foreach (var f in StorySources.SelectFragments(obj, cache, p, options))
                if (all.All(x => x.Url != f.Url)) all.Add(f with { N = all.Count + 1 });
        var k = await Extract(obj, all, () => Math.Round(sw.Elapsed.TotalSeconds, 2), r, ct);
        return (k, r);
    }

    async Task<ObjectKnowledge?> Extract(StoryObject obj, List<StoryFragment> fragments, Func<double> clock, StoryResult r, CancellationToken ct)
    {
        var t0 = clock();
        try
        {
            var call = await llm.JsonWholeAsync(options.Model, options.KnowledgeReasoning, StoryPrompts.KnowledgeSystem, StoryPrompts.KnowledgeUser(obj, fragments),
                StoryPrompts.KnowledgeSchema(), "knowledge", 8000, 0.1, clock, ct);
            lock (r) r.LlmCalls += call.Attempts;
            Directory.CreateDirectory(options.CacheDir);
            File.WriteAllText(Path.Combine(options.CacheDir, "last-knowledge-raw.txt"), $"done={call.Stats.DoneReason} err={call.Stats.StreamError} out={call.Stats.OutputTokens} attempts={call.Attempts}\n" + call.Text);
            var k = JsonSerializer.Deserialize<ObjectKnowledge>(NormalizeKnowledge(CardJson.StripFence(call.Text)),
                new JsonSerializerOptions(JsonSerializerDefaults.Web) { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString }) ?? new();
            k.ObjectId = obj.Id;
            k.SourceUrls = fragments.OrderBy(f => f.N).Select(f => f.Url).ToList();
            k.UpdatedAt = DateTimeOffset.UtcNow;
            foreach (var e in k.Events) if (e.Year == 0) e.Year = null;
            k.Sources = fragments.OrderBy(f => f.N).ToList();
            var rep = StoryKnowledgeVerify.Apply(k, k.Sources);
            lock (r) r.Warnings.Add($"Знания проверены кодом: оставлено {rep.Kept}, номера источников исправлены {rep.Fixed}, без опоры в источнике выброшено {rep.Dropped}, преданий {rep.Traditions}.");
            Sources.SaveKnowledge(k);
            lock (r) r.Timings["knowledgeSeconds"] = Math.Round(clock() - t0, 2);
            return k;
        }
        catch (Exception ex) when (ex is ProviderException or JsonException)
        {
            lock (r) r.Warnings.Add($"Извлечение знаний не удалось: {(ex as ProviderException)?.Code ?? "json"}.");
            return null;
        }
    }

    static string NormalizeKnowledge(string json)
    {
        var root = JsonNode.Parse(json) as JsonObject ?? throw new JsonException("не объект");
        static JsonArray Items(JsonNode? n, string textKey) => n switch
        {
            JsonArray a => new JsonArray(a.Select(x => x is JsonObject o ? o.DeepClone() : new JsonObject { [textKey] = x?.ToString() ?? "" }).ToArray()),
            JsonObject o => new JsonArray(o.Select(kv => kv.Value is JsonObject v ? Merge(v, textKey == "concept" ? "concept" : textKey, kv.Key) : new JsonObject { [textKey] = kv.Key, ["value"] = kv.Value?.ToString() ?? "" }).ToArray()),
            _ => [],
        };
        static JsonNode Merge(JsonObject v, string key, string name) { var c = (JsonObject)v.DeepClone(); c[key] ??= name; return c; }
        foreach (var (key, text) in new[] { ("subjects", "name"), ("facts", "text"), ("events", "text"), ("traditions", "text"), ("conflicts", "description"), ("basics", "concept") })
        {
            var arr = Items(root[key], text);
            foreach (var it in arr.OfType<JsonObject>())
            {

                if (it[text] is null || it[text]!.ToString().Length == 0)
                    foreach (var alt in new[] { "text", "event", "fact", "tradition", "description", "name", "title", "value" })
                        if (alt != text && it[alt] is JsonValue av && av.ToString() is { Length: > 0 } atext) { it[text] = atext; break; }
                foreach (var (prop, val) in it.ToList())
                    if (prop is "sourceIds" or "aliases" && val is not JsonArray) it[prop] = new JsonArray();
                    else if (prop == "sourceIds" && val is JsonArray ids) it[prop] = new JsonArray(ids.Select(x => int.TryParse(x?.ToString(), out var n) ? (JsonNode)n : null).Where(x => x is not null).ToArray());
                    else if (prop == "year" && !(val is JsonValue yv && yv.TryGetValue<int>(out _))) it[prop] = int.TryParse(System.Text.RegularExpressions.Regex.Match(val?.ToString() ?? "", @"\d{3,4}").Value, out var y) ? y : 0;
                    else if (val is JsonValue sv && sv.TryGetValue<string>(out _) is false && prop is not "year") it[prop] = val.ToString();
            }
            root[key] = arr;
        }
        return root.ToJsonString();
    }

    static ObjectKnowledge Renumber(ObjectKnowledge k, IReadOnlyList<StoryFragment> fragments)
    {
        List<int> Map(List<int> ids) => ids.Select(i => i >= 1 && i <= k.SourceUrls.Count ? fragments.FirstOrDefault(f => f.Url == k.SourceUrls[i - 1])?.N ?? 0 : 0).Where(n => n > 0).Distinct().ToList();
        return new ObjectKnowledge
        {
            ObjectId = k.ObjectId, SourceUrls = fragments.Select(f => f.Url).ToList(),
            Subjects = k.Subjects.Select(s => new KnowledgeSubject { Name = s.Name, Aliases = s.Aliases, Type = s.Type, Preservation = s.Preservation, Location = s.Location, Date = s.Date, SourceIds = Map(s.SourceIds) }).ToList(),
            Facts = k.Facts, Events = k.Events, Traditions = k.Traditions, Conflicts = k.Conflicts, Basics = k.Basics,
        };
    }

    static List<string> Known(ObjectKnowledge? k, IReadOnlyList<StoryFragment> fragments, StoryProfile p)
    {
        if (k is null) return [];
        List<int> Map(List<int> ids) => ids.Select(i => i >= 1 && i <= k.SourceUrls.Count ? fragments.FirstOrDefault(f => f.Url == k.SourceUrls[i - 1])?.N ?? 0 : 0).Where(n => n > 0).Distinct().ToList();
        string Mark(string c) => c switch { "tradition" => "(предание) ", "hypothesis" => "(версия) ", _ => "" };
        var items = new List<string>();
        foreach (var e in k.Events) { var ids = Map(e.SourceIds); if (ids.Count > 0) items.Add($"• {Mark(e.Certainty)}{e.Date}: {e.Text} [{string.Join(", ", ids)}]"); }
        foreach (var f in k.Facts) { var ids = Map(f.SourceIds); if (ids.Count > 0) items.Add($"• {Mark(f.Certainty)}{f.Text} [{string.Join(", ", ids)}]"); }
        if (p.Legends != "none")
            foreach (var t in k.Traditions) { var ids = Map(t.SourceIds); if (ids.Count > 0) items.Add($"• (предание) {t.Text} [{string.Join(", ", ids)}]"); }
        return items.Take(45).ToList();
    }

    static List<string> Warnings(ObjectKnowledge? k, IReadOnlyList<StoryFragment> fragments)
    {
        if (k is null) return [];
        var rk = Renumber(k, fragments);
        var list = new List<string>();
        foreach (var s in rk.Subjects.Where(s => s.Preservation is "destroyed" or "lost" or "moved"))
            list.Add($"«{s.Name}» — {s.Preservation switch { "destroyed" => "погиб, уничтожен", "lost" => "утрачен", _ => "перенесён" + (s.Location.Length > 0 ? $" ({s.Location})" : "") }}");
        foreach (var c in k.Conflicts.Take(4)) list.Add($"источники расходятся: {c.Description}");
        return list;
    }

    async Task WebHours(StoryResult r, StoryObject obj, CancellationToken ct)
    {
        var need = r.Routes?.SelectMany(x => x.Points).Where(x => x.Hours.Length == 0 && (x.OnRoute || x.Interest >= 2)).Take(5).ToList() ?? [];
        if (need.Count == 0 || string.IsNullOrWhiteSpace(options.TavilyApiKey) && options.Search.Provider != "searxng") return;
        var tavily = WebSearchFactory.Create(http, options.Search, options.TavilyApiKey, options.CacheDir);
        var found = 0;
        foreach (var pt in need)
        {
            try
            {
                if (await StoryHours.WebAsync(tavily, pt.Name, obj.City, pt.Street, ct) is not { } h) continue;
                pt.Hours = h.Text; pt.HoursUrl = h.Url; pt.HoursSource = new Uri(h.Url).Host.Replace("www.", ""); found++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { }
        }
        r.Warnings.Add($"Режим работы из сети: найден у {found} из {need.Count} точек без данных OSM.");
    }

    internal static string FirstSentence(string t)
    {
        t = System.Text.RegularExpressions.Regex.Replace(t, @"\s+", " ").Trim();
        var m = System.Text.RegularExpressions.Regex.Match(t, @"^.{30,220}?[.!?](?=\s+\p{Lu}|$)");
        return m.Success ? m.Value : t.Length <= 220 ? t : t[..220].TrimEnd() + "…";
    }

    internal static JsonNode? Tolerant(string json)
    {
        using var doc = JsonDocument.Parse(json);
        static JsonNode? Conv(JsonElement e) => e.ValueKind switch
        {
            JsonValueKind.Object => Obj(e),
            JsonValueKind.Array => new JsonArray(e.EnumerateArray().Select(Conv).ToArray()),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => JsonValue.Create(e.Clone()),
        };
        static JsonObject Obj(JsonElement e)
        {
            var o = new JsonObject();
            foreach (var p in e.EnumerateObject()) o[p.Name] = Conv(p.Value);
            return o;
        }
        return Conv(doc.RootElement);
    }

    public static List<StoryStep> Parse(string json, string variant)
    {
        var root = Tolerant(CardJson.StripFence(json)) as JsonObject ?? throw new JsonException("не объект");
        static string S(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : "";
        static List<string> L(JsonNode? n) => (n as JsonArray ?? []).Select(S).Where(x => x.Length > 0).ToList();
        var steps = new List<StoryStep>();
        var flow = StoryPrompts.IsFlow(variant);
        if (variant is "steps" || flow)
        {
            var plan = root["plan"] as JsonArray ?? [];
            var arr = root["steps"] as JsonArray ?? [];
            for (var i = 0; i < arr.Count; i++)
            {

                var pl = i < plan.Count ? plan[i] as JsonObject : null;
                var planTitle = i < plan.Count && plan[i] is JsonValue ? S(plan[i]) : S(pl?["title"]);
                if (arr[i] is not JsonObject st) continue;
                steps.Add(new StoryStep
                {
                    Id = $"s{steps.Count + 1}", Title = S(st["title"]) is { Length: > 0 } t ? t : planTitle,
                    Gist = S(pl?["gist"]) is { Length: > 0 } g ? g : S(st["gist"]),
                    Anchors = L(pl?["anchors"]) is { Count: > 0 } a ? a : L(st["anchors"]),
                    Text = S(st["text"]).Replace("\r", ""), Topics = L(st["topics"]),
                    Focus = flow ? (S(pl?["focus"]) is { Length: > 0 } fc ? fc : S(st["focus"])) : null,
                    Look = flow ? (st["look"] is JsonArray ? L(st["look"]) : S(st["look"]) is { Length: > 0 } one ? [one] : []) : null,
                    Question = flow && S(st["question"]) is { Length: > 0 } q ? q : null,
                    QuestionAnswer = flow && S(st["questionAnswer"]) is { Length: > 0 } qa ? qa : (flow ? S(st["question_answer"]) is { Length: > 0 } qa2 ? qa2 : null : null),
                    Extras = variant is "flowx" or "blocks" ? StoryExtras.Parse(st["extras"]) : null,
                    Block = variant == "blocks" && (S(st["block"]) is { Length: > 0 } bl ? bl : S(pl?["block"])) is { Length: > 0 } blk ? blk : null,
                    Items = variant == "blocks" ? StoryBlocks.ParseItems(st["items"]) : null,
                });

                if (variant == "blocks" && StoryBlocks.Nested(st["items"]) is { } nested && steps[^1] is var last)
                {
                    last.Items = StoryBlocks.ParseItems(nested.List);
                    if (nested.Text.Length > 0) last.Text = (last.Text + " " + nested.Text).Trim();
                }
            }
        }
        else
        {
            foreach (var n in root["paragraphs"] as JsonArray ?? [])
                steps.Add(n is JsonObject o
                    ? new StoryStep { Id = $"p{steps.Count + 1}", Text = S(o["text"]).Replace("\r", ""), Topics = L(o["topics"]) }
                    : new StoryStep { Id = $"p{steps.Count + 1}", Text = S(n).Replace("\r", "") });
        }
        return steps.Where(s => s.Text.Length > 0 || s.Items is { Count: > 0 }).ToList();
    }
}
