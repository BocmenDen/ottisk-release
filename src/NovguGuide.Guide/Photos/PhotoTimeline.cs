using System.Text.RegularExpressions;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Photos;

public static class PhotoTimeline
{
    public const int MinOld = 2, MaxOld = 9, PerEpoch = 2;

    public const int OldUntil = 1999;

    public static int Epoch(int year) => year <= 1917 ? 0 : year <= 1940 ? 1 : year <= 1949 ? 2 : year <= 1989 ? 3 : 4;

    public static async Task<List<ImageAsset>> FindAsync(IEnumerable<IHistoricalImageProvider> providers, ObjectRef obj, CancellationToken ct)
    {
        var found = await Task.WhenAll(providers.Select(async p =>
        {
            try { return await p.FindAsync(obj, null, OldUntil, 60, ct); }
            catch (Exception ex) when (ex is ProviderException or HttpRequestException or OperationCanceledException) { return (IReadOnlyList<ImageAsset>)[]; }
        }));
        return Pick(found.SelectMany(x => x).Where(p => Shows(obj, p)));
    }

    public static bool Shows(ObjectRef obj, ImageAsset photo) =>
        !PhotoCheck.NamesOtherBuilding([obj.Name, .. obj.Aliases], photo.Caption)
        && (photo.ShotFrom is null || obj.Location is null || LooksAt(photo.ShotFrom, photo.ShotDirection, obj.Location));

    static bool LooksAt(GeoPoint from, string? direction, GeoPoint target)
    {
        double? heading = direction switch { "n" => 0, "ne" => 45, "e" => 90, "se" => 135, "s" => 180, "sw" => 225, "w" => 270, "nw" => 315, _ => null };

        if (heading is null || Geo.DistanceMeters(from, target) < 40) return true;
        var east = (target.Longitude - from.Longitude) * Math.Cos(from.Latitude * Math.PI / 180);
        var bearing = (Math.Atan2(east, target.Latitude - from.Latitude) * 180 / Math.PI + 360) % 360;
        var turn = Math.Abs((bearing - heading.Value + 540) % 360 - 180);
        return turn <= 100;
    }

    public static List<ImageAsset> Pick(IEnumerable<ImageAsset> photos)
    {
        var dated = photos.Where(p => p.Url is not null && p.YearFrom is >= 1850 and <= OldUntil)
            .DistinctBy(p => PhotoDuplicates.FileKey(p.Url!)).DistinctBy(p => (p.YearFrom, TextNorm.Normalize(p.Caption)));
        return dated.GroupBy(p => Epoch(p.YearFrom!.Value))

            .SelectMany(g => g.DistinctBy(p => p.YearFrom).OrderBy(p => (p.YearTo ?? p.YearFrom) - p.YearFrom).ThenBy(p => p.YearFrom).Take(PerEpoch))
            .OrderBy(p => p.YearFrom).Take(MaxOld).ToList();
    }

    public static string YearLabel(ImageAsset p, string language) => p.YearTo is null || p.YearTo == p.YearFrom
        ? p.YearFrom!.Value.ToString()
        : language == "en" ? $"{p.YearFrom / 10 * 10}s" : $"{p.YearFrom / 10 * 10}-е";

    public static PhotoV1 Photo(ImageAsset a) => new()
    {
        Url = a.Url!, Page = a.PageUrl, Caption = Regex.Replace(a.Caption, @"\s*\(\d{4}(–\d{4})?\)$", ""),
        Author = a.Attribution, License = a.License, Year = a.YearFrom, Verified = false,
    };

    public static BlockV1? Attach(StoryV1 story, IReadOnlyList<ImageAsset> old, string language)
    {

        var taken = story.Blocks.SelectMany(b => b.Extras).Where(e => e.Type == "then_now").SelectMany(e => new[] { e.Then, e.Now }).OfType<PhotoV1>()
            .Select(p => PhotoDuplicates.FileKey(p.Url)).ToHashSet();
        old = old.Where(a => !taken.Contains(PhotoDuplicates.FileKey(a.Url!))).ToList();
        if (old.Count < MinOld) return null;
        var en = language == "en";
        var items = old.Select(a => new GalleryItemV1 { Year = YearLabel(a, language), Photo = Photo(a), Caption = Photo(a).Caption }).ToList();
        if (story.Cover is not null) items.Add(new GalleryItemV1 { Year = en ? "today" : "сейчас", Photo = story.Cover, Caption = story.Cover.Caption });
        var title = en ? "How it changed" : "Как менялся";
        var block = story.Blocks.FirstOrDefault(b => b.Id == "history");
        if (block is null) story.Blocks.Add(block = new BlockV1 { Id = "photo_timeline", Title = title, Form = "text" });
        block.Extras.Add(new ExtraV1 { Type = "photo_timeline", Title = title, Items = items });
        foreach (var e in story.Timeline)
            if (Regex.Match(e.Date, @"\b(1[89]\d\d)\b") is { Success: true } y)
                e.Photo = old.Where(a => a.YearFrom == int.Parse(y.Value)).Select(Photo).FirstOrDefault();
        return block;
    }
}
