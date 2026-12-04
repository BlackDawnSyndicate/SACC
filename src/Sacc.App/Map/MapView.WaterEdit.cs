using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.Map;

/// <summary>
/// The Map tab's hand-editable water layer. When a <see cref="WaterOverlay"/> is set it supersedes the mined water
/// (<see cref="MapFeatures.WaterBodies"/>); turning on <see cref="WaterEditMode"/> gives the selected shape Google-Maps
/// handles — drag a vertex, click an edge's midpoint to add one, right-click a vertex to delete it, drag the shape's
/// body to move it whole — and <see cref="DrawMode"/> lets you trace a new polygon or path by clicking. Every change
/// mutates the overlay in place and raises <see cref="WaterEdited"/> so the view model can save and refresh its list.
/// </summary>
public sealed partial class MapView
{
    /// <summary>What a new shape being drawn is: nothing, a filled area (polygon) or a path (polyline).</summary>
    public enum WaterDrawMode
    {
        None,
        Area,
        Path,
    }

    private WaterOverlay? _waterOverlay;
    private bool _waterEditMode;
    private WaterDrawMode _drawMode;
    private WaterFeature? _selectedWater;

    private int _dragVertex = -1;                 // index into _selectedWater.Points being dragged, or -1
    private bool _dragBody;                        // dragging the whole selected shape
    private (double X, double Y) _dragBodyLast;    // last cursor world point while body-dragging
    private bool _editPanning;                     // panning the map on an empty-space drag in edit mode
    private readonly List<(double X, double Y)> _drawPoints = new();
    private Point _cursor;                          // last cursor position, for the draw rubber-band

    private const double VertexHitPx = 9;
    private const double MidpointHitPx = 8;
    private const double PathHitPx = 7;

    /// <summary>The editable water, drawn instead of the mined water when set; null falls back to the mined layer.</summary>
    public WaterOverlay? WaterOverlay
    {
        get => _waterOverlay;
        set { _waterOverlay = value; InvalidateVisual(); }
    }

    /// <summary>Whether the selected shape shows editing handles and the left button edits rather than pans.</summary>
    public bool WaterEditMode
    {
        get => _waterEditMode;
        set
        {
            if (_waterEditMode == value) return;
            _waterEditMode = value;
            if (!value) { _dragVertex = -1; _dragBody = false; CancelDraw(); }
            UpdateEditCursor();
            InvalidateVisual();
        }
    }

    /// <summary>Start (or stop) tracing a new shape by clicking the map; set back to None when finished.</summary>
    public WaterDrawMode DrawMode
    {
        get => _drawMode;
        set
        {
            if (_drawMode == value) return;
            _drawMode = value;
            _drawPoints.Clear();
            UpdateEditCursor();
            InvalidateVisual();
        }
    }

    /// <summary>The selected feature (its handles are drawn in edit mode). Set by the view model's shape list; a map
    /// click raises <see cref="WaterSelectionChanged"/> instead, so the two stay in step without a feedback loop.</summary>
    public WaterFeature? SelectedWater
    {
        get => _selectedWater;
        set
        {
            if (ReferenceEquals(_selectedWater, value)) return;
            _selectedWater = value;
            _dragVertex = -1;
            _dragBody = false;
            InvalidateVisual();
        }
    }

    /// <summary>A vertex, shape or whole feature was added, moved or deleted — the overlay changed; save it.</summary>
    public event Action? WaterEdited;

    /// <summary>A map interaction selected a feature (or cleared the selection); the view model mirrors its list.</summary>
    public event Action<WaterFeature?>? WaterSelectionChanged;

    /// <summary>Drawing finished or was canceled; the view model resets its draw toggles.</summary>
    public event Action? DrawModeEnded;

    /// <summary>Ctrl+Z / Ctrl+Y (or Ctrl+Shift+Z) while editing: the view model rolls the overlay back or forward a step.</summary>
    public event Action? UndoRequested;
    public event Action? RedoRequested;

