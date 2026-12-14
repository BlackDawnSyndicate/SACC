using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.Map;

/// <summary>
/// The Map tab's single hand-editing engine for map shapes (areas and paths), shared by the annotations overlay and the
/// dev-only water overlay — the B3c unification of what were two parallel editors. It edits whichever layer is the active
/// <see cref="EditTarget"/>: turning on <see cref="ShapeEditMode"/> gives the selected shape Google-Maps handles (drag a
/// vertex, click an edge midpoint to add one, right-click a vertex to delete it, drag the body to move it whole), and
/// <see cref="ShapeDraw"/> traces a new shape by clicking. Every change mutates the layer in place and raises
/// <see cref="ShapeEdited"/> so the owning view model can save and refresh its list. New shapes are plain annotations
/// unless <see cref="NewShapeIsWater"/> is set (the water editor), when they come out salt/fresh water.
/// </summary>
public sealed partial class MapView
{
    /// <summary>What a new shape being drawn is: nothing, a filled area (polygon) or a path (polyline).</summary>
    public enum ShapeDrawMode
    {
        None,
        Area,
        Path,
    }

    private AnnotationLayer? _editLayer;
    private bool _shapeEditMode;
    private ShapeDrawMode _shapeDrawMode;
    private Annotation? _selectedShape;
    private bool _newShapeIsWater;

    private int _dragVertex = -1;                 // index into _selectedShape.Points being dragged, or -1
    private bool _dragBody;                        // dragging the whole selected shape
    private (double X, double Y) _dragBodyLast;    // last cursor world point while body-dragging
    private bool _editPanning;                     // panning the map on an empty-space drag in edit mode
    private readonly List<(double X, double Y)> _drawPoints = new();
    private Point _cursor;                          // last cursor position, for the draw rubber-band

    private const double VertexHitPx = 9;
    private const double MidpointHitPx = 8;
    private const double PathHitPx = 7;

    /// <summary>The layer the editor acts on (the annotations layer or the water overlay). Set by whichever editor is
    /// active; only one is ever active at a time.</summary>
    public AnnotationLayer? EditTarget
    {
        get => _editLayer;
        set { _editLayer = value; InvalidateVisual(); }
    }

    /// <summary>When true, a newly drawn shape is a fresh-water body (the water editor); otherwise a plain annotation.</summary>
    public bool NewShapeIsWater
    {
        get => _newShapeIsWater;
        set => _newShapeIsWater = value;
    }

    /// <summary>Whether the selected shape shows editing handles and the left button edits rather than pans.</summary>
    public bool ShapeEditMode
    {
        get => _shapeEditMode;
        set
        {
            if (_shapeEditMode == value) return;
            _shapeEditMode = value;
            if (!value) { _dragVertex = -1; _dragBody = false; CancelShapeDraw(); }
            UpdateEditCursor();
            InvalidateVisual();
        }
    }

    /// <summary>Start (or stop) tracing a new shape by clicking the map; set back to None when finished.</summary>
    public ShapeDrawMode ShapeDraw
    {
        get => _shapeDrawMode;
        set
        {
            if (_shapeDrawMode == value) return;
            _shapeDrawMode = value;
            _drawPoints.Clear();
            UpdateEditCursor();
            InvalidateVisual();
        }
    }

    /// <summary>The selected shape (its handles are drawn in edit mode). Set by the view model's shape list; a map click
    /// raises <see cref="ShapeSelectionChanged"/> instead, so the two stay in step without a feedback loop.</summary>
    public Annotation? SelectedShape
    {
        get => _selectedShape;
        set
        {
            if (ReferenceEquals(_selectedShape, value)) return;
            _selectedShape = value;
            _dragVertex = -1;
            _dragBody = false;
            InvalidateVisual();
        }
    }

    /// <summary>A vertex, shape or whole feature was added, moved or deleted — the layer changed; save it.</summary>
    public event Action? ShapeEdited;

    /// <summary>A map interaction selected a shape (or cleared the selection); the view model mirrors its list.</summary>
    public event Action<Annotation?>? ShapeSelectionChanged;

    /// <summary>Drawing finished or was canceled; the view model resets its draw toggles.</summary>
    public event Action? ShapeDrawEnded;

