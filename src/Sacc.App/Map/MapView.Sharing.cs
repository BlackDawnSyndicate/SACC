using System.Windows;
using System.Windows.Media;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.Map;

/// <summary>Draws the friends who share their position over Discord (PNUT location sharing) as named green markers.</summary>
public sealed partial class MapView
{
    private IReadOnlyList<SharedLocation>? _sharedPlayers;

    public IReadOnlyList<SharedLocation>? SharedPlayers
    {
        get => _sharedPlayers;
        set { _sharedPlayers = value; InvalidateVisual(); }
    }

    private static readonly Brush FriendFill = Frozen(new SolidColorBrush(Color.FromRgb(0x3C, 0xC8, 0x7A)));
    private static readonly Pen FriendPen = Frozen(new Pen(Brushes.Black, 1.2));

    private void DrawSharedPlayers(DrawingContext dc)
    {
        if (_projection == null || _sharedPlayers is not { Count: > 0 } friends) return;
        foreach (var f in friends)
        {
            var p = WorldToScreen(new Vec3(f.X, f.Y, 0));
            if (Offscreen(p, 12)) continue;
            dc.DrawEllipse(FriendFill, FriendPen, p, 6, 6);
            Label(dc, string.IsNullOrWhiteSpace(f.Name) ? "friend" : f.Name, p, 6);
        }
    }
}
