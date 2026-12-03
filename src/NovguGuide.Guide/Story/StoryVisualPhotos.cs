using System.Text.RegularExpressions;

namespace NovguGuide.Guide.Story;

public static class StoryVisualPhotos
{

    public static async Task<List<BlockV1>> ApplyAsync(StoryV1 story, StoryResult r, FocusFinder focus, string objectName, IReadOnlySet<string> ownPhotos,
        TimeSpan wait, CancellationToken ct)
    {
        var chosen = new List<(BlockV1 Block, BlockItemV1 Card, string Title, PoolPhoto Photo, Task<MarkV1?> Mark)>();
        var blocks = story.Blocks.Where(b => r.VisualBlocks.Contains(b.Id)).ToList();
        foreach (var block in blocks)
        {
            var items = r.Steps.Where(s => s.Block == block.Id).SelectMany(s => s.Items ?? []).ToList();
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].PhotoN < 1 || items[i].PhotoN > r.Pool.Count) continue;

                var card = items.Count == block.Items.Count ? block.Items[i] : block.Items.FirstOrDefault(c => c.Title == items[i].Title);
                if (card is null) continue;
                var photo = r.Pool[items[i].PhotoN - 1];
                chosen.Add((block, card, items[i].Title, photo, focus.FindAsync(photo.Url, items[i].Title, objectName)));
            }
        }
        try { await Task.WhenAll(chosen.Select(c => c.Mark)).WaitAsync(wait, ct); }
        catch (TimeoutException) { }

        var removed = blocks.SelectMany(ShownBlocks.Photos).ToList();
        foreach (var block in blocks)
        {
            block.Photos = [];
            foreach (var card in block.Items.Where(c => c.Photo is { } own && !ownPhotos.Contains(own.Url))) card.Photo = null;
        }
        var framedGeneral = new HashSet<string>();
        var frameless = new HashSet<string>();
        var shown = new List<(BlockV1 Block, PoolPhoto Photo, MarkV1? Mark)>();
        foreach (var c in chosen)
        {
            var close = c.Photo.Scale == "крупно" && c.Photo.CloseUp.Length > 0;
            if (c.Mark.IsCompletedSuccessfully && c.Mark.Result is { } mark && (close || framedGeneral.Add(c.Photo.Url)))
                shown.Add((c.Block, c.Photo, new MarkV1 { X = mark.X, Y = mark.Y, W = mark.W, H = mark.H, Label = c.Card.Title }));
            else if (c.Card.Photo is null && close && IsCloseUpOf(c.Title, c.Photo.CloseUp) && frameless.Add(c.Photo.Url))
            {
                c.Card.Photo = Photo(c.Photo);
                shown.Add((c.Block, c.Photo, null));
            }
        }
        foreach (var block in blocks)
        {
            block.Photos = shown.Where(s => s.Block == block).GroupBy(s => s.Photo.Url).Select(g =>
            {
                var photo = Photo(g.First().Photo);
                var marks = FocusFinder.Distinct(g.Select(s => s.Mark).OfType<MarkV1>()).Take(4).ToList();
                if (marks.Count > 0) photo.Marks = marks;
                return photo;
            }).ToList();
            Relook(block);
        }
        var used = story.Blocks.SelectMany(ShownBlocks.Photos).Concat(story.Gallery).Select(p => p.Url).ToHashSet();
        story.Gallery.AddRange(removed.Where(p => used.Add(p.Url)));
        return blocks;
    }

    public static void Relook(BlockV1 block) => block.Look = block.Photos.SelectMany(p => p.Marks ?? []).Select(m => m.Label).Distinct().ToList();

    static bool IsCloseUpOf(string title, string closeUp) =>
        !Regex.IsMatch(title, "(?i)западн|восточн|южн|северн") && Stems(title).Overlaps(Stems(closeUp));

    static HashSet<string> Stems(string text) => Regex.Matches(text.ToLowerInvariant().Replace('ё', 'е'), "[а-я]{4,}").Select(m => m.Value)
        .Where(w => w is not ("собор" or "собора" or "церковь" or "церкви" or "храм" or "храма" or "фрагмент" or "деталь")).Select(w => w[..4]).ToHashSet();

    static PhotoV1 Photo(PoolPhoto p) => new() { Url = p.Url, Page = p.Page, Caption = p.Caption, Author = p.Author, License = p.License, Verified = true };
}
