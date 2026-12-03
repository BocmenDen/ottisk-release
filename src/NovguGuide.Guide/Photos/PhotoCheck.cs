using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Photos;

public sealed record PhotoSubject(IReadOnlyList<string> Names, GeoPoint? Location, IReadOnlyList<string>? Others = null)
{

    public IReadOnlyList<KnowledgeSubject> Told { get; set; } = [];
}

public sealed class PhotoCheck(HttpClient http, ILogger<PhotoCheck> log)
{
    const double NearMeters = 600, ComplexMeters = 1500;

    static readonly ConcurrentDictionary<string, GeoPoint?> Places = new();

    static readonly string[] Kinds = ["собор", "церк", "часовн", "звон", "колокольн", "башн", "мост", "монаст", "музе", "ворот", "кремл", "палат", "памятник", "дворищ", "дворец", "дворц", "усадьб", "вал"];

    static HashSet<string> KindsIn(string text) => TextNorm.Normalize(text).Split(' ')
        .SelectMany(w => Kinds.Where(k => k == "вал" ? w is "вал" or "вала" : w.StartsWith(k, StringComparison.Ordinal))).Select(k => k == "дворц" ? "дворец" : k).ToHashSet();

    public static bool NamesOtherBuilding(IReadOnlyList<string> names, string text)
    {
        var own = names.SelectMany(KindsIn).ToHashSet();
        var found = KindsIn(text);
        if (own.Count == 0 || found.Count == 0 || found.Overlaps(own)) return false;

        if (own.Contains("музе") && Regex.IsMatch(text, "экспозиц|выставк|коллекц|экспонат", RegexOptions.IgnoreCase)) return false;
        var words = TextNorm.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(YandexPhotoMatcher.Key).ToHashSet();

        return !names.Any(n => YandexPhotoMatcher.Distinctive(n).Count(words.Contains) >= 2);
    }

    public static bool NamesOtherObject(PhotoSubject subject, string text)
    {
        if (subject.Others is null) return false;
        var words = TextNorm.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(YandexPhotoMatcher.Key).ToHashSet();
        if (subject.Names.Select(YandexPhotoMatcher.Distinctive).Any(own => own.Count > 0 && own.Count(words.Contains) >= Math.Min(2, own.Count))) return false;
        var kinds = KindsIn(text);
        return subject.Others.Any(other =>
        {
            var distinct = YandexPhotoMatcher.Distinctive(other);

            return distinct.Count > 0 && distinct.All(words.Contains) && (distinct.Count > 1 || KindsIn(other).Overlaps(kinds));
        });
    }

    public static string FileName(string url)
    {
        var path = url.Split('?')[0];
        var name = Uri.UnescapeDataString(path[(path.LastIndexOf('/') + 1)..]);
        return Regex.Replace(name, @"^(lossy-page\d+-)?\d+px-", "").Replace('_', ' ');
    }

    public static bool Fits(PhotoSubject subject, PhotoV1 photo, GeoPoint? shotAt)
    {
        if (shotAt is not null && subject.Location is not null)
        {
            var big = subject.Names.SelectMany(KindsIn).Any(k => k is "монаст" or "кремл" or "дворищ");
            if (Geo.DistanceMeters(shotAt, subject.Location) > (big ? ComplexMeters : NearMeters)) return false;
        }

        if (BlockPhotoRules.NamesToldSubject(photo.Caption ?? "", subject.Names[0], subject.Told)) return true;
        return !NamesOtherBuilding(subject.Names, Path.GetFileNameWithoutExtension(FileName(photo.Url))) && !NamesOtherBuilding(subject.Names, photo.Caption ?? "")
               && !NamesOtherObject(subject, photo.Caption ?? "");
    }

    public async Task<PhotoV1?> RemoveForeignAsync(PhotoSubject subject, PhotoV1? cover, List<BlockV1> blocks, CancellationToken ct, Func<string, PhotoV1, bool>? shown = null)
    {
        var all = blocks.SelectMany(ShownBlocks.Photos).Concat(cover is null ? [] : [cover]).ToList();
        await LoadPlacesAsync(all.Select(p => p.Url), ct);
        int removed = 0;
        bool Good(string block, PhotoV1 p)
        {
            if (shown?.Invoke(block, p) == true || Fits(subject, p, Places.GetValueOrDefault(FileName(p.Url)))) return true;
            removed++;
            return false;
        }
        foreach (var block in blocks)
        {
            foreach (var item in block.Items) if (item.Photo is not null && !Good(block.Id, item.Photo)) item.Photo = null;
            block.Photos = block.Photos.Where(p => Good(block.Id, p)).ToList();
            foreach (var extra in block.Extras.ToList())
            {
                if (extra.Then is not null && !Good(block.Id, extra.Then) || extra.Now is not null && !Good(block.Id, extra.Now)) block.Extras.Remove(extra);
                else if (extra.Items is not null)
                {
                    extra.Items = extra.Items.Where(i => Good(block.Id, i.Photo)).ToList();
                    if (extra.Items.Count == 0) block.Extras.Remove(extra);
                }
            }
        }
        blocks.RemoveAll(b => b.Id is "gallery" or "photo_timeline" && b.Extras.Count == 0);
        if (cover is not null && !Good("", cover)) cover = null;
        if (removed > 0) log.LogInformation("Story photos: {Removed} of other places removed", removed);
        return cover;
    }

    async Task LoadPlacesAsync(IEnumerable<string> urls, CancellationToken ct)
    {
        var names = urls.Where(u => u.Contains("wikimedia.org", StringComparison.Ordinal)).Select(FileName).Distinct().Where(n => !Places.ContainsKey(n)).ToList();
        foreach (var batch in names.Chunk(40))
        {
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(5));
                var titles = Uri.EscapeDataString(string.Join('|', batch.Select(n => "File:" + n)));
                var root = JsonNode.Parse(await http.GetStringAsync($"https://commons.wikimedia.org/w/api.php?action=query&format=json&formatversion=2&prop=coordinates&colimit=max&titles={titles}", limit.Token));
                foreach (var name in batch) Places[name] = null;
                foreach (var page in root?["query"]?["pages"]?.AsArray() ?? [])
                    if (page?["coordinates"]?[0] is { } at && page["title"]?.GetValue<string>() is { } title)
                        Places[title["File:".Length..]] = new GeoPoint(at["lat"]!.GetValue<double>(), at["lon"]!.GetValue<double>());
            }
            catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException || ex is OperationCanceledException && !ct.IsCancellationRequested)
            {
                log.LogInformation("Photo places not loaded: {Error}", ex.GetType().Name);
            }
        }
    }
}
