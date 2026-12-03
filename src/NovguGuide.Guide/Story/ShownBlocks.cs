using System.Text.Json;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide.Story;

public sealed class ShownBlocks
{
    readonly Dictionary<string, BlockV1> sent = [];
    readonly Dictionary<string, int> places = [];

    static BlockV1 Copy(BlockV1 block) => JsonSerializer.Deserialize<BlockV1>(JsonSerializer.Serialize(block, GuideJson.Options), GuideJson.Options)!;

    public BlockV1 Next(BlockV1 fresh, int place = int.MaxValue)
    {
        if (sent.TryGetValue(fresh.Id, out var shown)) Add(shown, Copy(fresh));
        else
        {
            sent[fresh.Id] = shown = Copy(fresh);
            places[fresh.Id] = place;
        }
        return Copy(shown);
    }

    static void Add(BlockV1 shown, BlockV1 fresh)
    {
        foreach (var extra in fresh.Extras)
            if (shown.Extras.All(e => Key(e) != Key(extra))) shown.Extras.Add(extra);
        foreach (var photo in fresh.Photos)
            if (shown.Photos.All(p => p.Url != photo.Url)) shown.Photos.Add(photo);
        foreach (var item in shown.Items.Where(i => i.Photo is null))
            item.Photo = fresh.Items.FirstOrDefault(i => i.Title == item.Title && i.Date == item.Date)?.Photo;
    }

    static string Key(ExtraV1 e) => e.Type is "then_now" or "gallery" or "photo_timeline" ? e.Type : $"{e.Type}|{e.Text}|{e.Value}|{e.Left}";

    public bool Contains(string blockId, PhotoV1 photo) => sent.TryGetValue(blockId, out var shown) && Photos(shown).Any(p => p.Url == photo.Url);

    public static IEnumerable<PhotoV1> Photos(BlockV1 b) => b.Items.Select(i => i.Photo).OfType<PhotoV1>().Concat(b.Photos)
        .Concat(b.Extras.SelectMany(e => new[] { e.Then, e.Now }.OfType<PhotoV1>().Concat((e.Items ?? []).Select(i => i.Photo))));

    public void Apply(StoryV1 story)
    {
        for (int i = 0; i < story.Blocks.Count; i++)
            if (sent.ContainsKey(story.Blocks[i].Id)) story.Blocks[i] = Next(story.Blocks[i]);
        foreach (var (id, block) in sent.OrderBy(s => places[s.Key]))
            if (story.Blocks.All(b => b.Id != id)) story.Blocks.Insert(Math.Min(places[id], story.Blocks.Count), Copy(block));
    }
}
