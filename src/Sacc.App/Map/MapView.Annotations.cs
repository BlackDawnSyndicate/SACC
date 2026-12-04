using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Sacc.Core;

namespace Sacc.App.Map;

/// <summary>
/// The Map tab's hand-drawn annotations layer: areas and paths you trace, drag, label and colour to mark up the map.
/// The general-purpose sibling of the dev-only water editor (<see cref="MapView.WaterEdit"/>-style handles) — turning on
/// <see cref="AnnotationEditMode"/> gives the selected shape vertex handles (drag a vertex, click a midpoint to add one,
/// right-click a vertex to delete it, drag the body to move it whole), and <see cref="AnnotationDraw"/> traces a new
/// shape by clicking. Every change mutates the layer in place and raises <see cref="AnnotationEdited"/> so the view model
/// can save and refresh its list. Reuses the map's shared drawing/projection helpers; water stays untouched until the two
/// fold into one model (B3c).
/// </summary>
public sealed partial class MapView
{
    /// <summary>What a new annotation being drawn is: nothing, a filled area (polygon) or a path (polyline).</summary>
    public enum AnnotationDrawMode
    {
        None,
        Area,
        Path,
    }

    private AnnotationLayer? _annLayer;
    private bool _showAnnotations = true;
    private double _annotationsOpacity = 1.0;
    private bool _annEditMode;
    private AnnotationDrawMode _annDrawMode;
    private Annotation? _selectedAnnotation;

    private int _annDragVertex = -1;                 // index into _selectedAnnotation.Points being dragged, or -1
    private bool _annDragBody;                        // dragging the whole selected shape
    private (double X, double Y) _annDragBodyLast;    // last cursor world point while body-dragging
    private bool _annPanning;                          // panning the map on an empty-space drag in edit mode
    private readonly List<(double X, double Y)> _annDrawPoints = new();
    private Point _annCursor;                          // last cursor position, for the draw rubber-band

    /// <summary>The annotations layer to draw; null draws nothing.</summary>
    public AnnotationLayer? Annotations
    {
        get => _annLayer;
        set { _annLayer = value; InvalidateVisual(); }
    }

    /// <summary>Whether the annotations layer is drawn at all (the Overlays toggle).</summary>
    public bool ShowAnnotations
    {
        get => _showAnnotations;
        set { if (_showAnnotations == value) return; _showAnnotations = value; InvalidateVisual(); }
    }

    public double AnnotationsOpacity
    {
        get => _annotationsOpacity;
        set { if (_annotationsOpacity == value) return; _annotationsOpacity = value; InvalidateVisual(); }
    }

    /// <summary>Whether the selected shape shows editing handles and the left button edits rather than pans.</summary>
    public bool AnnotationEditMode
    {
        get => _annEditMode;
        set
        {
            if (_annEditMode == value) return;
            _annEditMode = value;
            if (!value) { _annDragVertex = -1; _annDragBody = false; CancelAnnDraw(); }
            UpdateAnnCursor();
            InvalidateVisual();
        }
    }

    /// <summary>Start (or stop) tracing a new shape by clicking the map; set back to None when finished.</summary>
    public AnnotationDrawMode AnnotationDraw
    {
        get => _annDrawMode;
        set
        {
            if (_annDrawMode == value) return;
            _annDrawMode = value;
            _annDrawPoints.Clear();
            UpdateAnnCursor();
            InvalidateVisual();
        }
    }

    /// <summary>The selected shape (its handles are drawn in edit mode). Set by the view model's shape list; a map click
    /// raises <see cref="AnnotationSelectionChanged"/> instead, so the two stay in step without a feedback loop.</summary>
    public Annotation? SelectedAnnotation
    {
        get => _selectedAnnotation;
        set
        {
            if (ReferenceEquals(_selectedAnnotation, value)) return;
            _selectedAnnotation = value;
            _annDragVertex = -1;
            _annDragBody = false;
            InvalidateVisual();
        }
    }

    /// <summary>A vertex, shape or whole annotation was added, moved or deleted — the layer changed; save it.</summary>
    public event Action? AnnotationEdited;

    /// <summary>A map interaction selected a shape (or cleared the selection); the view model mirrors its list.</summary>
    public event Action<Annotation?>? AnnotationSelectionChanged;

    /// <summary>Drawing finished or was canceled; the view model resets its draw toggles.</summary>
    public event Action? AnnotationDrawEnded;

