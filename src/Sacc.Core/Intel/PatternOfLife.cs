using Sacc.Core.Model;

namespace Sacc.Core.Intel;

/// <summary>
/// One player's established pattern of life, learned from the observation log: when (hour-of-day, UTC) and where
/// (a grid of frequented cells, with the busiest as "home") they are usually seen. Built from history so a fresh
/// sighting can be judged against it. Hours are binned in UTC — consistent for anomaly detection even if that's
/// not the player's wall-clock hour.
/// </summary>
/// <param name="PlayerId">The player (SteamID64).</param>
/// <param name="Total">How many sightings the pattern was built from.</param>
/// <param name="HourCounts">Hour-of-day (0..23, UTC) → sightings in that hour.</param>
/// <param name="HomeCell">The busiest grid cell (col,row); meaningful only when <see cref="HomeCount"/> &gt; 0.</param>
/// <param name="HomeCount">Sightings in the home cell.</param>
/// <param name="CellCm">The grid cell size the home cell is indexed in.</param>
public sealed record PlayerPattern(
    string PlayerId,
    int Total,
    IReadOnlyDictionary<int, int> HourCounts,
    (long Col, long Row) HomeCell,
    int HomeCount,
    double CellCm)
{
    /// <summary>Whether there's enough history to judge against (at least <paramref name="minObservations"/> sightings).</summary>
    public bool IsEstablished(int minObservations) => Total >= minObservations;

    /// <summary>Fraction of all sightings that fell in this hour-of-day, 0..1.</summary>
    public double HourShare(int hour) =>
        Total <= 0 ? 0 : HourCounts.TryGetValue(hour, out var c) ? (double)c / Total : 0;

    /// <summary>World-cm X of the home cell's centre.</summary>
    public double HomeCenterX => (HomeCell.Col + 0.5) * CellCm;
    /// <summary>World-cm Y of the home cell's centre.</summary>
    public double HomeCenterY => (HomeCell.Row + 0.5) * CellCm;

    /// <summary>The hour-of-day they're seen in most often, or −1 if there's no history.</summary>
    public int PeakHour
    {
        get
        {
            var hour = -1;
            var best = 0;
            foreach (var kv in HourCounts)
                if (kv.Value > best || (kv.Value == best && hour >= 0 && kv.Key < hour)) { best = kv.Value; hour = kv.Key; }
            return hour;
        }
    }

    /// <summary>How many distinct hours-of-day they've ever been seen in.</summary>
    public int ActiveHourCount => HourCounts.Count(kv => kv.Value > 0);
}

/// <summary>Tunables for anomaly detection — how much history is needed, and how far off-pattern counts as a break.</summary>
/// <param name="MinObservations">History below this is "not yet established"; no breaks are flagged.</param>
/// <param name="RareHourMaxShare">An hour whose share is at or below this is "unusual". 0 = only hours never seen before.</param>
/// <param name="FarFromHomeCm">A sighting farther than this from the home cell's centre is an "unusual place".</param>
public sealed record PolThresholds(int MinObservations = 20, double RareHourMaxShare = 0.0, double FarFromHomeCm = 400000);

/// <summary>A pattern-of-life break: a sighting that deviates from the player's established pattern.</summary>
/// <param name="UnusualTime">Seen at an hour-of-day that's rare (or never) for them.</param>
/// <param name="UnusualPlace">Seen far from their usual area.</param>
/// <param name="Hour">The sighting's hour-of-day (UTC).</param>
/// <param name="DistanceFromHomeCm">How far the sighting was from the home cell's centre (0 if unknown).</param>
public readonly record struct PolBreak(bool UnusualTime, bool UnusualPlace, int Hour, double DistanceFromHomeCm)
{
    public bool IsBreak => UnusualTime || UnusualPlace;
}

/// <summary>
/// Pure pattern-of-life + anomaly detection for collection analytics (Phase E, slice E3). Over the observation
/// log it learns each player's usual hours and usual area (<see cref="BuildAll"/>), then judges a fresh sighting
/// against that pattern (<see cref="Assess"/>) so a deviation — on at an odd hour, or turning up far from home —
/// can be surfaced as an alert. Clock-free and deterministic; the caller owns the cadence and the alerting.
/// </summary>
public static class PatternOfLife
{
    /// <summary>
    /// Learn a <see cref="PlayerPattern"/> for every player in <paramref name="observations"/>, in one pass.
    /// Hours come from every player sighting; the home cell is the busiest <paramref name="cellCm"/> grid cell
    /// among sightings that carry a position. A non-positive <paramref name="cellCm"/> yields no home.
    /// </summary>
    public static IReadOnlyDictionary<string, PlayerPattern> BuildAll(IEnumerable<Observation> observations, double cellCm)
    {
        var totals = new Dictionary<string, int>(StringComparer.Ordinal);
        var hours = new Dictionary<string, Dictionary<int, int>>(StringComparer.Ordinal);
        var cells = new Dictionary<string, Dictionary<(long, long), int>>(StringComparer.Ordinal);

        if (observations is not null)
            foreach (var o in observations)
            {
                if (o.Kind != EntityKind.Player) continue;
                totals[o.Id] = totals.TryGetValue(o.Id, out var tt) ? tt + 1 : 1;

                if (!hours.TryGetValue(o.Id, out var hc)) hours[o.Id] = hc = new Dictionary<int, int>();
                var h = o.Time.Hour;
                hc[h] = hc.TryGetValue(h, out var hv) ? hv + 1 : 1;

                if (cellCm > 0 && o.Position is { } p)
                {
                    if (!cells.TryGetValue(o.Id, out var cc)) cells[o.Id] = cc = new Dictionary<(long, long), int>();
                    var key = ((long)Math.Floor(p.X / cellCm), (long)Math.Floor(p.Y / cellCm));
                    cc[key] = cc.TryGetValue(key, out var cv) ? cv + 1 : 1;
                }
            }

        var result = new Dictionary<string, PlayerPattern>(StringComparer.Ordinal);
        foreach (var id in totals.Keys)
        {
            (long Col, long Row) home = default;
            var homeCount = 0;
            if (cells.TryGetValue(id, out var cc))
                foreach (var kv in cc)
                    if (kv.Value > homeCount
                        || (kv.Value == homeCount && homeCount > 0 && Less(kv.Key, home)))
                    {
                        home = kv.Key;
                        homeCount = kv.Value;
                    }
            result[id] = new PlayerPattern(id, totals[id], hours[id], home, homeCount, cellCm);
        }
        return result;
    }

    /// <summary>Judge a fresh <paramref name="latest"/> sighting against the player's <paramref name="pattern"/>.</summary>
    public static PolBreak Assess(PlayerPattern? pattern, Observation latest, PolThresholds thresholds)
    {
        if (pattern is null || thresholds is null || !pattern.IsEstablished(thresholds.MinObservations))
            return default;

        var hour = latest.Time.Hour;
        var unusualTime = pattern.HourShare(hour) <= thresholds.RareHourMaxShare;

        var unusualPlace = false;
        double dist = 0;
        if (latest.Position is { } p && pattern.HomeCount > 0)
        {
            dist = Geo.DistanceCm(p, new Vec3(pattern.HomeCenterX, pattern.HomeCenterY, 0));
            unusualPlace = dist > thresholds.FarFromHomeCm;
        }

        return new PolBreak(unusualTime, unusualPlace, hour, dist);
    }

    private static bool Less((long Col, long Row) a, (long Col, long Row) b) =>
        a.Col != b.Col ? a.Col < b.Col : a.Row < b.Row;
}
