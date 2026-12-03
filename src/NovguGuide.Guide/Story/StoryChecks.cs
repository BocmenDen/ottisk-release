using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Story;

public static partial class StoryChecks
{
    [GeneratedRegex(@"\[(\d+(?:\s*[,;–-]\s*\d+)*)\]")] private static partial Regex Cite();

    [GeneratedRegex(@"(?<=[.!?…])(?<!(?:^|[\s(«""])[А-ЯЁ]\.)(?<!(?:^|[\s(«""])(?:св|свв|свт|прп|блж|им|ст|кн|имп|арх|архиеп|еп|митр|патр|проф|акад|ген|кап|ул|пл|наб)\.)\s+(?=[А-ЯЁA-Z«""(—–-])")] private static partial Regex SentenceSplit();
    [GeneratedRegex(@"посмотрите|взгляните|обратите внимание|присмотритесь|вы увидите|можно увидеть|можно разглядеть|найдите|сохранил[аио]?с[ья]|до сих пор|находится|хранится|сегодня", RegexOptions.IgnoreCase)] private static partial Regex PresentCue();
    [GeneratedRegex(@"погиб|уничтож|утрач|сгорел|разруш|не сохранил|не уцел|был[аио]?\b|исчез|сбит|снесен|снесён|разобран", RegexOptions.IgnoreCase)] private static partial Regex PastCue();
    [GeneratedRegex(@"предани|легенд|сказани|поверь|рассказыва|повеству|говорят|верили|верят|по летопис|летопись (?:сообщает|рассказывает|сохранила)|согласно|по одной из верси", RegexOptions.IgnoreCase)] private static partial Regex Hedge();
    [GeneratedRegex(@"\bчуд[оеау]\b|\bчудес|чудесн", RegexOptions.IgnoreCase)] private static partial Regex Miracle();
    [GeneratedRegex(@"\b(рядом|возле|напротив|справа|слева|правее|левее|по соседству|по сторонам|в правом|в левом|на откосах|в простенке|над входом|под ним|под ней)\b", RegexOptions.IgnoreCase)] private static partial Regex Location();
    [GeneratedRegex(@"уникальн|величествен|поражает воображение|живой свидетель|дыхание веков|хранит (?:историю|память)|прикоснуться к истокам|продолжает жить|центр притяжения|окунуться|перейд[её]м к|продолжая наше|на этом наш|заверш[иа]м (?:наш )?осмотр|начн[её]м (?:наш )?осмотр|наше путешествие|наша экскурсия|(?<!\p{L})а теперь|(?<!\p{L})давайте|в завершение|следующ(?:ий|ая|ее) (?:блок|шаг|раздел)", RegexOptions.IgnoreCase)] private static partial Regex Cliche();
    [GeneratedRegex(@"\b(зайд[её]м|войд[её]м|подним[её]мся|спуст[ия]мся|пройд[её]м|перейд[её]м|отправимся|направимся|войдя|зайдя|поднявшись|оказавшись внутри|мы находимся внутри|перед нами (?:зал|интерьер))\b", RegexOptions.IgnoreCase)] private static partial Regex MovesVisitor();
    [GeneratedRegex(@"\b\d{3,4}\b|\b[IVXL]{1,5}\s+век|\b[А-ЯЁ][а-яё]+\s+[А-ЯЁ][а-яё]+")] private static partial Regex FactSignal();