    /// <summary>Ctrl+Z / Ctrl+Y (or Ctrl+Shift+Z) while editing annotations: roll the layer back or forward a step.</summary>
    public event Action? AnnotationUndoRequested;
    public event Action? AnnotationRedoRequested;

    private bool AnnotationActive => _annEditMode || _annDrawMode != AnnotationDrawMode.None;

    private void UpdateAnnCursor() =>
        Cursor = _annDrawMode != AnnotationDrawMode.None ? Cursors.Cross
            : _annEditMode ? Cursors.Arrow
            : Cursors.Hand;

    private void SelectAnnFromMap(Annotation? a)
    {
        _selectedAnnotation = a;
        _annDragVertex = -1;
        _annDragBody = false;
        InvalidateVisual();
        AnnotationSelectionChanged?.Invoke(a);
    }

    // ---------------------------------------------------------------- input (routed from MapView's mouse/key overrides)

    private bool AnnotationDown(Point pos, int clickCount)
    {
        if (_projection == null) return false;

        if (_annDrawMode != AnnotationDrawMode.None)
        {
            if (clickCount >= 2) { FinishAnnDraw(); return true; }
            _annDrawPoints.Add(ScreenToWorldXY(pos));
            _annCursor = pos;
            InvalidateVisual();
            return true;
        }

        // The selected shape's own handles win, so you can edit it without a neighbour stealing the grab.
        if (_selectedAnnotation is { } sel)
        {
            var vi = AnnNearestVertex(sel.Points, pos, VertexHitPx);
            if (vi >= 0) { _annDragVertex = vi; _annDragBody = false; InvalidateVisual(); return true; }

            var edge = AnnNearestMidpoint(sel.Points, sel.IsArea, pos, MidpointHitPx);
            if (edge >= 0)
            {
                _annDragVertex = AnnInsertVertex(sel.Points, edge);
                InvalidateVisual();
                AnnotationEdited?.Invoke();
                return true;
            }

            if (AnnBodyHit(sel, pos)) { _annDragBody = true; _annDragBodyLast = ScreenToWorldXY(pos); return true; }
        }

        // Otherwise pick another shape: a vertex grabs-and-drags it, its body just selects it.
        var (f, vertex) = AnnPickFeature(pos);
        if (f != null)
        {
            SelectAnnFromMap(f);
            if (vertex >= 0) _annDragVertex = vertex;
            InvalidateVisual();
            return true;
        }

        // Empty space: clear the selection and pan the map (so you can still move around while editing).
        if (_selectedAnnotation != null) SelectAnnFromMap(null);
        _dragStart = pos;
        _dragCenter = (_cx, _cy);
        _dragged = false;
        _annPanning = true;
        CaptureMouse();
        return true;
    }

    private bool AnnotationMove(Point p)
    {
        if (_annDragVertex >= 0 && _selectedAnnotation is { } v && _annDragVertex < v.Points.Count)
        {
            v.Points[_annDragVertex] = ScreenToWorldXY(p);
            InvalidateVisual();
            return true;
        }

        if (_annDragBody && _selectedAnnotation is { } b)
        {
            var w = ScreenToWorldXY(p);
            double dx = w.X - _annDragBodyLast.X, dy = w.Y - _annDragBodyLast.Y;
            for (var i = 0; i < b.Points.Count; i++) b.Points[i] = (b.Points[i].X + dx, b.Points[i].Y + dy);
            _annDragBodyLast = w;
            InvalidateVisual();
            return true;
        }

        if (_annPanning && _dragStart is { } start && Mouse.LeftButton == MouseButtonState.Pressed)
        {
            var d = p - start;
            if (Math.Abs(d.X) + Math.Abs(d.Y) > 3) _dragged = true;
            _cx = _dragCenter.X - d.X / Scale;
            _cy = _dragCenter.Y - d.Y / Scale;
            InvalidateVisual();
            return true;
        }

        if (_annDrawMode != AnnotationDrawMode.None) { _annCursor = p; InvalidateVisual(); return true; }
        return false;
    }

    private bool AnnotationUp(Point p)
    {
        if (_annDragVertex >= 0) { _annDragVertex = -1; AnnotationEdited?.Invoke(); return true; }
        if (_annDragBody) { _annDragBody = false; AnnotationEdited?.Invoke(); return true; }
        if (_annPanning) { _annPanning = false; _dragStart = null; return true; }
        return _annDrawMode != AnnotationDrawMode.None;   // clicks are handled on the down; swallow the up too
    }

