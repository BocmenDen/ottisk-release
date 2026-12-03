using System.Text.RegularExpressions;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Photos;

public static class InteriorGallery
{
    public static string Title(string language) => language == "en" ? "Icons, frescoes and interior" : "Иконы, фрески и интерьер";

    static readonly string[] CommonWords = ["икон", "фреск", "роспис", "образ", "мозаик", "пресвят", "богородиц", "богомат", "свят", "собор", "церк", "храм", "велик", "новгород", "лик", "иконостас", "главн", "древн", "больш", "малы", "центральн", "стар", "нов"];

    static List<string> OwnWords(string title) => Regex.Matches(TextNorm.Normalize(title), @"\p{L}{4,}").Select(m => m.Value)
        .Where(w => !CommonWords.Any(c => w.StartsWith(c, StringComparison.Ordinal))).Select(w => w[..Math.Min(w.Length, Math.Max(5, w.Length - 3))]).Distinct().ToList();

    public static GalleryPhoto? PhotoOf(string cardTitle, IEnumerable<GalleryPhoto> photos)
    {
        return photos.FirstOrDefault(p => Names(cardTitle, p.Caption + " " + Uri.UnescapeDataString(p.Page)));
    }

    public static bool HasOwnWords(string title) => OwnWords(title).Count > 0;

    static readonly string[][] Things =
    [
        ["иконостас"], ["икон"], ["фреск", "роспис"], ["мозаик"], ["врат", "ворот", "двер"], ["крест"], ["купол", "глав"], ["колокол"], ["алтар", "престол"],
        ["гробниц", "саркофаг", "рака", "раки"], ["паникадил", "люстр"], ["портал"], ["апсид"], ["закомар"], ["окно", "окна", "окон"], ["колонн", "столп"], ["надпис", "граффит"], ["голуб"],
    ];

    static string[]? Thing(string word) => word.StartsWith("главн", StringComparison.Ordinal) ? null
        : Things.FirstOrDefault(kind => kind.Any(stem => word.StartsWith(stem, StringComparison.Ordinal)));

    public static bool Names(string title, string text)
    {
        var words = OwnWords(title);
        if (words.Count == 0) return false;
        var have = TextNorm.Normalize(text).Split(' ');
        if (TextNorm.Normalize(title).Split(' ').Select(Thing).FirstOrDefault(t => t is not null) is { } thing && !have.Any(w => Thing(w) == thing)) return false;
        return words.All(w => have.Any(t => t.StartsWith(w, StringComparison.Ordinal)));
    }

    static PhotoV1 Photo(GalleryPhoto p) => new()
    {
        Url = p.Url, Thumb = p.Thumb, Width = p.Width, Height = p.Height, Page = p.Page, Caption = p.Caption, Author = p.Author, License = p.License, Verified = true,
    };

    public static void Attach(List<BlockV1> blocks, IReadOnlyList<GalleryPhoto> photos, string language, IReadOnlySet<string>? cards = null)
    {
        if (photos.Count == 0) return;
        var label = Profile.InterestLabel(Interest.Art, language);
        var about = blocks.FirstOrDefault(b => b.Id is "inside" or "icons" or "frescoes") ?? blocks.FirstOrDefault(b => b.Id != "gallery" && b.ForYou == label);
        var free = photos.ToList();
        if (about is { Items.Count: > 0 })
        {
            foreach (var item in about.Items)
                if (PhotoOf(item.Title, free) is { } own) { item.Photo = Photo(own); free.Remove(own); }
            var plain = cards?.Contains(about.Id) == true ? [] : about.Items.Where(i => i.Photo is null).ToList();
            if (plain.Count > 0)
            {

                var lines = plain.Select(i => $"• {i.Title}{(i.Title.Length > 0 && i.Text.Length > 0 ? " — " : "")}{i.Text}");
                about.Text = string.Join("\n", new[] { about.Text }.Concat(lines).Where(t => t.Length > 0));
                about.Items = about.Items.Except(plain).ToList();
                if (about.Items.Count == 0) about.Form = "text";
            }
        }
        if (free.Count < PhotoFinder.GalleryMin || blocks.Any(b => b.Id == "gallery" || b.Extras.Any(e => e.Type == "gallery"))) return;
        var extra = new ExtraV1 { Type = "gallery", Title = Title(language), Items = free.Take(PhotoFinder.GalleryMax).Select(p => new GalleryItemV1 { Photo = Photo(p) }).ToList() };

        if (about is not null) { about.Extras.Add(extra); return; }
        if (cards?.Contains("inside") == true) return;
        blocks.Add(new BlockV1 { Id = "gallery", Title = Title(language), ForYou = label, Form = "text", Extras = [extra] });
    }
}
