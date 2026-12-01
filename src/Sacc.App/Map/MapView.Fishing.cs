using System.Windows;
using System.Windows.Media;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.Map;

/// <summary>
/// The read-only Fishing overlay drawn over the finalized water: a fresh-water tint, and the active species' icons
/// scattered over the water they live in at the slider's time of day. Saltwater species sit over the terrain sea
/// (below sea level); freshwater species over the overlay's rivers and lakes. Selecting a species narrows the
/// scatter to it and outlines its fresh water. Everything is driven from the view model — this just paints.
/// </summary>
public sealed partial class MapView
{
    private IReadOnlyList<FishSpecies>? _fishSpecies;
    private bool _showFishing;
    private bool _fishTint = true;
    private bool _fishScatter;
    private double _fishHour = 12;
    private FishSpecies? _selectedFish;

    public IReadOnlyList<FishSpecies>? FishSet
    {
        get => _fishSpecies;
        set { _fishSpecies = value; if (_showFishing) InvalidateVisual(); }
    }

    public bool ShowFishing { get => _showFishing; set { if (_showFishing != value) { _showFishing = value; InvalidateVisual(); } } }
    public bool FishTint { get => _fishTint; set { if (_fishTint != value) { _fishTint = value; if (_showFishing) InvalidateVisual(); } } }
    public bool FishScatter { get => _fishScatter; set { if (_fishScatter != value) { _fishScatter = value; if (_showFishing) InvalidateVisual(); } } }
    public double FishHour { get => _fishHour; set { if (_fishHour != value) { _fishHour = value; if (_showFishing) InvalidateVisual(); } } }
    public FishSpecies? SelectedFish { get => _selectedFish; set { if (!ReferenceEquals(_selectedFish, value)) { _selectedFish = value; if (_showFishing) InvalidateVisual(); } } }

    /// <summary>A click picked a water body while the fishing overlay is on: false = fresh (rivers/lakes), true = the
    /// sea (salt), null = not water. The view model turns it into "what's biting here now".</summary>
    public event Action<bool?>? FishWaterClicked;

    /// <summary>The water type under a clicked point: inside a fresh overlay body → fresh; over below-sea terrain → sea.</summary>
    private bool? FishWaterAt(Point screen, Vec3 world)
    {
        if (_waterOverlay is { } ov)
            foreach (var f in ov.Features)
                if (!f.IsSalt && f.Geometry == WaterGeometry.Area && f.Points.Count >= 3 && PointInPolygon(f, screen))
                    return false;
        if (_terrain is { } grid)
        {
            var i = (int)Math.Round((world.X - grid.OriginXCm) / grid.CellSizeCm);
            var j = (int)Math.Round((world.Y - grid.OriginYCm) / grid.CellSizeCm);
            if (grid.HeightAtCell(i, j) is { } cm && cm < SeaLevelCm) return true;
        }
        return null;
    }

    private void FishingClick(Point screen)
    {
        if (_showFishing && WorldAt(screen) is { } w) FishWaterClicked?.Invoke(FishWaterAt(screen, w));
    }

