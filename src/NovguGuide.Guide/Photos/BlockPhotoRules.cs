using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Photos;

public static partial class BlockPhotoRules
{
    [GeneratedRegex(@"\bмарк[аи]\b|почтов\w+ марк|монет[аы]|банкнот|логотип|\bstamps?\b|\bcoins?\b|banknote|\blogo", RegexOptions.IgnoreCase)]
    private static partial Regex Token();

    public static bool IsStampOrLogo(PhotoV1 p) => Token().IsMatch((p.Caption ?? "") + " " + Uri.UnescapeDataString(p.Page ?? "").Replace('_', ' '));

    public static List<PhotoV1> Clean(List<BlockV1> blocks)
    {
        var removed = new List<PhotoV1>();
        foreach (var block in blocks.Where(b => b.Id is not ("gallery" or "photo_timeline")))
        {
            bool Unfit(PhotoV1 p) => block.Form == "quote" || IsStampOrLogo(p);
            removed.AddRange(block.Photos.Where(Unfit));
            block.Photos.RemoveAll(Unfit);
            foreach (var item in block.Items)
                if (item.Photo is { } photo && Unfit(photo)) { removed.Add(photo); item.Photo = null; }
        }
        return removed;
    }

    public static List<PhotoV1> DropGeneral(List<BlockV1> blocks, string objectName, Func<string, PhotoV1, bool>? shown = null)
    {
        var name = TextNorm.Normalize(objectName);
        bool General(PhotoV1 p) => TextNorm.Normalize(p.Caption ?? "") == name;
        var removed = new List<PhotoV1>();
        foreach (var block in blocks.Where(b => b.Id is not ("gallery" or "photo_timeline")))
        {
            var keep = block.Id == "architecture" && block.Items.All(i => i.Photo is null) && block.Photos.All(General) ? 1 : 0;
            foreach (var photo in block.Photos.Where(General).Skip(keep).Where(p => shown?.Invoke(block.Id, p) != true).ToList())
            {
                block.Photos.Remove(photo);
                removed.Add(photo);
            }
        }
        return removed;
    }

    public static bool IsDetail(string title, string objectName) => InteriorGallery.HasOwnWords(title) && !InteriorGallery.Names(title, objectName);

    static readonly string[] General = ["собор", "церк", "храм", "монаст", "велик", "новго", "кремл", "музей", "фотог", "общий", "истор", "город", "здани", "россии", "святы"];

    static IEnumerable<string> Stems(string text) => Regex.Matches(text.ToLowerInvariant().Replace('ё', 'е'), @"\p{L}{5,}").Select(m => m.Value[..5]);

    public static bool NamesToldSubject(string caption, string objectName, IReadOnlyList<KnowledgeSubject> subjects) =>
        subjects.Any(s => s.Type is not ("person" or "event" or "building") && IsDetail(s.Name, objectName) && InteriorGallery.Names(s.Name, caption));

    public static T? ForText<T>(IReadOnlyList<T> photos, Func<T, string> caption, string title, string text, string objectName, IReadOnlyList<KnowledgeSubject> subjects) where T : class
    {
        var skip = Stems(objectName).ToHashSet();
        var topic = Stems(title).Where(s => !skip.Contains(s) && !General.Any(g => s.StartsWith(g[..Math.Min(5, g.Length)]))).ToHashSet();
        var told = subjects.Where(s => IsDetail(s.Name, objectName) && StoryChecks.Mentions(text, s)).ToList();
        return photos.FirstOrDefault(p => told.Any(s => InteriorGallery.Names(s.Name, caption(p))))
               ?? photos.FirstOrDefault(p => Stems(caption(p)).Any(topic.Contains));
    }

    public static void FillText(List<BlockV1> blocks, IReadOnlyList<PhotoV1> found, string objectName, IReadOnlyList<KnowledgeSubject> subjects)
    {
        var used = blocks.SelectMany(ShownBlocks.Photos).Select(p => p.Url).ToHashSet();
        foreach (var block in blocks.Where(b => b.Form is "text" or "" && b.Photos.Count == 0 && b.Id is not ("history" or "gallery" or "photo_timeline")))
        {
            var free = found.Where(p => !used.Contains(p.Url) && !IsStampOrLogo(p)).ToList();
            if (ForText(free, p => p.Caption ?? "", block.Title, block.Text, objectName, subjects) is not { } photo) continue;
            block.Photos.Add(photo);
            used.Add(photo.Url);
        }
    }

    public static void FillCards(List<BlockV1> blocks, IReadOnlyList<PhotoV1> found, string objectName)
    {
        var used = blocks.SelectMany(b => b.Items).Select(i => i.Photo?.Url).ToHashSet();
        foreach (var block in blocks.Where(b => b.Form is "cards" or "glossary"))
            foreach (var item in block.Items.Where(i => i.Photo is null && IsDetail(i.Title, objectName)))
            {
                item.Photo = found.FirstOrDefault(p => !used.Contains(p.Url) && !IsStampOrLogo(p) && InteriorGallery.Names(item.Title, p.Caption ?? ""));
                if (item.Photo is not null) used.Add(item.Photo.Url);
            }
    }
}