    /// <summary>Ctrl+Z / Ctrl+Y (or Ctrl+Shift+Z) while editing: the view model rolls the layer back or forward a step.</summary>
    public event Action? ShapeUndoRequested;
    public event Action? ShapeRedoRequested;

    private bool ShapeActive => _shapeEditMode || _shapeDrawMode != ShapeDrawMode.None;

    private void UpdateEditCursor() =>
        Cursor = _shapeDrawMode != ShapeDrawMode.None ? Cursors.Cross
            : _shapeEditMode ? Cursors.Arrow
            : Cursors.Hand;

    private void SelectShapeFromMap(Annotation? a)
    {
        _selectedShape = a;
        _dragVertex = -1;
        _dragBody = false;
        InvalidateVisual();
        ShapeSelectionChanged?.Invoke(a);
    }

    // ---------------------------------------------------------------- coordinate helpers (shared across the map)

    private (double X, double Y) ScreenToWorldXY(Point p)
    {
        if (_projection == null) return (0, 0);
        var (mx, my) = ToMapUnits(p);
        var w = _projection.ToWorld(mx, my);
        return (w.X, w.Y);
    }

    private Point ScreenOf((double X, double Y) world) => WorldToScreen(new Vec3(world.X, world.Y, 0));

    // ---------------------------------------------------------------- input (routed from MapView's mouse/key overrides)

    private bool ShapeDown(Point pos, int clickCount)
    {
        if (_projection == null) return false;

        if (_shapeDrawMode != ShapeDrawMode.None)
        {
            if (clickCount >= 2) { FinishShapeDraw(); return true; }
            _drawPoints.Add(ScreenToWorldXY(pos));
            _cursor = pos;
            InvalidateVisual();
            return true;
        }

        // The selected shape's own handles win, so you can edit it without a neighbour stealing the grab.
        if (_selectedShape is { Locked: false } sel)
        {
            var vi = NearestVertex(sel.Points, pos, VertexHitPx);
            if (vi >= 0) { _dragVertex = vi; _dragBody = false; InvalidateVisual(); return true; }

            var edge = NearestMidpoint(sel.Points, sel.IsArea, pos, MidpointHitPx);
            if (edge >= 0)
            {
                _dragVertex = InsertVertex(sel.Points, edge);
                InvalidateVisual();
                ShapeEdited?.Invoke();
                return true;
            }

            if (BodyHit(sel, pos)) { _dragBody = true; _dragBodyLast = ScreenToWorldXY(pos); return true; }
        }

        // Otherwise pick another shape: a vertex grabs-and-drags it, its body just selects it.
        var (f, vertex) = PickShape(pos);
        if (f != null)
        {
            SelectShapeFromMap(f);
            if (vertex >= 0 && !f.Locked) _dragVertex = vertex;
            InvalidateVisual();
            return true;
        }

        // Empty space: clear the selection and pan the map (so you can still move around while editing).
        if (_selectedShape != null) SelectShapeFromMap(null);
        _dragStart = pos;
        _dragCenter = (_cx, _cy);
        _dragged = false;
        _editPanning = true;
        CaptureMouse();
        return true;
    }

    private bool ShapeMove(Point p)
    {
        if (_dragVertex >= 0 && _selectedShape is { } v && _dragVertex < v.Points.Count)
        {
            v.Points[_dragVertex] = ScreenToWorldXY(p);
            InvalidateVisual();
            return true;
        }

        if (_dragBody && _selectedShape is { } b)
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

        if (_shapeDrawMode != ShapeDrawMode.None) { _cursor = p; InvalidateVisual(); return true; }
        return false;
    }

    private bool ShapeUp(Point p)
    {
        if (_dragVertex >= 0) { _dragVertex = -1; ShapeEdited?.Invoke(); return true; }
        if (_dragBody) { _dragBody = false; ShapeEdited?.Invoke(); return true; }
        if (_editPanning) { _editPanning = false; _dragStart = null; return true; }
        return _shapeDrawMode != ShapeDrawMode.None;   // clicks are handled on the down; swallow the up too
    }

