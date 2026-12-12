using System.Windows;
using System.Windows.Media;
using Sacc.Core;

namespace Sacc.App.Map;

/// <summary>
/// The Map tab's hand-drawn annotations display: areas and paths you draw, styled by their own <see cref="Annotation.Color"/>
/// (blank = a default colour). Editing is handled by the shared shape editor (<see cref="MapView.ShapeEdit"/>); this partial
/// only paints the annotations and owns their show/opacity toggles. Per-colour pens and fills are cached so a shape's own
/// colour never allocates per render (S-001).
/// </summary>
public sealed partial class MapView
{
    private AnnotationLayer? _annLayer;
    private bool _showAnnotations = true;
    private double _annotationsOpacity = 1.0;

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

    private const double AnnotationStroke = 2.4;
    private static readonly Brush DefaultAnnotationBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x4B)));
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
}
