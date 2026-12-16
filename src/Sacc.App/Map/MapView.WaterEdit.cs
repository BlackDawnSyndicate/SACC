using System.Windows;
using System.Windows.Media;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.Map;

/// <summary>
/// The Map tab's water display: the hand-editable water overlay (a <see cref="AnnotationLayer"/> of salt/fresh areas and
/// paths), drawn instead of the mined water when set. Editing is handled by the shared shape editor
/// (<see cref="MapView.ShapeEdit"/>); this partial only paints the water. Water shapes carry salt/fresh in
/// <see cref="Annotation.Water"/> and a path's world width in <see cref="Annotation.Width"/>.
/// </summary>
public sealed partial class MapView
{
    private AnnotationLayer? _waterOverlay;

    /// <summary>The editable water, drawn instead of the mined water when set; null falls back to the mined layer.</summary>
    public AnnotationLayer? WaterOverlay
    {
        get => _waterOverlay;
        set { _waterOverlay = value; InvalidateVisual(); }
    }

    private static readonly Brush FreshWaterFill = Frozen(new SolidColorBrush(Color.FromArgb(0x88, 0x3D, 0x9B, 0xE0)));
    private static readonly Brush SaltWaterFill = Frozen(new SolidColorBrush(Color.FromArgb(0x7A, 0x2E, 0x6C, 0xA6)));
    private static readonly Pen WaterOutlinePen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0x3D, 0x9B, 0xE0)), 1.3));

    // Draws the hand-edited water shapes of one kind: saltwater (sea) and/or freshwater (rivers, lakes). Each layer
    // toggle passes only its own kind, so the sea and freshwater overlays stay independent.
    private void DrawEditableWater(DrawingContext dc, AnnotationLayer overlay, bool salt, bool fresh)
    {
        if (_projection == null) return;
        foreach (var f in overlay.Shapes)
        {
            if (f.IsSalt ? !salt : !fresh) continue;
            if (f.Points.Count < 2) continue;
            var pts = f.Points.Select(ScreenOf).ToList();
            if (f.IsArea)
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
}