    private bool AnnotationRightDown(Point pos)
    {
        if (_selectedAnnotation is { } sel)
        {
            var vi = AnnNearestVertex(sel.Points, pos, VertexHitPx);
            var min = sel.IsArea ? 3 : 2;
            if (vi >= 0 && sel.Points.Count > min)
            {
                sel.Points.RemoveAt(vi);
                if (_annDragVertex == vi) _annDragVertex = -1;
                InvalidateVisual();
                AnnotationEdited?.Invoke();
            }
        }

        return true;   // consume the right-click in edit mode (the teleport menu is suppressed)
    }

    /// <summary>Key handling while annotating; returns true when it consumed the key. Called from MapView's OnKeyDown.</summary>
    private bool AnnotationKeyDown(KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { AnnotationUndoRequested?.Invoke(); return true; }
            if (e.Key == Key.Y || (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)) { AnnotationRedoRequested?.Invoke(); return true; }
        }

        if (_annDrawMode != AnnotationDrawMode.None)
        {
            switch (e.Key)
            {
                case Key.Enter: FinishAnnDraw(); return true;
                case Key.Escape: CancelAnnDraw(); return true;
                case Key.Back:
                    if (_annDrawPoints.Count > 0) { _annDrawPoints.RemoveAt(_annDrawPoints.Count - 1); InvalidateVisual(); }
                    return true;
            }
        }
        else if (_annEditMode && _selectedAnnotation is { } sel && (e.Key == Key.Delete || e.Key == Key.Back))
        {
            _annLayer?.Shapes.Remove(sel);
            SelectAnnFromMap(null);
            AnnotationEdited?.Invoke();
            return true;
        }