    private void UpdateEditCursor() =>
        Cursor = _drawMode != WaterDrawMode.None ? Cursors.Cross
            : _waterEditMode ? Cursors.Arrow
            : Cursors.Hand;

    private void SelectFromMap(WaterFeature? f)
    {
        _selectedWater = f;
        _dragVertex = -1;
        _dragBody = false;
        InvalidateVisual();
        WaterSelectionChanged?.Invoke(f);
    }

    // ---------------------------------------------------------------- coordinate helpers

    private (double X, double Y) ScreenToWorldXY(Point p)
    {
        if (_projection == null) return (0, 0);
        var (mx, my) = ToMapUnits(p);
        var w = _projection.ToWorld(mx, my);
        return (w.X, w.Y);
    }

    private Point ScreenOf((double X, double Y) world) => WorldToScreen(new Vec3(world.X, world.Y, 0));

    // ---------------------------------------------------------------- input

    private bool WaterEditDown(Point pos, int clickCount)
    {
        if (_projection == null) return false;

        if (_drawMode != WaterDrawMode.None)
        {
            if (clickCount >= 2) { FinishDraw(); return true; }
            _drawPoints.Add(ScreenToWorldXY(pos));
            _cursor = pos;
            InvalidateVisual();
            return true;
        }

        // The selected feature's own handles win, so you can edit it without a neighbor stealing the grab.
        if (_selectedWater is { } sel)
        {
            var vi = NearestVertex(sel, pos, VertexHitPx);
            if (vi >= 0) { _dragVertex = vi; _dragBody = false; InvalidateVisual(); return true; }

            var edge = NearestMidpoint(sel, pos, MidpointHitPx);
            if (edge >= 0)
            {
                _dragVertex = InsertVertex(sel, edge);
                InvalidateVisual();
                WaterEdited?.Invoke();
                return true;
            }

            if (BodyHit(sel, pos)) { _dragBody = true; _dragBodyLast = ScreenToWorldXY(pos); return true; }
        }

        // Otherwise pick another feature: a vertex grabs-and-drags it, its body just selects it.
        var (f, vertex) = PickFeature(pos);
        if (f != null)
        {
            SelectFromMap(f);
            if (vertex >= 0) _dragVertex = vertex;
            InvalidateVisual();
            return true;
        }

        // Empty space: clear the selection and pan the map (so you can still move around while editing).
        if (_selectedWater != null) SelectFromMap(null);
        _dragStart = pos;
        _dragCenter = (_cx, _cy);
        _dragged = false;
        _editPanning = true;
        CaptureMouse();
        return true;
    }

    private bool WaterEditMove(Point p)
    {
        if (_dragVertex >= 0 && _selectedWater is { } v && _dragVertex < v.Points.Count)
        {
            v.Points[_dragVertex] = ScreenToWorldXY(p);
            InvalidateVisual();
            return true;
        }

        if (_dragBody && _selectedWater is { } b)
        {
            var w = ScreenToWorldXY(p);
            double dx = w.X - _dragBodyLast.X, dy = w.Y - _dragBodyLast.Y;
            for (var i = 0; i < b.Points.Count; i++) b.Points[i] = (b.Points[i].X + dx, b.Points[i].Y + dy);
            _dragBodyLast = w;
            InvalidateVisual();
            return true;
        }

        if (_editPanning && _dragStart is { } start && Mouse.LeftButton == MouseButtonState.Pressed)
        {
            var d = p - start;
            if (Math.Abs(d.X) + Math.Abs(d.Y) > 3) _dragged = true;
            _cx = _dragCenter.X - d.X / Scale;
            _cy = _dragCenter.Y - d.Y / Scale;
            InvalidateVisual();
            return true;
        }

        if (_drawMode != WaterDrawMode.None) { _cursor = p; InvalidateVisual(); return true; }
        return false;
    }

