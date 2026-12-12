namespace Sacc.Core;

/// <summary>What a command-palette row does, so the UI can dispatch it.</summary>
/// <remarks><see cref="Panel"/> deep-links into a sub-panel of a view (e.g. the Map's Fishing tab); its
/// Id is "panel:&lt;view&gt;/&lt;panel&gt;", which the window splits to navigate and select the inner tab.</remarks>
public enum PaletteKind { Nav, Command, Location, Macro, Panel }

/// <summary>
/// One searchable command-palette row. <see cref="Id"/> is a stable, kind-prefixed identity (e.g. "nav:Map",
/// "cmd:spawn-item", "loc:3") used for recents and activation; <see cref="Title"/> and <see cref="Keywords"/>
/// are what the search matches against. <see cref="Subtitle"/> is display-only.
/// </summary>
public sealed record PaletteEntry(PaletteKind Kind, string Id, string Title, string Subtitle, string Keywords);

/// <summary>
/// Pure ranking for the Ctrl+K command palette. Every query word must appear in the title or keywords; results
/// are ordered exact-title, then title-prefix, then most-recent, then alphabetical. An empty query lists recents
/// first, then everything else in its given order. Mirrors <see cref="ItemCatalog.Filter"/>'s word-contains style.
/// </summary>
public static class PaletteIndex
{
    public static List<PaletteEntry> Search(
        IReadOnlyList<PaletteEntry> entries, string? query,
        IReadOnlyList<string>? recentIds = null, int max = 50)
    {
        var recents = recentIds ?? Array.Empty<string>();
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < recents.Count; i++) rank.TryAdd(recents[i], i);
        int Recency(string id) => rank.TryGetValue(id, out var i) ? i : int.MaxValue;

        var words = (query ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return entries.OrderBy(e => Recency(e.Id)).Take(max).ToList();   // stable: non-recents keep input order

        var q = query!.Trim();
        return entries
            .Where(e => words.All(w => Haystack(e).Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(e => e.Title.Equals(q, StringComparison.OrdinalIgnoreCase) ? 0
                        : e.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 1 : 2)
            .ThenBy(e => Recency(e.Id))
            .ThenBy(e => e.Title, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
    }

    private static string Haystack(PaletteEntry e) => e.Keywords.Length == 0 ? e.Title : e.Title + " " + e.Keywords;
}