    private bool ShapeRightDown(Point pos)
    {
        if (_selectedShape is { Locked: false } sel)
        {
            var vi = NearestVertex(sel.Points, pos, VertexHitPx);
            var min = sel.IsArea ? 3 : 2;
            if (vi >= 0 && sel.Points.Count > min)
            {
                sel.Points.RemoveAt(vi);
                if (_dragVertex == vi) _dragVertex = -1;
                InvalidateVisual();
                ShapeEdited?.Invoke();
            }
        }

        return true;   // consume the right-click in edit mode (the teleport menu is suppressed)
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (ShapeActive)
        {
            // Undo/redo works whether or not a shape is selected, in edit or draw mode.
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { ShapeUndoRequested?.Invoke(); e.Handled = true; return; }
                if (e.Key == Key.Y || (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)) { ShapeRedoRequested?.Invoke(); e.Handled = true; return; }
            }

            if (_shapeDrawMode != ShapeDrawMode.None)
            {
                switch (e.Key)
                {
                    case Key.Enter: FinishShapeDraw(); e.Handled = true; return;
                    case Key.Escape: CancelShapeDraw(); e.Handled = true; return;
                    case Key.Back:
                        if (_drawPoints.Count > 0) { _drawPoints.RemoveAt(_drawPoints.Count - 1); InvalidateVisual(); }
                        e.Handled = true;
                        return;
                }
            }
            else if (_shapeEditMode && _selectedShape is { Locked: false } sel && (e.Key == Key.Delete || e.Key == Key.Back))
            {
                _editLayer?.Shapes.Remove(sel);
                SelectShapeFromMap(null);
                ShapeEdited?.Invoke();
                e.Handled = true;
                return;
            }
        }