    private bool WaterEditUp(Point p)
    {
        if (_dragVertex >= 0) { _dragVertex = -1; WaterEdited?.Invoke(); return true; }
        if (_dragBody) { _dragBody = false; WaterEdited?.Invoke(); return true; }
        if (_editPanning) { _editPanning = false; _dragStart = null; return true; }
        return _drawMode != WaterDrawMode.None;   // clicks are handled on the down; swallow the up too
    }

    private bool WaterEditRightDown(Point pos)
    {
        if (_selectedWater is { } sel)
        {
            var vi = NearestVertex(sel, pos, VertexHitPx);
            var min = sel.Geometry == WaterGeometry.Area ? 3 : 2;
            if (vi >= 0 && sel.Points.Count > min)
            {
                sel.Points.RemoveAt(vi);
                if (_dragVertex == vi) _dragVertex = -1;
                InvalidateVisual();
                WaterEdited?.Invoke();
            }
        }

        return true;   // consume the right-click in edit mode (the teleport menu is suppressed)
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // The annotations editor shares this single key override (WPF allows only one). It gets first refusal when it's
        // the active editor; water handling below is unchanged.
        if (AnnotationActive && AnnotationKeyDown(e)) { e.Handled = true; return; }

        // Undo/redo works whether or not a shape is selected, in edit or draw mode.
        if ((_waterEditMode || _drawMode != WaterDrawMode.None) && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { UndoRequested?.Invoke(); e.Handled = true; return; }
            if (e.Key == Key.Y || (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)) { RedoRequested?.Invoke(); e.Handled = true; return; }
        }

        if (_drawMode != WaterDrawMode.None)
        {
            switch (e.Key)
            {
                case Key.Enter: FinishDraw(); e.Handled = true; return;
                case Key.Escape: CancelDraw(); e.Handled = true; return;
                case Key.Back:
                    if (_drawPoints.Count > 0) { _drawPoints.RemoveAt(_drawPoints.Count - 1); InvalidateVisual(); }
                    e.Handled = true;
                    return;
            }
        }
        else if (_waterEditMode && _selectedWater is { } sel && (e.Key == Key.Delete || e.Key == Key.Back))
        {
            _waterOverlay?.Features.Remove(sel);
            SelectFromMap(null);
            WaterEdited?.Invoke();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnContextMenuOpening(ContextMenuEventArgs e)
    {
        if (_waterEditMode || _annEditMode) { e.Handled = true; return; }   // no teleport menu while editing; right-click deletes a vertex
        base.OnContextMenuOpening(e);
    }

    private void FinishDraw()
    {
        var min = _drawMode == WaterDrawMode.Area ? 3 : 2;
        if (_waterOverlay != null && _drawPoints.Count >= min)
        {
            var area = _drawMode == WaterDrawMode.Area;
            var kind = area ? "lake" : "river";
            var f = new WaterFeature(WaterFeature.NewId(kind), kind, "fresh", "",
                area ? WaterGeometry.Area : WaterGeometry.Path,
                new List<(double, double)>(_drawPoints), area ? 0 : 730);
            _waterOverlay.Features.Add(f);
            _drawPoints.Clear();
            _drawMode = WaterDrawMode.None;
            UpdateEditCursor();
            WaterEdited?.Invoke();      // save + rebuild the list first, so the new shape's row exists…
            DrawModeEnded?.Invoke();    // …reset the draw toggles…
            SelectFromMap(f);           // …then select the new shape (its row is now there)
        }
        else
        {
            CancelDraw();
        }
    }

    private void CancelDraw()
    {
        var was = _drawMode != WaterDrawMode.None || _drawPoints.Count > 0;
        _drawPoints.Clear();
        _drawMode = WaterDrawMode.None;
        UpdateEditCursor();
        InvalidateVisual();
        if (was) DrawModeEnded?.Invoke();
    }

    // ---------------------------------------------------------------- hit testing

    private int NearestVertex(WaterFeature f, Point p, double hitPx)
    {
        var best = -1;
        var bestD = hitPx * hitPx;
        for (var i = 0; i < f.Points.Count; i++)
        {
            var s = ScreenOf(f.Points[i]);
            var d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
            if (d <= bestD) { bestD = d; best = i; }
        }

        return best;
    }

    /// <summary>The edge whose midpoint is nearest the cursor (within <paramref name="hitPx"/>), or -1. For an area the
    /// closing edge (last → first) counts; for a path it does not.</summary>
    private int NearestMidpoint(WaterFeature f, Point p, double hitPx)
    {
        var n = f.Points.Count;
        if (n < 2) return -1;
        var edges = f.Geometry == WaterGeometry.Area ? n : n - 1;
        var best = -1;
        var bestD = hitPx * hitPx;
        for (var i = 0; i < edges; i++)
        {
            var a = ScreenOf(f.Points[i]);
            var b = ScreenOf(f.Points[(i + 1) % n]);
            var mx = (a.X + b.X) / 2;
            var my = (a.Y + b.Y) / 2;
            var d = (mx - p.X) * (mx - p.X) + (my - p.Y) * (my - p.Y);
            if (d <= bestD) { bestD = d; best = i; }
        }

        return best;
    }

    /// <summary>Inserts a vertex at the midpoint of edge <paramref name="edge"/> and returns its new index.</summary>
    private static int InsertVertex(WaterFeature f, int edge)
    {
        var n = f.Points.Count;
        var a = f.Points[edge];
        var b = f.Points[(edge + 1) % n];
        f.Points.Insert(edge + 1, ((a.X + b.X) / 2, (a.Y + b.Y) / 2));
        return edge + 1;
    }

    private bool BodyHit(WaterFeature f, Point p)
    {
        if (f.Points.Count < 2) return false;
        if (f.Geometry == WaterGeometry.Area) return PointInPolygon(f, p);
        // Path: within a few pixels of any segment.
        for (var i = 0; i + 1 < f.Points.Count; i++)
            if (DistanceToSegment(p, ScreenOf(f.Points[i]), ScreenOf(f.Points[i + 1])) <= PathHitPx)
                return true;
        return false;
    }

    private bool PointInPolygon(WaterFeature f, Point p)
    {
        var inside = false;
        var n = f.Points.Count;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var a = ScreenOf(f.Points[i]);
            var b = ScreenOf(f.Points[j]);
            if (((a.Y > p.Y) != (b.Y > p.Y)) &&
                (p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X))
                inside = !inside;
        }

        return inside;
    }

    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        var len2 = dx * dx + dy * dy;
        var t = len2 <= 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        double qx = a.X + t * dx, qy = a.Y + t * dy;
        return Math.Sqrt((p.X - qx) * (p.X - qx) + (p.Y - qy) * (p.Y - qy));
    }

