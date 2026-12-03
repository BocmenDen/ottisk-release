using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Story;

public sealed class StoryBlockSpec
{
    public string Id { get; set; } = "";

    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";

    public string Form { get; set; } = "text";

    public string ForWhom { get; set; } = "";

    public string Instruction { get; set; } = "";

    public bool Mandatory { get; set; }

    public bool Last { get; set; }
    public double Material { get; set; }
}

public sealed class StoryBlockItem
{
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public string Date { get; set; } = "";
    public string Value { get; set; } = "";
    public string Answer { get; set; } = "";

    public string Mark { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public string PhotoHint { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore] public int PhotoN { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public StoryMedia? Photo { get; set; }
}

public sealed class StoryBlockPlan
{
    public List<StoryBlockSpec> Blocks { get; set; } = [];

    public int Held { get; set; }
    public int StepsMin { get; set; }
    public int StepsMax { get; set; }
    public int WordsMin { get; set; }
    public int WordsMax { get; set; }
    public int FirstStepWords { get; set; }

    public List<string> MissingInterests { get; set; } = [];

    public List<string> ScarceInterests { get; set; } = [];
    public List<string> Dropped { get; set; } = [];
}

public static class StoryBlocks
{

    static readonly Dictionary<string, Regex> Topic = new()
    {
        ["creation"] = R(@"постро|основа|основан|заложи|заложе|возвед|сооруж|строител|мастер|заказ"),
        ["architecture"] = R(@"архитект|фасад|свод|глав[аыу]|кладк|стен[аыо]|портал|окн[аоы]|купол|барабан|апсид|кровл|этаж|пилястр|лопатк|столп|неф|притвор|колонн"),
        ["architecture_details"] = R(@"фасад|портал|окн[аоы]|крест|двер|надпис|наличник|резьб|кладк|карниз|фриз|ниш[аие]|декор|орнамент"),
        ["frescoes"] = R(@"фреск|роспис|изображ|живопис"),
        ["icons"] = R(@"икон|иконостас|образ[аеуы ]|лик[аио ]|деисус"),
        ["people"] = R(@"купец|купц|мастер|княз|архиеп|владык|владел|игумен|основател|родил|умер|скончал|архитектор|художник"),
        ["war"] = R(@"войн|оккупац|осад|разруш|бомб|фронт|оборон|сражен|немецк"),
        ["restoration"] = R(@"реставрац|восстанов|раскоп|археолог|находк|консервац"),
        ["legends"] = R(@"предани|легенд|сказани|чуд[оае]|чудес|житие|житию"),
        ["religion"] = R(@"освящ|престол|служб|святын|мощ[иея]|посвящ|богослуж|молит|прихож|епарх"),
        ["curiosities"] = R(@"необычн|редк|единствен|впервые|любопытн|интересн|загадк"),
        ["city"] = R(@"улиц|площад|квартал|город[аеу ]|набережн"),
        ["daily_life"] = R(@"жил[иа ]|быт|хозяйств|трапез|кухн|лавк"),
        ["crafts"] = R(@"ремесл|мастерск|торгов|лавк|купец|купц|промысл"),
        ["museum"] = R(@"музе|экспозиц|экспонат|коллекци|выставк|фонд[аеуы ]|хранит"),
    };
    static Regex R(string p) => new(p, RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex ArchTerm = R(@"\b(закомар\w*|апсид\w*|барабан\w*|неф\w*|притвор\w*|портал\w*|пилястр\w*|лопатк\w*|фриз\w*|свод\w*|кладк\w*|плинф\w*|руст\w*|нервюр\w*|аркатур\w*|позакомарн\w*|четверик\w*|восьмерик\w*|трапезн\w*|паперт\w*|подклет\w*|шатр\w*|кокошник\w*|наличник\w*|карниз\w*|столп\w*|хор[ыа]\b|галере\w*|контрфорс\w*|звонниц\w*|фронтон\w*|антресол\w*|мезонин\w*|пилон\w*|ниш\w*|арк\w*)\b");
    static readonly Regex ArtTerm = new(@"фреск|роспис|икон|иконостас|мозаик|темпер|орнамент|рельеф|резьб|деисус|иконограф|композиц|граффит", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Quote = new("«[^»]{30,260}»", RegexOptions.Compiled);
    static readonly Regex Measure = R(@"\b\d+(?:[.,]\d+)?\s*(?:м\b|метр|см\b|км\b|кг\b|пуд|тонн|%|раз\b|человек|икон|глав|колокол|этаж|ступен|окон|сажен|аршин|вершк)");

    public static readonly Dictionary<string, string> InterestName = new()
    {
        ["creation"] = "история создания", ["architecture"] = "архитектура", ["architecture_details"] = "архитектурные детали", ["frescoes"] = "фрески",
        ["icons"] = "иконы", ["people"] = "люди", ["war"] = "война", ["restoration"] = "реставрация", ["legends"] = "предания", ["religion"] = "религия и традиции",
        ["curiosities"] = "необычные факты", ["city"] = "город вокруг", ["daily_life"] = "быт", ["crafts"] = "ремёсла и торговля",
        ["museum"] = "музеи",
    };

    public static string StyleName(string style) => style switch
    {
        "kids" => "для ребёнка", "basic" => "базовый", "art" => "для ценителя искусства и культуры", "chronicle" => "летописец", _ => "экскурсовод",
    };

    public static int TopicHits(string interest, IReadOnlyList<StoryFragment> fragments) =>
        Topic.TryGetValue(interest, out var rx) ? fragments.Count(f => rx.Matches(f.Text).Count >= 2) : fragments.Count;

    public static StoryBlockPlan Build(StoryProfile p, IReadOnlyList<StoryFragment> fragments, ObjectKnowledge? k, StoryObjectType type = StoryObjectType.Minor)
    {
        var plan = new StoryBlockPlan();

        (plan.StepsMin, plan.StepsMax, plan.WordsMin, plan.WordsMax, plan.FirstStepWords, var freeSteps) = p.Depth switch
        {
            "short" => (3, 4, 150, 250, 50, 0),
            "detailed" => (7, 10, 600, 850, 120, 2),
            _ => (5, 7, 350, 500, 90, 1),
        };
        var all = string.Join("\n", fragments.Select(f => f.Text));
        var subjects = k?.Subjects ?? [];
        int Subj(params string[] types) => subjects.Count(s => types.Contains(s.Type));
        var events = k?.Events.Count(e => e.Year is > 0 && e.Certainty != "tradition") ?? 0;
        if (events == 0) events = Regex.Matches(all, @"\b1[0-9]{3}\b|\b[0-9]{3}\b год").Count / 2;
        var facts = k?.Facts.Count(f => f.Certainty == "fact") ?? 0;
        var traditions = k?.Traditions.Count ?? 0;
        if (traditions == 0) traditions = Regex.Matches(all, "предани|легенд", RegexOptions.IgnoreCase).Count >= 2 ? 1 : 0;
        if (p.Legends == "none") traditions = 0;

        foreach (var i in p.Interests.Where(InterestName.ContainsKey))
        {
            var hits = TopicHits(i, fragments);
            if (i == "legends" && traditions > 0) continue;
            if (i == "curiosities" && facts >= 3) continue;
            if (hits == 0) plan.MissingInterests.Add(i);
            else if (hits == 1) plan.ScarceInterests.Add(i);
        }
        bool Wants(params string[] keys) => p.Interests.Take(2).Any(keys.Contains) && !keys.All(plan.MissingInterests.Contains);
        string? MainOf(params string[] keys) => p.Interests.Take(2).FirstOrDefault(keys.Contains);
        string Why(string? interest) => interest is null ? "" : $"вы выбрали интерес «{InterestName.GetValueOrDefault(interest, interest)}»";

        var candidates = new List<(StoryBlockSpec Spec, int Priority)>();
        void Add(int priority, StoryBlockSpec s)
        {
            if (candidates.Any(c => c.Spec.Id == s.Id)) return;
            if (s.Material > 0) candidates.Add((s, priority)); else plan.Dropped.Add($"{s.Title}: нет материала");
        }

        var emphasis = type switch
        {
            StoryObjectType.Church => new[] { "inside", "people" },
            StoryObjectType.Monastery => ["context", "history"],
            StoryObjectType.Fortress => ["history", "architecture"],
            StoryObjectType.Monument => ["people", "legends"],
            StoryObjectType.Museum => ["inside"],
            StoryObjectType.Civil => ["history", "architecture"],
            StoryObjectType.Archaeology => ["history", "legends"],
            _ => [],
        };
        var hidden = type switch
        {
            StoryObjectType.Fortress => new[] { "inside", "people" },
            StoryObjectType.Civil => ["inside"],
            StoryObjectType.Archaeology => ["architecture"],
            _ => [],
        };
        int Pr(string id, string? interest, int dflt) => interest is not null ? (p.Interests.IndexOf(interest) == 0 ? 10 : 30) : emphasis.Contains(id) ? 15 : dflt;
        var compactArch = type is StoryObjectType.Monument or StoryObjectType.Museum && !Wants("architecture", "architecture_details");

        string Cards(string? interest)
        {
            var (min, max) = p.Depth switch { "short" => (2, 2), "detailed" => (3, 4), _ => (2, 3) };
            var more = interest is null ? 0 : 1;
            return min == max ? $"{min + more}" : $"{min + more}–{max + more}";
        }

        var hi = MainOf("war", "restoration", "city");
        Add(0, new StoryBlockSpec
        {
            Id = "history", Kind = "core:history", Title = "Хронология", Form = "timeline", Mandatory = true, Material = events >= 3 ? 1 : 0, ForWhom = Why(hi),
            Instruction = (p.Depth switch { "short" => "3", "detailed" => "4–6", _ => "3–4" }) + " ключевых событий по порядку: основание, главные события, разрушения, реставрации, что сейчас — date ровно как во фрагменте, text — одно короткое предложение о том, что произошло, со ссылкой [n]; биографии и рассказ о людях сюда не входят" +
                          (type == StoryObjectType.Civil ? "; для гражданского здания — кто здесь жил или работал (только как сказано во фрагменте: владел ≠ жил)" : "") +
                          (type == StoryObjectType.Fortress ? "; для укрепления — оборона и осады" : ""),
        });
        if (!hidden.Contains("architecture"))
        {
            var ai = MainOf("architecture", "architecture_details");
            var archMaterial = Subj("building_part", "building") >= 1 || ArchTerm.Matches(all).Count >= 2;
            Add(0, compactArch
                ? new StoryBlockSpec { Id = "architecture", Kind = "core:architecture", Title = "Архитектура", Form = "text", Mandatory = true, Material = archMaterial ? 1 : 0,
                    Instruction = "коротко: автор, материал, символика — 2–4 предложения, только по фрагментам" }
                : new StoryBlockSpec { Id = "architecture", Kind = "core:architecture", Title = "Архитектура", Form = "cards", Mandatory = true, Material = archMaterial ? 1 : 0, ForWhom = Why(ai),
                    Instruction = "в text — стиль, материалы и особенности здания до 4 предложений со ссылками [n]; items — " + Cards(ai) +
                                  " детали «на что обратить внимание»: title — деталь (как во фрагменте), text — 1–2 предложения, что это и чем примечательно; только детали снаружи, которые описаны во фрагменте, и без выдуманного расположения" });
        }

        var iconsMaterial = StoryIcons.Wanted(p) && StoryIcons.HasMaterial(fragments);
        if (iconsMaterial || !hidden.Contains("inside"))
        {
            var ii = MainOf("icons", "frescoes", "museum");
            var exposition = Regex.Matches(all, "экспозиц|экспонат|коллекци|выставк", RegexOptions.IgnoreCase).Count;
            Add(Pr("inside", ii, 40), new StoryBlockSpec
            {
                Id = "inside", Kind = ii is not null ? "interest:" + ii : "cond:inside", Title = "Внутри", Form = "cards", ForWhom = Why(ii), Mandatory = iconsMaterial,
                Material = iconsMaterial || Subj("icon", "fresco", "artifact") >= 2 || TopicHits("icons", fragments) + TopicHits("frescoes", fragments) >= 2 || exposition >= 2 || ii == "museum" && TopicHits("museum", fragments) >= 2 ? 1 : 0,
                Instruction = Cards(ii) + " карточек: фрески, иконы, иконостас или главные экспонаты, что хранится внутри (рассказывай как о хранящемся, без приглашения войти): title — название как во фрагменте, text — 1–3 предложения: что это, кто и когда создал, чем примечательно, со ссылками [n]",
            });
        }

        var peopleInterest = MainOf("people", "creation");
        if (peopleInterest is not null || !hidden.Contains("people"))
        {
            var material = Subj("person") >= 1 || peopleInterest is not null && TopicHits("people", fragments) >= 1;
            Add(peopleInterest is not null ? 0 : Pr("people", null, 40), new StoryBlockSpec
            {
                Id = "people", Kind = peopleInterest is not null ? "interest:people" : "cond:people", Title = peopleInterest is not null ? "История и люди" : "Люди",
                Form = "cards", ForWhom = Why(peopleInterest), Mandatory = peopleInterest is not null && material, Material = material ? 1 : 0,
                Instruction = Cards(peopleInterest) + " карточек о людях: кто заказал и строил, архитекторы и художники, правители, настоятели, владельцы, реставраторы, известные посетители и их судьбы. " +
                              "title — имя как во фрагменте, text — 1–3 предложения о человеке и о том, что его связывает с объектом, — только то, что прямо сказано во фрагменте (владел ≠ жил, умер ≠ погиб), со ссылкой [n]. " +
                              "Не пересказывай события из хронологии: пиши о самом человеке. Если о людях сказано мало — меньше карточек, без домыслов",
            });
        }
        {
            var li = MainOf("legends", "curiosities");
            var wantedLegend = traditions > 0 && (p.Legends == "more" || p.Interests.Contains("legends"));
            Add(wantedLegend ? 0 : Pr("legends", li, 45), new StoryBlockSpec
            {
                Id = "legends", Kind = li is not null ? "interest:" + li : "cond:legends", Title = traditions > 0 && li != "curiosities" ? "Легенды и факты" : "Неожиданные факты", Form = "cards",
                Mandatory = wantedLegend, ForWhom = wantedLegend ? "вы любите предания" : Why(li), Material = traditions + facts >= 3 ? 1 : 0,
                Instruction = Cards(li) + " пунктов: предания и неожиданные факты; mark = tradition для предания (text начинается с «По преданию…») или document для факта из документов; title — короткий заголовок-находка; text — 1–2 предложения со ссылкой [n]" +
                              (traditions == 0 ? "; преданий нет — только документальные факты" : "; не больше одного предания"),
            });
        }
        Add(Pr("preservation", MainOf("restoration", "war"), 55), new StoryBlockSpec
        {
            Id = "preservation", Kind = MainOf("restoration", "war") is { } ri ? "interest:" + ri : "cond:preservation", Title = "Охрана и сохранность", Form = "text", ForWhom = Why(MainOf("restoration", "war")),
            Material = TopicHits("restoration", fragments) >= 1 || subjects.Any(s => s.Preservation is "destroyed" or "restored") ? 1 : 0,
            Instruction = "короткий шаг, 2–4 предложения: статус охраны (если есть во фрагментах), разрушения и реставрации, что с объектом происходит сейчас",
        });
        Add(Pr("context", MainOf("city"), 60), new StoryBlockSpec
        {
            Id = "context", Kind = MainOf("city") is not null ? "interest:city" : "cond:context", Title = "Объект в контексте", Form = "text", ForWhom = Why(MainOf("city")),
            Material = TopicHits("city", fragments) >= 2 ? 1 : 0,
            Instruction = "короткий шаг, 2–4 предложения: место объекта в истории города и края, связь с соседними объектами и ансамблем — только по фрагментам",
        });
        if (MainOf("religion") is { } rel)
            Add(Pr("meaning", rel, 50), new StoryBlockSpec { Id = "meaning", Kind = "interest:religion", Title = "Смысл и традиции", Form = "text", ForWhom = Why(rel), Material = 1,
                Instruction = "шаг о посвящении, святынях, службах и символике объекта — только то, что есть во фрагментах" });
        if (MainOf("daily_life", "crafts") is { } life)
            Add(Pr("life", life, 50), new StoryBlockSpec { Id = "life", Kind = "interest:" + life, Title = "Как здесь жили", Form = "text", ForWhom = Why(life), Material = 1,
                Instruction = "шаг о том, как здесь жили, работали и торговали — только по фрагментам" });

        var style = p.Style;
        StoryBlockSpec st = style switch
        {
            "kids" => new() { Id = "findit", Title = "Найди сам", Form = "tasks", Mandatory = true, Last = true, Material = 1,
                Instruction = p.Depth switch { "short" => "ровно 3", "detailed" => "5–6", _ => "4–5" } +
                    " вопросов-заданий, на каждый есть один проверяемый ответ. title — ВОПРОС со знаком «?»: ребёнок отвечает, посмотрев на объект снаружи или вспомнив этот рассказ; " +
                    "answer — сам ответ (число, форма, цвет, материал, кто или что изображено) и где это посмотреть или о каком месте рассказа вспомнить. Призыв без вопроса («Найди круглую башню») не годится. " +
                    "Виды вопросов перемешай, соседние — разные: посчитать («Сколько…?»), выбрать из двух («…: это или то?»), цвет, форма или материал, что изображено, загадка по рассказу. " +
                    "Спрашивай только о том, ответ на что прямо есть во фрагментах: числа, цвета, формы и изображения не придумывай; чего ребёнок не увидит снаружи и о чём не было в рассказе — не спрашивай. Не нашёл ответа — не задавай этот вопрос (ответ «не сказано» не годится); сам вопрос ответа не подсказывает; в answer без номеров источников" },
            "art" => new() { Id = "glossary", Title = "Язык искусства", Form = "glossary", Material = (ArchTerm.Matches(all).Concat(ArtTerm.Matches(all))).Select(m => m.Value.ToLowerInvariant()[..Math.Min(5, m.Value.Length)]).Distinct().Count() >= 3 ? 1 : 0,
                Instruction = "3–5 терминов искусства и зодчества, которые встречаются во фрагментах: title — термин, text — что это и как это видно именно у этого объекта, со ссылкой [n]" },
            "basic" => new() { Id = "numbers", Title = "Коротко в цифрах", Form = "numbers", Material = Measure.Matches(all).Count >= 2 ? 1 : 0,
                Instruction = "2–5 чисел (размеры, количества, сроки — не годы событий, они уже в Истории): value — число с единицей ровно как во фрагменте, text — что оно значит, одним предложением со ссылкой [n]" },
            "chronicle" => new() { Id = "voice", Title = "Из летописей и грамот", Form = "quote", Material = Quote.IsMatch(all) ? 1 : 0,
                Instruction = "1–2 цитаты из фрагментов почти дословно — лучше всего слова летописи или древнего документа: text — цитата, title — откуда она; затем 1–2 предложения летописным слогом о том, что эти слова сохранили" },
            _ => new() { Id = "voice", Title = "Голос эпохи", Form = "quote", Material = Quote.IsMatch(all) ? 1 : 0,
                Instruction = "1–2 цитаты из фрагментов почти дословно (летопись, документ, исследователь, очевидец): text — цитата, title — чьи это слова; затем 1–2 предложения, почему эти слова важны" },
        };
        st.Kind = "style:" + style; st.ForWhom = $"вы выбрали подачу «{StyleName(style)}»";
        Add(st.Mandatory ? 0 : 20, st);

        if (p.Knowledge == "expert")
            Add(40, new StoryBlockSpec { Id = "expert", Kind = "knowledge:expert", Title = "Для знатоков", Form = "cards", ForWhom = "вы указали, что хорошо знаете тему",
                Material = (k?.Conflicts.Count ?? 0) + (k?.Facts.Count(f => f.Certainty == "hypothesis") ?? 0) >= 1 || facts >= 8 ? 1 : 0,
                Instruction = Cards(null) + " карточек для знатока: редкие подробности, датировки, версии исследователей и в чём они расходятся, со ссылками [n]; без азов" });
        if (p.SeenFactIds.Count > 0)
            Add(45, new StoryBlockSpec { Id = "revisit", Kind = "revisit", Title = "Что вы могли не заметить", Form = "cards", ForWhom = "вы уже бывали здесь", Material = facts >= 6 ? 1 : 0,
                Instruction = Cards(null) + " карточек о деталях, о которых посетитель ещё не слышал: title — деталь, text — 1–2 предложения со ссылкой [n]" });

        Add(70, new StoryBlockSpec { Id = "hook", Kind = "cond:hook", Title = "Знаешь ли ты?", Form = "cards", Material = facts >= 3 ? 1 : 0,
            Instruction = "ровно 1 карточка: самый неожиданный подтверждённый факт, которого нет в других шагах: title — короткий крючок, text — 1–2 предложения со ссылкой [n]" });

        int Rank(StoryBlockSpec s)
        {
            var i = p.Interests.FindIndex(x => InterestName.TryGetValue(x, out var name) && s.ForWhom.Contains($"«{name}»"));
            return i < 0 ? int.MaxValue : i;
        }
        var room = plan.StepsMax - 1 - freeSteps;

        bool Develops(StoryBlockSpec s) => p.Interests.Count == 0 || p.Depth == "detailed" || Rank(s) < int.MaxValue || s.Id switch
        {
            "history" => p.Interests.Any(x => x is "creation" or "people" or "war" or "restoration"),
            "architecture" => p.Interests.Any(x => x is "architecture" or "architecture_details"),
            "inside" => p.Interests.Any(x => x is "icons" or "frescoes") || type == StoryObjectType.Museum,
            "people" => p.Interests.Any(x => x is "creation" or "people"),
            _ => true,
        };
        foreach (var (s, _) in candidates.OrderBy(c => c.Spec.Last ? 0 : Rank(c.Spec) < int.MaxValue ? 1 + Math.Min(Rank(c.Spec), 5) : c.Spec.Id switch { "history" => 7, "architecture" => 8, _ => 9 })
                     .ThenBy(c => c.Priority).ThenByDescending(c => c.Spec.Material))
        {
            if (s.Id == "hook" && plan.Blocks.Any(b => b.Id == "legends")) { plan.Dropped.Add("Знаешь ли ты?: факты уже в «Легендах и фактах»"); continue; }
            if (!Develops(s)) { plan.Dropped.Add($"{s.Title}: не развивает выбранные интересы"); continue; }
            if (plan.Blocks.Count >= room) { plan.Dropped.Add($"{s.Title}: не вошёл в лимит объёма"); continue; }
            plan.Blocks.Add(s);
        }

        plan.Blocks = plan.Blocks.OrderBy(b => b.Last ? 100 : b.Id == "history" ? 90 : Rank(b) < int.MaxValue ? Rank(b) : b.Id == "architecture" ? 20 : 30).ToList();
        return plan;
    }

    public static string PromptText(StoryBlockPlan plan, StoryProfile p)
    {
        var sb = new StringBuilder("\nСКЕЛЕТ РАССКАЗА (составлен по профилю посетителя, соблюдай его):\n");
        sb.Append("• Одно событие — в одном месте: события с датами пересказываются только в «Хронологии»; другие шаги и блоки их не повторяют.\n");
        sb.Append($"• ОБЪЁМ всей справки — {plan.WordsMin}–{plan.WordsMax} слов вместе с карточками, заданиями и хронологией — ориентир: убирай повторы и общие фразы, а не факты по интересу посетителя. Разделов {plan.StepsMin}–{plan.StepsMax}, считая блоки.\n");
        sb.Append("• ПЛАН ПРЕЖДЕ ТЕКСТА: в plan перечисли разделы только с материалом (близкие темы объедини) и у каждого в facts — какие факты он расскажет. " +
                  "Каждый факт — ровно в одном разделе; в тексте раздела — только его факты. Суть, вопросы и хронология могут опираться на уже сказанное. " +
                  "text раздела с карточками — одно предложение перехода: карточки он не пересказывает.\n");
        var storySteps = Math.Max(0, plan.StepsMax - 1 - plan.Blocks.Count - plan.Held);
        var main = plan.Blocks.FirstOrDefault(b => b.ForWhom.Length > 0 && !b.Last);
        sb.Append($"• Шаг 1 — «Что перед вами» (focus = basics, block = \"\"), около {plan.FirstStepWords} слов.\n");
        sb.Append(storySteps == 0 ? "• Других шагов, кроме первого и блоков ниже, нет.\n"
            : $"• Дальше — не больше {storySteps} шагов главной истории (block = \"\"), каждый 50–90 слов; только с новыми фактами, по главному интересу посетителя; нечего добавить — шага нет.\n");
        if (main is not null) sb.Append($"• Самый подробный раздел — «{main.Title}» (интерес посетителя): ему больше слов и деталей, чем остальным.\n");
        sb.Append("• Один раздел — один заголовок: заголовки не повторяют друг друга.\n");
        if (plan.Blocks.Count > 0) sb.Append("Все блок-шаги ниже ОБЯЗАТЕЛЬНЫ — у каждого поле block с его id:\n");
        foreach (var b in plan.Blocks)
        {
            var where = b.Last ? ", ПОСЛЕДНИМ шагом" : b.Id == "history" ? ", сразу после шага 1" : b.Id == "architecture" ? ", сразу после «Истории» (или после шага 1, если её нет)" : ", поставь туда, где он продолжает мысль предыдущего шага";
            sb.Append($"• Блок-шаг block = \"{b.Id}\", title = «{b.Title}»{where}: ");
            sb.Append(b.Form == "text" ? $"обычный шаг (text): {b.Instruction}.\n" : $"text — 1–2 предложения-перехода, которые подхватывают мысль предыдущего шага и подводят к блоку; items — {b.Instruction}{(b.Form is "cards" or "tasks" or "glossary" ? "; у пунктов про то, что видно глазами, заполни photo" : "")}.\n");
        }
        sb.Append("ПЕРЕХОДЫ. Первая фраза каждого шага (кроме первого) подхватывает предмет, событие или мысль из конца предыдущего шага — по времени, по тому же предмету, на контрасте, по причине (только если причина есть во фрагменте) или как другая сторона той же темы. " +
                  "Никаких анонсов: «перейдём к», «а теперь», «давайте», «в завершение», «следующий блок». Связь не должна добавлять фактов, которых нет во фрагментах.\n");
        sb.Append("Если по какому-то интересу материала нет, ничего о нём не придумывай и не пиши об этом — это сообщит приложение.\n");
        sb.Append("СУТЬ. В поле essence (в корне ответа, рядом с plan) — 1–2 предложения: чем объект известен и почему он важен, со ссылкой [n]; голосом роли.\n");
        sb.Append("ФОТО. У элемента блока про то, что можно увидеть глазами (часть здания, деталь, предмет внутри, то, что ребёнок ищет), заполни поле photo: 2–4 английских слова, как подписали бы снимок этой части на Wikimedia Commons (вид: «west facade», «apse», «iconostasis», «bell tower», «portal»). Код по ним подберёт снимок этого объекта; про событие, человека или число — оставь photo пустым.\n");
        sb.Append("ДОСТОВЕРНОСТЬ. Не придумывай даты и имена; если во фрагменте «около», «предположительно» — сохрани это. Не заполняй объём сценами, звуками, чувствами и бытом, которых нет во фрагментах.\n");
        return sb.ToString();
    }

    public static JsonObject ItemSchema() => StoryLlm.Obj(new JsonObject
    {
        ["title"] = StoryLlm.Str(), ["text"] = StoryLlm.Str(), ["date"] = StoryLlm.Str(), ["value"] = StoryLlm.Str(), ["answer"] = StoryLlm.Str(),
        ["mark"] = StoryLlm.Str("document | tradition — только в «Легендах и фактах»"),
        ["photo"] = StoryLlm.Str("2–4 английских слова для поиска снимка этой видимой части; пусто, если глазами не увидеть"),
        ["photo_n"] = StoryLlm.Int(),
    });

    public static bool IsKeyLike(string title) =>
        Regex.IsMatch(title, "^(text|cards?|title|item|timeline|numbers|tasks?|glossary|quote)$", RegexOptions.IgnoreCase)
        || Regex.IsMatch(title, "^[a-z][a-z0-9]*(?:[_-][a-z0-9]+)*$");

    public static (JsonArray List, string Text)? Nested(JsonNode? items) =>
        items is JsonObject o && o.Select(kv => kv.Value).OfType<JsonArray>().FirstOrDefault(a => a.Count > 0 && a.All(x => x is JsonObject)) is { } list
            ? (list, o["text"] is JsonValue v && v.TryGetValue<string>(out var text) ? text.Trim() : "") : null;

    public static List<StoryBlockItem>? ParseItems(JsonNode? node)
    {
        static string S(JsonNode? n) => n is JsonValue v ? (v.TryGetValue<string>(out var s) ? s.Trim() : v.ToString()) : "";
        IEnumerable<JsonNode?> items = node switch
        {
            JsonArray a => a,
            JsonObject o => o.Select(kv => kv.Value is JsonObject v ? (JsonNode)Merge(v, kv.Key) : new JsonObject { ["title"] = kv.Key, ["text"] = S(kv.Value) }),
            _ => [],
        };
        static JsonObject Merge(JsonObject v, string key) { var c = (JsonObject)v.DeepClone(); c["title"] ??= key; return c; }
        var list = new List<StoryBlockItem>();
        foreach (var n in items)
        {
            if (n is JsonValue) { list.Add(new StoryBlockItem { Text = S(n) }); continue; }
            if (n is not JsonObject o) continue;
            string F(params string[] keys) { foreach (var k in keys) if (S(o[k]) is { Length: > 0 } x) return x; return ""; }
            list.Add(new StoryBlockItem
            {
                Title = IsKeyLike(F("title", "term", "name", "task", "question", "who", "event")) ? "" : F("title", "term", "name", "task", "question", "who", "event"), Text = F("text", "description", "meaning", "caption", "quote", "fact").Trim('«', '»', '"', ' '),
                Date = F("date", "year"), Value = F("value", "number"), Answer = F("answer", "hint"), Mark = F("mark", "certainty", "type").ToLowerInvariant(), PhotoHint = F("photo", "photo_hint", "image"), PhotoN = int.TryParse(F("photo_n"), out var number) ? number : 0,
            });
        }
        return list.Where(i => i.Title.Length + i.Text.Length + i.Value.Length > 0).ToList();
    }

    public static int Validate(List<StoryStep> steps, IReadOnlyList<StoryFragment> fragments, List<string> warnings)
    {
        int dropped = 0;
        var byN = fragments.ToDictionary(f => f.N, f => f.Text);
        string Src(string s) { var ids = StoryChecks.Cites(s).Where(byN.ContainsKey).ToList(); return ids.Count > 0 ? string.Join("\n", ids.Select(i => byN[i])) : string.Join("\n", fragments.Select(f => f.Text)); }
        foreach (var st in steps.Where(s => s.Items is { Count: > 0 }))
        {
            var keep = new List<StoryBlockItem>();
            foreach (var it in st.Items!)
            {
                var src = Src(it.Title + " " + it.Text + " " + it.Answer);
                bool NumsOk(string s) => Regex.Matches(StoryChecks.StripCites(s), @"\d+").All(m => src.Contains(m.Value));
                var ok = st.Form switch
                {
                    "timeline" => it.Date.Length > 0 && Regex.Matches(it.Date, @"\d{3,4}").All(m => src.Contains(m.Value)) && StoryExtras.Support(it.Text, src) >= 0.4,
                    "numbers" => Regex.IsMatch(it.Value, @"\d") && Regex.Matches(it.Value, @"\d+").All(m => src.Contains(m.Value)) && it.Text.Length > 0,
                    "quote" => StoryChecks.StripCites(it.Text).Trim('«', '»', '"', ' ').Length >= 25 && StoryExtras.Support(it.Text, src) >= 0.7,
                    "glossary" => it.Title.Length > 0 && src.Contains(it.Title[..Math.Min(5, it.Title.Length)], StringComparison.OrdinalIgnoreCase) && StoryExtras.Support(it.Text, src) >= 0.35,

                    "tasks" => it.Title.Contains('?') && it.Answer.Trim().Length > 0 && NumsOk(it.Title + " " + it.Answer),
                    _ => it.Text.Length > 0 && StoryExtras.Support(it.Title + " " + it.Text, src) >= 0.5 && NumsOk(it.Text),
                };

                if (ok && st.Block == "legends")
                {
                    var legendWords = Regex.IsMatch(it.Title + " " + it.Text, "предани|легенд|сказани|поверь|по житию|чуд", RegexOptions.IgnoreCase);
                    it.Mark = it.Mark.StartsWith("trad") || legendWords ? "tradition" : "document";
                    if (it.Mark == "tradition" && !Regex.IsMatch(it.Text, "^(По преданию|Легенда|Предание|По легенде|Согласно преданию|По поверью|Говорят|Есть поверье|Существует (поверье|легенда|предание))", RegexOptions.IgnoreCase))
                        it.Text = "По преданию, " + char.ToLowerInvariant(it.Text[0]) + it.Text[1..];
                }
                if (ok) keep.Add(it); else dropped++;
            }
            st.Items = keep;
        }
        if (dropped > 0) warnings.Add($"Элементы блоков без опоры на источник выброшены: {dropped}.");
        return dropped;
    }

    public static string? MissingNote(StoryBlockPlan plan, string style)
    {
        if (plan.MissingInterests.Count == 0 && plan.ScarceInterests.Count == 0) return null;
        string Names(List<string> l) => string.Join(", ", l.Select(i => $"«{InterestName.GetValueOrDefault(i, i)}»"));
        var parts = new List<string>();
        if (plan.MissingInterests.Count > 0)
            parts.Add(style == "kids"
                ? $"Про {Names(plan.MissingInterests)} я ничего надёжного не нашёл — поэтому рассказал о самом главном."
                : $"По теме {Names(plan.MissingInterests)} для этого объекта не нашлось источников — поэтому мы рассказали о главном.");
        if (plan.ScarceInterests.Count > 0)
            parts.Add(style == "kids"
                ? $"Про {Names(plan.ScarceInterests)} нашлось совсем немного — всё, что есть, уже в рассказе."
                : $"Сведений по теме {Names(plan.ScarceInterests)} в источниках немного — всё найденное вошло в рассказ.");
        return string.Join(" ", parts);
    }
}