        base.OnKeyDown(e);
    }

    protected override void OnContextMenuOpening(ContextMenuEventArgs e)
    {
        if (_shapeEditMode) { e.Handled = true; return; }   // no teleport menu while editing; right-click deletes a vertex
        base.OnContextMenuOpening(e);
    }

    private void FinishShapeDraw()
    {
        var min = _shapeDrawMode == ShapeDrawMode.Area ? 3 : 2;
        if (_editLayer != null && _drawPoints.Count >= min)
        {
            var area = _shapeDrawMode == ShapeDrawMode.Area;
            var geom = area ? AnnotationGeometry.Area : AnnotationGeometry.Path;
            var pts = new List<(double, double)>(_drawPoints);
            var shape = _newShapeIsWater
                ? new Annotation(Annotation.NewId(area ? "lake" : "river"), "", "", geom, pts,
                    kind: area ? "lake" : "river", water: "fresh", width: area ? 0 : 730)
                : new Annotation(Annotation.NewId(), "", "", geom, pts);
            _editLayer.Shapes.Add(shape);
            _drawPoints.Clear();
            _shapeDrawMode = ShapeDrawMode.None;
            UpdateEditCursor();
            ShapeEdited?.Invoke();       // save + rebuild the list first, so the new shape's row exists…
            ShapeDrawEnded?.Invoke();    // …reset the draw toggles…
            SelectShapeFromMap(shape);   // …then select the new shape (its row is now there)
        }
        else
        {
            CancelShapeDraw();
        }
    }

    private void CancelShapeDraw()
    {
        var was = _shapeDrawMode != ShapeDrawMode.None || _drawPoints.Count > 0;
        _drawPoints.Clear();
        _shapeDrawMode = ShapeDrawMode.None;
        UpdateEditCursor();
        InvalidateVisual();
        if (was) ShapeDrawEnded?.Invoke();
    }

    // ---------------------------------------------------------------- hit testing (over world-cm point lists)

    private int NearestVertex(IReadOnlyList<(double X, double Y)> pts, Point p, double hitPx)
    {
        var best = -1;
        var bestD = hitPx * hitPx;
        for (var i = 0; i < pts.Count; i++)
        {
            var s = ScreenOf(pts[i]);
            var d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
            if (d <= bestD) { bestD = d; best = i; }
        }

        return best;
    }

    private int NearestMidpoint(IReadOnlyList<(double X, double Y)> pts, bool isArea, Point p, double hitPx)
    {
        var n = pts.Count;
        if (n < 2) return -1;
        var edges = isArea ? n : n - 1;
        var best = -1;
        var bestD = hitPx * hitPx;
        for (var i = 0; i < edges; i++)
        {
            var a = ScreenOf(pts[i]);
            var b = ScreenOf(pts[(i + 1) % n]);
            var mx = (a.X + b.X) / 2;
            var my = (a.Y + b.Y) / 2;
            var d = (mx - p.X) * (mx - p.X) + (my - p.Y) * (my - p.Y);
            if (d <= bestD) { bestD = d; best = i; }
        }

        return best;
    }

    private static int InsertVertex(List<(double X, double Y)> pts, int edge)
    {
        var n = pts.Count;
        var a = pts[edge];
        var b = pts[(edge + 1) % n];
        pts.Insert(edge + 1, ((a.X + b.X) / 2, (a.Y + b.Y) / 2));
        return edge + 1;
    }

    private bool BodyHit(Annotation f, Point p)
    {
        if (f.Points.Count < 2) return false;
        if (f.IsArea) return PointInPolygon(f.Points, p);
        for (var i = 0; i + 1 < f.Points.Count; i++)
            if (DistanceToSegment(p, ScreenOf(f.Points[i]), ScreenOf(f.Points[i + 1])) <= PathHitPx)
                return true;
        return false;
    }

    /// <summary>Whether the screen point is inside the polygon given by these world-cm vertices. Also used by the fishing
    /// overlay to test a click against a fresh-water body.</summary>
    private bool PointInPolygon(IReadOnlyList<(double X, double Y)> pts, Point p)
    {
        var inside = false;
        var n = pts.Count;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var a = ScreenOf(pts[i]);
            var b = ScreenOf(pts[j]);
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

    private (Annotation? Shape, int Vertex) PickShape(Point p)
    {
        if (_editLayer == null) return (null, -1);

        Annotation? vf = null;
        var vIndex = -1;
        var bestD = VertexHitPx * VertexHitPx;
        foreach (var f in _editLayer.Shapes)
            for (var i = 0; i < f.Points.Count; i++)
            {
                var s = ScreenOf(f.Points[i]);
                var d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
                if (d <= bestD) { bestD = d; vf = f; vIndex = i; }
            }

        if (vf != null) return (vf, vIndex);

        foreach (var f in _editLayer.Shapes)
            if (BodyHit(f, p)) return (f, -1);

        return (null, -1);
    }

    // ---------------------------------------------------------------- drawing (shared handle styles)

    private static readonly Pen SelectedOutlinePen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x00)), 2) { LineJoin = PenLineJoin.Round });
    private static readonly Pen DrawPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x00)), 1.8) { LineJoin = PenLineJoin.Round });
    private static readonly Pen RubberPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xD7, 0x00)), 1.4) { DashStyle = DashStyles.Dash });
    private static readonly Brush VertexFill = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)));
    private static readonly Brush VertexActiveFill = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x00)));
    private static readonly Pen VertexPen = Frozen(new Pen(Brushes.Black, 1));
    private static readonly Brush MidpointFill = Frozen(new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF)));
    private static readonly Pen MidpointPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), 1));

    /// <summary>Editing overlay: the in-progress shape being traced, and the selected shape's vertex and midpoint handles.</summary>
    private void DrawShapeEditing(DrawingContext dc)
    {
        if (_projection == null) return;

        if (_shapeDrawMode != ShapeDrawMode.None && _drawPoints.Count > 0)
        {
            var sp = _drawPoints.Select(ScreenOf).ToList();
            if (sp.Count >= 2) dc.DrawGeometry(null, DrawPen, PolyGeometry(sp, false));
            dc.DrawLine(RubberPen, sp[^1], _cursor);
            if (_shapeDrawMode == ShapeDrawMode.Area && sp.Count >= 2) dc.DrawLine(RubberPen, _cursor, sp[0]);
            foreach (var s in sp) dc.DrawRectangle(VertexFill, VertexPen, new Rect(s.X - 3, s.Y - 3, 6, 6));
        }

        if (_shapeEditMode && _selectedShape is { } sel && sel.Points.Count >= 2)
        {
            var sp = sel.Points.Select(ScreenOf).ToList();
            dc.DrawGeometry(null, SelectedOutlinePen, PolyGeometry(sp, sel.IsArea));

            var n = sp.Count;
            var edges = sel.IsArea ? n : n - 1;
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