    /// <summary>The feature under the cursor: a vertex within reach grabs its feature (returning that index); otherwise
    /// a feature whose body (area interior or path line) is under the cursor is selected (vertex -1). (null, -1) if none.</summary>
    private (WaterFeature? Feature, int Vertex) PickFeature(Point p)
    {
        if (_waterOverlay == null) return (null, -1);

        WaterFeature? vf = null;
        var vIndex = -1;
        var bestD = VertexHitPx * VertexHitPx;
        foreach (var f in _waterOverlay.Features)
        {
            for (var i = 0; i < f.Points.Count; i++)
            {
                var s = ScreenOf(f.Points[i]);
                var d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
                if (d <= bestD) { bestD = d; vf = f; vIndex = i; }
            }
        }

        if (vf != null) return (vf, vIndex);

        foreach (var f in _waterOverlay.Features)
            if (BodyHit(f, p)) return (f, -1);

        return (null, -1);
    }

    // ---------------------------------------------------------------- drawing

    private static readonly Brush FreshWaterFill = Frozen(new SolidColorBrush(Color.FromArgb(0x88, 0x3D, 0x9B, 0xE0)));
    private static readonly Brush SaltWaterFill = Frozen(new SolidColorBrush(Color.FromArgb(0x7A, 0x2E, 0x6C, 0xA6)));
    private static readonly Pen WaterOutlinePen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0x3D, 0x9B, 0xE0)), 1.3));
    private static readonly Pen SelectedOutlinePen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x00)), 2) { LineJoin = PenLineJoin.Round });
    private static readonly Pen DrawPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x00)), 1.8) { LineJoin = PenLineJoin.Round });
    private static readonly Pen RubberPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xD7, 0x00)), 1.4) { DashStyle = DashStyles.Dash });
    private static readonly Brush VertexFill = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)));
    private static readonly Brush VertexActiveFill = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x00)));
    private static readonly Pen VertexPen = Frozen(new Pen(Brushes.Black, 1));
    private static readonly Brush MidpointFill = Frozen(new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF)));
    private static readonly Pen MidpointPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), 1));

    private void DrawEditableWater(DrawingContext dc, WaterOverlay overlay)
    {
        if (_projection == null) return;
        foreach (var f in overlay.Features)
        {
            if (f.Points.Count < 2) continue;
            var pts = f.Points.Select(ScreenOf).ToList();
            if (f.Geometry == WaterGeometry.Area)
            {
                if (pts.Count >= 3) dc.DrawGeometry(f.IsSalt ? SaltWaterFill : FreshWaterFill, WaterOutlinePen, PolyGeometry(pts, true));
            }
            else
            {
                var widthCm = f.Width > 0 ? f.Width : 730;
                var thickness = Math.Max(2, WorldToPixels(new Vec3(f.Points[0].X, f.Points[0].Y, 0), widthCm));
                dc.DrawGeometry(null, new Pen(f.IsSalt ? SaltWaterFill : FreshWaterFill, thickness)
                {
                    LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round,
                }, PolyGeometry(pts, false));
            }
        }
    }

    /// <summary>Editing overlay: the in-progress shape being traced, and the selected feature's vertex and midpoint handles.</summary>
    private void DrawWaterEditing(DrawingContext dc)
    {
        if (_projection == null) return;

        if (_drawMode != WaterDrawMode.None && _drawPoints.Count > 0)
        {
            var sp = _drawPoints.Select(ScreenOf).ToList();
            if (sp.Count >= 2) dc.DrawGeometry(null, DrawPen, PolyGeometry(sp, false));
            dc.DrawLine(RubberPen, sp[^1], _cursor);
            if (_drawMode == WaterDrawMode.Area && sp.Count >= 2) dc.DrawLine(RubberPen, _cursor, sp[0]);
            foreach (var s in sp) dc.DrawRectangle(VertexFill, VertexPen, new Rect(s.X - 3, s.Y - 3, 6, 6));
        }

        if (_waterEditMode && _selectedWater is { } sel && sel.Points.Count >= 2)
        {
            var sp = sel.Points.Select(ScreenOf).ToList();
            dc.DrawGeometry(null, SelectedOutlinePen, PolyGeometry(sp, sel.Geometry == WaterGeometry.Area));

            var n = sp.Count;
            var edges = sel.Geometry == WaterGeometry.Area ? n : n - 1;
            for (var i = 0; i < edges; i++)
            {
                var a = sp[i];
                var b = sp[(i + 1) % n];
                dc.DrawEllipse(MidpointFill, MidpointPen, new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2), 3, 3);
            }

            for (var i = 0; i < sp.Count; i++)
            {
                var active = i == _dragVertex;
                var r = active ? 4.5 : 3.5;
                dc.DrawRectangle(active ? VertexActiveFill : VertexFill, VertexPen,
                    new Rect(sp[i].X - r, sp[i].Y - r, r * 2, r * 2));
            }
        }
    }
}