    static Regex Rx(string p) => new(p, RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly (string Name, Regex Claim, Regex Support)[] Relations =
    [
        ("проживание", Rx(@"\b(жил[аи]?|прожил[аи]?|проживал[аи]?|поселил(?:ся|ась|ись)|обитал[аи]?)\b"), Rx(@"жил|прожив|посел|обита|жительств|квартир")),
        ("насильственная смерть", Rx(@"\b(погиб\w*|убит\w*|расстрел\w*|казн[её]н\w*|казнил\w*)\b"), Rx(@"погиб|уби[тл]|расстрел|казн|пал[аи]? |гибел")),
        ("приказ", Rx(@"по (?:его |её )?(?:приказу|указу|велению|повелению)|\b(?:повелел|велел|распорядил\w*)\b"), Rx(@"приказ|указ|велени|велел|распоряж|повел")),
        ("исключительность", Rx(@"\b(впервые|самы[йемх]|самая|самое|единственн\w*|крупнейш\w*|старейш\w*|древнейш\w*)\b"), Rx(@"впервые|самы|самая|самое|единствен|крупнейш|старейш|древнейш|перв")),
        ("основание", Rx(@"\b(основал\w*|основан[аоы]?|заложил\w*|заложен\w*)\b"), Rx(@"основ|залож|постро|возвед|учред")),
        ("строитель", Rx(@"\b(построил[аи]?|возв[её]л[аи]?|возвели|соорудил[аи]?)\b"), Rx(@"постро|возвед|возв[её]л|сооруд|строил|залож|строительств|заказ")),
        ("уничтожение", Rx(@"\b(уничтож\w*|разрушил\w*|снес(?:ли|ён|ен[аоы]?)|взорва\w*)\b"), Rx(@"уничтож|разруш|снес|взорв|сгор|пострада|поврежд")),
    ];

    public static List<string> Sentences(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries).SelectMany(p => SentenceSplit().Split(p.Trim())).Where(s => s.Trim().Length > 0).ToList();

    public static List<int> Cites(string s) => Cite().Matches(s).SelectMany(m => Regex.Matches(m.Groups[1].Value, @"\d+").Select(x => int.Parse(x.Value))).Distinct().ToList();

    public static string JoinCites(string s) => Regex.Replace(s, @"(?<=\[[\d, ]+)\]\s*[,;]?\s*\[(?=\d+[\d, ]*\])", ", ");

    public static string StripCites(string s) => Regex.Replace(Cite().Replace(s, ""), @"\s+([.,;:!?])", "$1").Trim();

    public static List<StoryIssue> Run(List<StoryStep> steps, IReadOnlyList<StoryFragment> fragments, ObjectKnowledge? knowledge, StoryObject obj, string style)
    {
        var issues = new List<StoryIssue>();
        var byN = fragments.ToDictionary(f => f.N, f => f.Text);
        var checker = new SentenceChecker(byN, obj.Name, obj.City, strictVerbatim: true, style is "kids" ? "kids" : "story");
        var lost = knowledge?.Subjects.Where(s => s.Preservation is "destroyed" or "lost").ToList() ?? [];
        var traditions = knowledge?.Traditions ?? [];
        foreach (var step in steps)
        {
            var sentences = Sentences(step.Text).ToList();
            foreach (var s in sentences)
            {
                var cites = Cites(s);
                var body = StripCites(s);
                void Add(string kind, string detail, bool critical = false) => issues.Add(new StoryIssue { StepId = step.Id, Sentence = body, Original = s, Kind = kind, Detail = detail, Critical = critical });

                if (ForeignWord().Match(body) is { Success: true } fw) Add("foreign", $"«{fw.Value}» — не русское слово: напиши по-русски");
                if (s == sentences[^1] && !Finished(body)) Add("unfinished", "предложение оборвано — закончи его или убери");

                var bad = cites.Where(n => !byN.ContainsKey(n)).ToList();
                if (bad.Count > 0) Add("bad_ref", $"нет фрагмента [{string.Join(",", bad)}]", critical: true);
                if (cites.Count == 0 && FactSignal().IsMatch(body)) Add("no_ref", "факт без ссылки [n]");
                if (Cliche().IsMatch(body)) Add("cliche", Cliche().Match(body).Value);
                if (MovesVisitor().Match(body) is { Success: true } mv)
                    Add("moves_visitor", $"«{mv.Value}»: посетитель стоит снаружи и никуда не переходит — о внутреннем рассказывай как о хранящемся там, без перемещения");

                if (cites.Count > 0 && bad.Count == 0)
                {
                    var res = checker.Check(s, legendBlock: Hedge().IsMatch(body));
                    if (!res.Ok) Add(res.Reason?.StartsWith("дословно") == true ? "verbatim" : "unsupported", res.Reason ?? "не подтверждено фрагментом");
                    else if (res.RedirectedTo is int to) Add("wrong_ref", $"подтверждается фрагментом [{to}], а не [{string.Join(",", cites)}]");
                }

                if (cites.Count > 0 && bad.Count == 0)
                {
                    var src = string.Join(" ", cites.Select(n => byN[n]));
                    foreach (var (name, claim, support) in Relations)
                        if (claim.Match(body) is { Success: true } rm && !support.IsMatch(src))
                        {
                            Add("relation", $"«{rm.Value}»: во фрагменте [{string.Join(",", cites)}] этого нет ({name}) — скажи только то, что сказано во фрагменте (например, «владел», а не «жил»; «умер», а не «погиб»; «при», а не «по приказу»), или убери");
                            break;
                        }
                }

                foreach (var sub in lost)
                {
                    if (!Mentions(body, sub)) continue;
                    if (PresentCue().IsMatch(body) && !PastCue().IsMatch(body))
                        Add("lost_as_existing", $"«{sub.Name}» по источникам {sub.Preservation}, а в предложении подано как существующее", critical: true);
                }

                if (Miracle().IsMatch(body) && !Hedge().IsMatch(body)) Add("legend_as_fact", "чудо без оговорки", critical: true);
                else if (!Hedge().IsMatch(body) && traditions.Any(t => FastText.Jaccard(t.Text, body) >= 0.3))
                    Add("legend_as_fact", "похоже на предание из источников, но без оговорки");

                if (Location().Match(body) is { Success: true } lm)
                {
                    var src = string.Join(" ", cites.Where(byN.ContainsKey).Select(n => byN[n])).ToLowerInvariant();
                    if (!src.Contains(lm.Value.ToLowerInvariant())) Add("invented_location", $"«{lm.Value}» нет в цитируемом фрагменте");
                }
            }
            step.Status = issues.Any(i => i.StepId == step.Id && i.Critical) ? "withheld" : "validated";
        }
        return issues;
    }

    static readonly System.Text.RegularExpressions.Regex foreignWord = new(@"(?<![\p{L}])[a-zà-öø-ÿ]{3,}(?![\p{L}])|[а-яё][a-zà-öø-ÿ]|[a-zà-öø-ÿ][а-яё]", System.Text.RegularExpressions.RegexOptions.Compiled);
    static System.Text.RegularExpressions.Regex ForeignWord() => foreignWord;

    static bool Finished(string sentence) => sentence.TrimEnd(' ', '»', '"', ')', '”') is { Length: > 0 } t && ".!?…:".Contains(t[^1]);

    public static bool Mentions(string text, KnowledgeSubject sub)
    {
        var have = FastText.Stems(text.ToLowerInvariant()).ToHashSet();
        foreach (var name in new[] { sub.Name }.Concat(sub.Aliases))
        {
            var stems = FastText.Stems(name.ToLowerInvariant()).Where(x => x.Length >= 4).ToList();
            if (stems.Count == 0) continue;
            if (stems.All(st => have.Any(h => h.StartsWith(st[..Math.Min(5, st.Length)])))) return true;
        }
        return false;
    }

    public static int Mentions(IEnumerable<StoryStep> steps, KnowledgeSubject sub) => steps.SelectMany(s => Sentences(s.Text)).Count(x => Mentions(x, sub));
}
