using System.Collections.Concurrent;
using System.Text.Json;

namespace NovguGuide.Guide.Places;

public sealed class PlaceAbout(PlaceDescriber describer, GuideOptions guide, ILogger<PlaceAbout> log)
{
    public const int MaxLength = 120;

    readonly ConcurrentDictionary<string, string> known = Load(guide);
    readonly ConcurrentDictionary<string, byte> loading = new();
    static readonly SemaphoreSlim LoadGate = new(1, 1);

    static string? DiskFile(GuideOptions g) => string.IsNullOrWhiteSpace(g.Catalog.CacheDir) ? null : Path.Combine(g.Catalog.CacheDir, "place-about.json");

    static ConcurrentDictionary<string, string> Load(GuideOptions g)
    {
        try
        {
            if (DiskFile(g) is { } f && File.Exists(f))
                return new(JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f)) ?? []);
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return new();
    }

    public void Fill(IEnumerable<PlaceV1> places, IObjectCatalog catalog, string language)
    {
        var lang = language == "en" ? "en" : "ru";
        var missing = new List<string>();
        foreach (var p in places.Where(p => p.Id.Length > 0))
        {
            if (known.TryGetValue(lang + "|" + p.Id, out var text)) p.About = text.Length > 0 ? text : null;
            else if (guide.Mode != GuideMode.Mock && loading.TryAdd(lang + "|" + p.Id, 0)) missing.Add(p.Id);
        }
        if (missing.Count > 0) _ = Task.Run(() => LoadAsync(missing, catalog, lang));
    }

    async Task LoadAsync(List<string> ids, IObjectCatalog catalog, string lang)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await LoadGate.WaitAsync();
        try
        {
            foreach (var batch in ids.Chunk(20))
            {
                var places = new List<ObjectRef>();
                foreach (var id in batch)
                    if (await catalog.FindAsync(id, cts.Token) is { } item) places.Add(item.Object);
                if (await describer.AboutAsync(places, lang, cts.Token) is not { } found) continue;
                foreach (var p in places) known[lang + "|" + p.Id] = found.TryGetValue(p.Id, out var text) ? OneLine(text) : "";
            }
            Save();
        }
        catch (Exception ex) when (ex is ProviderException or HttpRequestException or OperationCanceledException or IOException)
        {
            log.LogInformation("Описания мест не загружены: {Error}", ex.GetType().Name);
        }
        finally
        {
            LoadGate.Release();
            foreach (var id in ids) loading.TryRemove(lang + "|" + id, out _);
        }
    }

    public static string OneLine(string text)
    {
        var t = text.Trim().TrimEnd('.');
        if (t.Length <= MaxLength) return t;
        var cut = t.LastIndexOf(' ', MaxLength - 1);
        return t[..(cut > 40 ? cut : MaxLength - 1)].TrimEnd(',', ';', ':', ' ', '—') + "…";
    }

    void Save()
    {
        if (DiskFile(guide) is not { } f) return;
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f + ".tmp", JsonSerializer.Serialize(known.ToDictionary()));
        File.Move(f + ".tmp", f, overwrite: true);
    }
}
