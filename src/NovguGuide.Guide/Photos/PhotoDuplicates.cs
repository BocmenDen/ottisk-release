using System.Collections.Concurrent;
using System.Numerics;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace NovguGuide.Guide.Photos;

public sealed class PhotoDuplicates(HttpClient http, ILogger<PhotoDuplicates> log)
{
    const int SameBits = 6;
    const int GalleryMin = 4;
    static readonly ConcurrentDictionary<string, ulong?> Hashes = new();

    public static string FileKey(string url)
    {
        var path = url.Split('?')[0];
        var name = Uri.UnescapeDataString(path[(path.LastIndexOf('/') + 1)..]);
        if (path.Contains("Special:FilePath")) return name.Replace('_', ' ').ToLowerInvariant();
        return Regex.Replace(name, @"^(lossy-page\d+-)?\d+px-", "").Replace('_', ' ').ToLowerInvariant();
    }

    public static ulong? DHash(byte[] image)
    {
        using var source = SKBitmap.Decode(image);
        if (source is null) return null;
        using var small = source.Resize(new SKImageInfo(9, 8), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        if (small is null) return null;
        static int Gray(SKColor c) => (c.Red * 299 + c.Green * 587 + c.Blue * 114) / 1000;
        ulong hash = 0;
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                hash = (hash << 1) | (Gray(small.GetPixel(x, y)) > Gray(small.GetPixel(x + 1, y)) ? 1UL : 0);
        return hash;
    }

    public static bool Similar(ulong a, ulong b) => BitOperations.PopCount(a ^ b) <= SameBits;

    public async Task RemoveAsync(StoryV1 story, double seconds, CancellationToken ct, Func<string, PhotoV1, bool>? shown = null)
    {
        var photos = All(story).ToList();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(seconds));
        using var gate = new SemaphoreSlim(4);
        await Task.WhenAll(photos.Select(async p =>
        {
            var url = p.Thumb ?? p.Url;
            if (Hashes.ContainsKey(url)) return;
            try
            {
                await gate.WaitAsync(limit.Token);
                try { Hashes[url] = DHash(await http.GetByteArrayAsync(Smaller(url), limit.Token)); }
                finally { gate.Release(); }
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { }
        }));
        int removed = Remove(story, p => Hashes.GetValueOrDefault(p.Thumb ?? p.Url), shown);
        if (removed > 0) log.LogInformation("Story photos: {Removed} duplicates removed of {Total}", removed, photos.Count);
    }

    public static void FillGallery(StoryV1 story)
    {
        var names = new HashSet<string>();
        var seen = new List<ulong>();
        story.Gallery = All(story).ToList().Where(p =>
        {
            if (!names.Add(FileKey(p.Url))) return false;
            if (Hashes.GetValueOrDefault(p.Thumb ?? p.Url) is not { } h) return true;
            if (seen.Any(x => Similar(x, h))) return false;
            seen.Add(h);
            return true;
        }).ToList();
    }

    static string Smaller(string url) => url.Contains("/thumb/") ? Regex.Replace(url, @"/\d{3,4}px-", "/330px-") : url;

    static IEnumerable<PhotoV1> All(StoryV1 s)
    {
        if (s.Cover is not null) yield return s.Cover;
        foreach (var b in s.Blocks)
        {
            foreach (var i in b.Items) if (i.Photo is not null) yield return i.Photo;
            foreach (var p in b.Photos) yield return p;
            foreach (var e in b.Extras)
            {
                if (e.Then is not null) yield return e.Then;
                if (e.Now is not null) yield return e.Now;
                foreach (var g in e.Items ?? []) if (!ReferenceEquals(g.Photo, s.Cover)) yield return g.Photo;
            }
        }
        foreach (var p in s.Gallery) yield return p;
    }

    public static int Remove(StoryV1 story, Func<PhotoV1, ulong?> hash, Func<string, PhotoV1, bool>? shown = null)
    {
        var names = new HashSet<string>();
        var seen = new List<ulong>();
        int removed = 0;
        var current = "";
        void Remember(PhotoV1 p)
        {
            names.Add(FileKey(p.Url));
            if (hash(p) is { } h) seen.Add(h);
        }

        if (shown is not null)
            foreach (var block in story.Blocks)
                foreach (var p in ShownBlocks.Photos(block).Where(p => shown(block.Id, p))) Remember(p);

        bool New(PhotoV1 p)
        {
            if (shown?.Invoke(current, p) == true) return true;
            var name = FileKey(p.Url);
            var h = hash(p);
            if (names.Contains(name) || h is { } x && seen.Any(y => Similar(x, y))) { removed++; return false; }
            names.Add(name);
            if (h is { } own) seen.Add(own);
            return true;
        }

        if (story.Cover is not null) New(story.Cover);
        foreach (var block in story.Blocks)
        {
            current = block.Id;
            foreach (var item in block.Items) if (item.Photo is not null && !New(item.Photo)) item.Photo = null;
            block.Photos = block.Photos.Where(New).ToList();
            foreach (var extra in block.Extras.ToList())
            {

                if (extra.Type == "then_now" && extra.Then is not null)
                {
                    bool then = New(extra.Then), now = extra.Now is null || New(extra.Now);
                    if (!then || !now) block.Extras.Remove(extra);
                }
                if (extra.Type == "photo_timeline" && extra.Items is not null)
                {

                    extra.Items = extra.Items.Where((i, n) => ReferenceEquals(i.Photo, story.Cover) || New(i.Photo)).ToList();
                    if (extra.Items.Count(i => !ReferenceEquals(i.Photo, story.Cover)) < PhotoTimeline.MinOld) block.Extras.Remove(extra);
                }
                if (extra.Type == "gallery" && extra.Items is not null)
                {
                    extra.Items = extra.Items.Where(i => New(i.Photo)).ToList();
                    if (extra.Items.Count < GalleryMin) block.Extras.Remove(extra);
                }
            }
        }
        current = "";
        story.Gallery = story.Gallery.Where(New).ToList();
        story.Blocks.RemoveAll(b => b.Id is "gallery" or "photo_timeline" && b.Extras.Count == 0);
        return removed;
    }
}