        return false;
    }

    private void FinishAnnDraw()
    {
        var min = _annDrawMode == AnnotationDrawMode.Area ? 3 : 2;
        if (_annLayer != null && _annDrawPoints.Count >= min)
        {
            var area = _annDrawMode == AnnotationDrawMode.Area;
            var a = new Annotation(Annotation.NewId(), "", "",
                area ? AnnotationGeometry.Area : AnnotationGeometry.Path,
                new List<(double, double)>(_annDrawPoints));
            _annLayer.Shapes.Add(a);
            _annDrawPoints.Clear();
            _annDrawMode = AnnotationDrawMode.None;
            UpdateAnnCursor();
            AnnotationEdited?.Invoke();       // save + rebuild the list first, so the new shape's row exists…
            AnnotationDrawEnded?.Invoke();    // …reset the draw toggles…
            SelectAnnFromMap(a);              // …then select the new shape (its row is now there)
        }
        else
        {
            CancelAnnDraw();
        }
    }

    private void CancelAnnDraw()
    {
        var was = _annDrawMode != AnnotationDrawMode.None || _annDrawPoints.Count > 0;
        _annDrawPoints.Clear();
        _annDrawMode = AnnotationDrawMode.None;
        UpdateAnnCursor();
        InvalidateVisual();
        if (was) AnnotationDrawEnded?.Invoke();
    }

    // ---------------------------------------------------------------- hit testing (over world-cm point lists)

    private int AnnNearestVertex(IReadOnlyList<(double X, double Y)> pts, Point p, double hitPx)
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

    private int AnnNearestMidpoint(IReadOnlyList<(double X, double Y)> pts, bool isArea, Point p, double hitPx)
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

    private static int AnnInsertVertex(List<(double X, double Y)> pts, int edge)
    {
        var n = pts.Count;
        var a = pts[edge];
        var b = pts[(edge + 1) % n];
        pts.Insert(edge + 1, ((a.X + b.X) / 2, (a.Y + b.Y) / 2));
        return edge + 1;
    }

    private bool AnnBodyHit(Annotation f, Point p)
    {
        if (f.Points.Count < 2) return false;
        if (f.IsArea) return AnnPointInPolygon(f.Points, p);
        for (var i = 0; i + 1 < f.Points.Count; i++)
            if (DistanceToSegment(p, ScreenOf(f.Points[i]), ScreenOf(f.Points[i + 1])) <= PathHitPx)
                return true;
        return false;
    }

    private bool AnnPointInPolygon(IReadOnlyList<(double X, double Y)> pts, Point p)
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

    private (Annotation? Shape, int Vertex) AnnPickFeature(Point p)
    {
        if (_annLayer == null) return (null, -1);

        Annotation? vf = null;
        var vIndex = -1;
        var bestD = VertexHitPx * VertexHitPx;
        foreach (var f in _annLayer.Shapes)
            for (var i = 0; i < f.Points.Count; i++)
            {
                var s = ScreenOf(f.Points[i]);
                var d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
                if (d <= bestD) { bestD = d; vf = f; vIndex = i; }
            }

        if (vf != null) return (vf, vIndex);

        foreach (var f in _annLayer.Shapes)
            if (AnnBodyHit(f, p)) return (f, -1);

        return (null, -1);
    }

    // ---------------------------------------------------------------- drawing

    private const double AnnotationStroke = 2.4;
    private static readonly Brush DefaultAnnotationBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x4B)));
    // Cached pens/fills keyed by colour, so per-shape colours never allocate per render (S-001). BrushFor already
    // caches the solid brush; these wrap it once as a stroke pen and a translucent area fill.
    private readonly Dictionary<string, Pen> _annStrokePens = new();
    private readonly Dictionary<string, Brush> _annAreaFills = new();

    private Pen AnnStrokePen(string color)
    {
        if (_annStrokePens.TryGetValue(color, out var pen)) return pen;
        pen = Frozen(new Pen(AnnBrush(color), AnnotationStroke) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _annStrokePens[color] = pen;
        return pen;
    }

    private Brush AnnAreaFill(string color)
    {
        if (_annAreaFills.TryGetValue(color, out var fill)) return fill;
        var c = ((SolidColorBrush)AnnBrush(color)).Color;
        fill = Frozen(new SolidColorBrush(Color.FromArgb(0x3C, c.R, c.G, c.B)));
        _annAreaFills[color] = fill;
        return fill;
    }

    /// <summary>The shape's colour brush: its own colour, or the default annotation colour when blank.</summary>
    private Brush AnnBrush(string color)
    {
        if (string.IsNullOrWhiteSpace(color)) return DefaultAnnotationBrush;
        var b = BrushFor(color);
        return b is SolidColorBrush ? b : DefaultAnnotationBrush;   // BrushFor falls back to Brushes.Gray (a SolidColorBrush) on a bad colour
    }

    private void DrawAnnotations(DrawingContext dc)
    {
        if (_projection == null || _annLayer == null || _annLayer.Shapes.Count == 0) return;
        var pushed = _annotationsOpacity < 1.0;
        if (pushed) dc.PushOpacity(_annotationsOpacity);
        foreach (var a in _annLayer.Shapes)
        {
            if (a.Points.Count < 2) continue;
            var pts = a.Points.Select(ScreenOf).ToList();
            var stroke = AnnStrokePen(a.Color);
            if (a.IsArea)
            {
                if (pts.Count >= 3) dc.DrawGeometry(AnnAreaFill(a.Color), stroke, PolyGeometry(pts, true));
            }
            else
            {
                dc.DrawGeometry(null, stroke, PolyGeometry(pts, false));
            }

            if (!string.IsNullOrWhiteSpace(a.Label)) Label(dc, a.Label, pts[0], 6);
        }

        if (pushed) dc.Pop();
    }

    /// <summary>Editing overlay: the in-progress shape being traced, and the selected shape's vertex and midpoint handles.
    /// Reuses the water editor's handle styles (shared static pens/brushes) so the two editors look and feel the same.</summary>
    private void DrawAnnotationEditing(DrawingContext dc)
    {
        if (_projection == null) return;

        if (_annDrawMode != AnnotationDrawMode.None && _annDrawPoints.Count > 0)
        {
            var sp = _annDrawPoints.Select(ScreenOf).ToList();
            if (sp.Count >= 2) dc.DrawGeometry(null, DrawPen, PolyGeometry(sp, false));
            dc.DrawLine(RubberPen, sp[^1], _annCursor);
            if (_annDrawMode == AnnotationDrawMode.Area && sp.Count >= 2) dc.DrawLine(RubberPen, _annCursor, sp[0]);
            foreach (var s in sp) dc.DrawRectangle(VertexFill, VertexPen, new Rect(s.X - 3, s.Y - 3, 6, 6));
        }

        if (_annEditMode && _selectedAnnotation is { } sel && sel.Points.Count >= 2)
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
                var active = i == _annDragVertex;
                var r = active ? 4.5 : 3.5;
                dc.DrawRectangle(active ? VertexActiveFill : VertexFill, VertexPen,
                    new Rect(sp[i].X - r, sp[i].Y - r, r * 2, r * 2));
            }
        }
    }
}
