using Sacc.Core.Model;

namespace Sacc.Core.Intel;

/// <summary>
/// One link in the association graph: two players and how often they were seen together. <see cref="CoPresent"/>
/// is the number of time-snapshots in which both were observed; <see cref="Encounters"/> is how many of those
/// snapshots had them within range of each other. The pair is canonicalised so <see cref="AId"/> sorts before
/// <see cref="BId"/> (ordinal), which makes the edge independent of observation order.
/// </summary>
public readonly record struct AssociationEdge(
    string AId, string AName, string BId, string BName, int Encounters, int CoPresent)
{
    /// <summary>Fraction of co-present snapshots in which the two were actually near each other, 0..1.</summary>
    public double Score => CoPresent <= 0 ? 0 : (double)Encounters / CoPresent;
}

/// <summary>
/// The co-location relationship graph: every pair of players ever seen near each other, with the strength of
/// the link. Edges are sorted strongest-first (by <see cref="AssociationEdge.Encounters"/>, then
/// <see cref="AssociationEdge.Score"/>). Only pairs with at least one in-range encounter are kept.
/// </summary>
public sealed record AssociationResult(double RangeCm, IReadOnlyList<AssociationEdge> Edges)
{
    public static readonly AssociationResult Empty = new(0, Array.Empty<AssociationEdge>());

    public bool IsEmpty => Edges.Count == 0;

    /// <summary>The edges touching one player (by id), strongest first — that player's associates.</summary>
    public IReadOnlyList<AssociationEdge> For(string id) =>
        Edges.Where(e => e.AId == id || e.BId == id).ToList();
}

/// <summary>
/// Pure co-location / link analysis for collection analytics — "who is Player A most often seen near?". Over the
/// observation log, players are grouped into fixed time buckets (so observations close in time count as one
/// simultaneous snapshot); within each snapshot every pair of co-present players scores a co-presence, and a
/// closer-than-<c>rangeCm</c> pair also scores an encounter. Aggregated across the window, frequent close pairs
/// surface as the strongest edges. Clock-free and deterministic; feed it the whole player kind from the log.
/// </summary>
public static class Association
{
    /// <summary>
    /// Build the association graph from <paramref name="observations"/>. <paramref name="rangeCm"/> is the
    /// co-location radius (planar X/Y); <paramref name="bucket"/> is the snapshot window that makes observations
    /// "simultaneous". <paramref name="from"/>/<paramref name="to"/> are inclusive UTC bounds; null is unbounded.
    /// </summary>
    public static AssociationResult Build(
        IEnumerable<Observation> observations, double rangeCm, TimeSpan bucket,
        DateTime? from = null, DateTime? to = null)
    {
        if (rangeCm <= 0 || bucket <= TimeSpan.Zero || observations is null) return AssociationResult.Empty;

        // Group player sightings into time buckets; within a bucket keep each player's latest position, so a
        // player appears at most once per snapshot even if a read produced several observations of them.
        var buckets = new Dictionary<long, Dictionary<string, (Vec3 Pos, DateTime Time)>>();
        var names = new Dictionary<string, (DateTime Time, string Name)>(StringComparer.Ordinal);

        foreach (var o in observations)
        {
            if (o.Kind != EntityKind.Player) continue;
            if (o.Position is not { } pos) continue;
            if (from is { } f && o.Time < f) continue;
            if (to is { } t && o.Time > t) continue;

            var b = o.Time.Ticks / bucket.Ticks;
            if (!buckets.TryGetValue(b, out var snap))
                buckets[b] = snap = new Dictionary<string, (Vec3, DateTime)>(StringComparer.Ordinal);
            if (!snap.TryGetValue(o.Id, out var cur) || o.Time >= cur.Time)
                snap[o.Id] = (pos, o.Time);

            // Remember each player's most recent non-blank display name across the window.
            var nm = o.Name ?? "";
            if (!names.TryGetValue(o.Id, out var kn) || o.Time >= kn.Time)
                names[o.Id] = (o.Time, string.IsNullOrWhiteSpace(nm) ? kn.Name ?? "" : nm);
        }

        // Score every unordered pair of co-present players, per snapshot.
        var pairs = new Dictionary<(string A, string B), (int Enc, int Co)>();
        foreach (var snap in buckets.Values)
        {
            if (snap.Count < 2) continue;
            var list = new List<KeyValuePair<string, (Vec3 Pos, DateTime Time)>>(snap);
            for (var i = 0; i < list.Count; i++)
                for (var j = i + 1; j < list.Count; j++)
                {
                    var key = Order(list[i].Key, list[j].Key);
                    var near = Geo.WithinRangeCm(list[i].Value.Pos, list[j].Value.Pos, rangeCm);
                    var cur = pairs.TryGetValue(key, out var e) ? e : (Enc: 0, Co: 0);
                    pairs[key] = (cur.Enc + (near ? 1 : 0), cur.Co + 1);
                }
        }

        // Keep only pairs that were actually near each other at least once.
        var edges = new List<AssociationEdge>();
        foreach (var kv in pairs)
        {
            if (kv.Value.Enc == 0) continue;
            edges.Add(new AssociationEdge(
                kv.Key.A, NameOf(names, kv.Key.A), kv.Key.B, NameOf(names, kv.Key.B),
                kv.Value.Enc, kv.Value.Co));
        }
        if (edges.Count == 0) return AssociationResult.Empty;

        edges.Sort((x, y) =>
        {
            var c = y.Encounters.CompareTo(x.Encounters);
            if (c != 0) return c;
            c = y.Score.CompareTo(x.Score);
            if (c != 0) return c;
            c = string.CompareOrdinal(x.AId, y.AId); // deterministic tiebreak
            return c != 0 ? c : string.CompareOrdinal(x.BId, y.BId);
        });
        return new AssociationResult(rangeCm, edges);
    }

    private static (string A, string B) Order(string a, string b) =>
        string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);

    private static string NameOf(IReadOnlyDictionary<string, (DateTime Time, string Name)> names, string id) =>
        names.TryGetValue(id, out var n) && !string.IsNullOrWhiteSpace(n.Name) ? n.Name : id;
}
