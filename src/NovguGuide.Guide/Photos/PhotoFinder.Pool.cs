using NovguGuide.Guide.Providers;

namespace NovguGuide.Guide.Photos;

public sealed record PoolPhoto(string Url, string Page, string Caption, string Author, string? License)
{
    public string Shows { get; set; } = "";
    public string Scale { get; set; } = "";
    public string Where { get; set; } = "";
    public string CloseUp { get; set; } = "";
}

public sealed partial class PhotoFinder
{

    public async Task<List<PoolPhoto>> PoolAsync(StoryObject obj, CancellationToken ct)
    {
        Limit(18);
        if (!obj.Id.StartsWith("wd:")) { try { obj = await ResolveWd(obj, ct) ?? obj; } catch (ProviderException) { } }
        var files = new List<(string File, string? Caption)>();
        try { if (obj.Id.StartsWith("wd:") && await CoverAsync(obj, ct) is { PageUrl: { } page } && page.Contains("File:")) files.Add((Uri.UnescapeDataString(page[page.IndexOf("File:")..]).Replace('_', ' '), obj.Name)); }
        catch (ProviderException) { }
        try { files.AddRange((await ArticleImages(obj, ct)).Where(a => !BlockPhotoRules.IsStampOrLogo(new PhotoV1 { Caption = a.Caption })).Take(12).Select(a => ("File:" + a.File, (string?)a.Caption))); }
        catch (ProviderException) { }
        try
        {
            var category = (await CategoryFiles(obj, ct)).Where(f => !f.File.StartsWith('#')).ToList();
            var spread = category.GroupBy(f => f.Label).SelectMany(g => g.Select((f, i) => (f, i))).OrderBy(x => x.i).Select(x => x.f)
                .Where(f => !Foreign(obj, f.File, f.Label, category)).Take(14);
            files.AddRange(spread.Select(f => (f.File, (string?)(f.Label.Length > 0 ? f.Label + " · " + FileCaption(f.File) : FileCaption(f.File)))));
        }
        catch (ProviderException) { }
        var result = new List<PoolPhoto>();
        var wanted = files.DistinctBy(f => NormFile(f.File)).Take(20).ToList();
        try
        {
            var infos = await GalleryInfo(wanted.Select(f => f.File).ToList(), "ru", ct);
            foreach (var f in wanted)
            {
                if (!infos.TryGetValue(f.File, out var info)) continue;
                var url = info["thumburl"]?.GetValue<string>() ?? info["url"]?.GetValue<string>();
                if (url is null) continue;
                var license = info["extmetadata"]?["LicenseShortName"]?["value"]?.ToString();
                result.Add(new PoolPhoto(url, info["descriptionurl"]?.GetValue<string>() ?? "", f.Caption ?? FileCaption(f.File), "Wikimedia Commons", license));
            }
        }
        catch (ProviderException) { }
        try
        {
            var old = await OldPhotosAsync(obj.ToRef(), ct);
            result.AddRange(old.Where(a => a.Url is not null && PhotoTimeline.Shows(obj.ToRef(), a)).Take(4).Select(a => new PoolPhoto(a.Url!, a.PageUrl ?? "", a.Caption, a.Attribution ?? "PastVu", a.License)));
        }
        catch (ProviderException) { }
        return result;
    }
}
