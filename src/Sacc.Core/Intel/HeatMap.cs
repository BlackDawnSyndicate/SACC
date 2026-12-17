using Sacc.Core.Model;

namespace Sacc.Core.Intel;

/// <summary>One populated square cell of a <see cref="HeatMapResult"/>: a grid index and how many observations fell in it.</summary>
/// <param name="Col">Cell column = floor(worldX / cell size). May be negative.</param>
/// <param name="Row">Cell row = floor(worldY / cell size). May be negative.</param>
/// <param name="Count">Observations binned into this cell.</param>
public readonly record struct HeatCell(long Col, long Row, int Count)
{
    /// <summary>World-cm X of the cell's centre, given the grid's cell size.</summary>
    public double CenterX(double cellCm) => (Col + 0.5) * cellCm;
    /// <summary>World-cm Y of the cell's centre, given the grid's cell size.</summary>
    public double CenterY(double cellCm) => (Row + 0.5) * cellCm;
    /// <summary>World-cm X of the cell's lower corner (minimum X).</summary>
    public double MinX(double cellCm) => Col * cellCm;
    /// <summary>World-cm Y of the cell's lower corner (minimum Y).</summary>
    public double MinY(double cellCm) => Row * cellCm;
}

/// <summary>
/// A spatial-density grid: for each occupied cell, how many observations landed there, plus the busiest cell's
/// count for normalisation. Only non-empty cells are kept, so a sparse map stays small.
/// </summary>
public sealed record HeatMapResult(double CellCm, IReadOnlyList<HeatCell> Cells, int Max)
{
    public static readonly HeatMapResult Empty = new(0, Array.Empty<HeatCell>(), 0);

    public bool IsEmpty => Cells.Count == 0;

    /// <summary>This cell's share of the busiest cell, 0..1 — the value to map to colour/opacity.</summary>
    public double Intensity(HeatCell c) => Max <= 0 ? 0 : (double)c.Count / Max;
}

/// <summary>
/// Pure spatial binning for collection analytics — the "where has this player been" heat map. Floors each
/// observation's world-cm position into a square grid of <paramref name="cellCm"/> cells and counts hits,
/// optionally within a time window. Clock-free and allocation-light; the busiest cell sets the scale so the
/// renderer can colour by relative density. Feed it one entity's observations for a per-player map, or a whole
/// kind for an everyone map.
/// </summary>
public static class HeatMap
{
    /// <summary>
    /// Bin <paramref name="observations"/> (those with a position) into a density grid of <paramref name="cellCm"/>
    /// cells. <paramref name="from"/>/<paramref name="to"/> are inclusive UTC bounds; null means unbounded.
    /// </summary>
    public static HeatMapResult Build(IEnumerable<Observation> observations, double cellCm, DateTime? from = null, DateTime? to = null)
    {
        if (cellCm <= 0 || observations is null) return HeatMapResult.Empty;

        var counts = new Dictionary<(long Col, long Row), int>();
        var max = 0;
        foreach (var o in observations)
        {
            if (o.Position is not { } p) continue;
            if (from is { } f && o.Time < f) continue;
            if (to is { } t && o.Time > t) continue;

            var key = ((long)Math.Floor(p.X / cellCm), (long)Math.Floor(p.Y / cellCm));
            var n = counts.TryGetValue(key, out var e) ? e + 1 : 1;
            counts[key] = n;
            if (n > max) max = n;
        }

        if (counts.Count == 0) return HeatMapResult.Empty;

        var cells = new List<HeatCell>(counts.Count);
        foreach (var kv in counts) cells.Add(new HeatCell(kv.Key.Col, kv.Key.Row, kv.Value));
        return new HeatMapResult(cellCm, cells, max);
    }
}