    private static readonly Brush FreshFishTint = Frozen(new SolidColorBrush(Color.FromArgb(0x55, 0x3C, 0xC8, 0x7A)));
    private static readonly Pen FishSelectPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x00)), 2) { LineJoin = PenLineJoin.Round });
    private static readonly Brush FishIconBack = Frozen(new SolidColorBrush(Color.FromArgb(0xAA, 0x07, 0x14, 0x22)));
    private static readonly Brush FreshDot = Frozen(new SolidColorBrush(Color.FromRgb(0x3C, 0xC8, 0x7A)));
    private static readonly Brush SaltDot = Frozen(new SolidColorBrush(Color.FromRgb(0x4A, 0xA3, 0xFF)));
    private static readonly Pen DotPen = Frozen(new Pen(Brushes.Black, 1));

    private int FishHourInt => ((int)Math.Round(_fishHour)) % 24;

    private void DrawFishing(DrawingContext dc)
    {
        if (!_showFishing || _projection == null || _fishSpecies is not { Count: > 0 } species) return;
        var hour = FishHourInt;

        var fresh = new List<WaterFeature>();
        if (_waterOverlay is { } ov)
            foreach (var f in ov.Features)
                if (!f.IsSalt && f.Geometry == WaterGeometry.Area && f.Points.Count >= 3)
                    fresh.Add(f);

        // Fresh-water tint (the salt sea already reads blue from the terrain detection).
        if (_fishTint)
            foreach (var f in fresh)
                dc.DrawGeometry(FreshFishTint, null, PolyGeometry(f.Points.Select(ScreenOf).ToList(), true));

        // Selected species: highlight its water (answers "where"). Fresh → outline the rivers/lakes; salt → tint the sea.
        if (_selectedFish is { IsSalt: false })
            foreach (var f in fresh)
                dc.DrawGeometry(null, FishSelectPen, PolyGeometry(f.Points.Select(ScreenOf).ToList(), true));
        else if (_selectedFish is { IsSalt: true })
            DrawSeaHighlight(dc);

        if (!_fishScatter) return;

        var sel = _selectedFish;
        var freshPool = (sel == null ? species.Where(s => !s.IsSalt)
                        : sel.IsSalt ? Enumerable.Empty<FishSpecies>() : new[] { sel })
                        .Where(s => s.ActiveAt(hour)).ToList();
        var saltPool = (sel == null ? species.Where(s => s.IsSalt)
                        : sel.IsSalt ? new[] { sel } : Enumerable.Empty<FishSpecies>())
                        .Where(s => s.ActiveAt(hour)).ToList();

        ScatterFresh(dc, fresh, freshPool);
        ScatterSalt(dc, saltPool);
    }

    /// <summary>One icon per fresh body, at its centroid, cycling through the active fresh species for variety.</summary>
    private void ScatterFresh(DrawingContext dc, List<WaterFeature> bodies, List<FishSpecies> pool)
    {
        if (pool.Count == 0) return;
        var idx = 0;
        foreach (var f in bodies)
        {
            double cx = f.Points.Average(p => p.X), cy = f.Points.Average(p => p.Y);
            var sp = WorldToScreen(new Vec3(cx, cy, 0));
            var fish = pool[idx++ % pool.Count];
            if (!Offscreen(sp, 16)) DrawFishIcon(dc, fish, sp);
        }
    }

    /// <summary>A spread of salt icons over the terrain sea (cells below sea level), cycling the active salt species.</summary>
    private void ScatterSalt(DrawingContext dc, List<FishSpecies> pool)
    {
        if (pool.Count == 0 || _terrain is not { } grid) return;
        var step = Math.Max(1, grid.Width / 26);
        var sea = new List<Point>();
        for (var j = 0; j < grid.Height; j += step)
            for (var i = 0; i < grid.Width; i += step)
                if (grid.HeightAtCell(i, j) is { } cm && cm < SeaLevelCm)
                {
                    var wx = grid.OriginXCm + (double)i * grid.CellSizeCm;
                    var wy = grid.OriginYCm + (double)j * grid.CellSizeCm;
                    var sp = WorldToScreen(new Vec3(wx, wy, 0));
                    if (!Offscreen(sp, 16)) sea.Add(sp);
                }

        if (sea.Count == 0) return;
        var want = Math.Min(14, sea.Count);                 // a sparse, even spread
        var stride = Math.Max(1, sea.Count / want);
        var n = 0;
        for (var k = 0; k < sea.Count; k += stride)
            DrawFishIcon(dc, pool[n++ % pool.Count], sea[k]);
    }

    private void DrawFishIcon(DrawingContext dc, FishSpecies f, Point p)
    {
        const double s = 22;
        dc.DrawEllipse(FishIconBack, null, p, s * 0.60, s * 0.60);
        var img = IconCache.Get(f.Icon);
        if (img != null) dc.DrawImage(img, new Rect(p.X - s / 2, p.Y - s / 2, s, s));
        else dc.DrawEllipse(f.IsSalt ? SaltDot : FreshDot, DotPen, p, 5, 5);
    }
}
