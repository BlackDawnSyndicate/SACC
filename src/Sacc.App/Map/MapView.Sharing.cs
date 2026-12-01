using System.Windows;
using System.Windows.Media;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.Map;

/// <summary>A friend's shared position plus whether their identity looks suspicious (drawn red with a reason).</summary>
public sealed record SharedMarker(SharedLocation Loc, bool Suspect, string? Reason);

/// <summary>Draws the friends who share their position over Discord (PNUT location sharing) as named markers.</summary>
public sealed partial class MapView
{
    private IReadOnlyList<SharedMarker>? _sharedPlayers;

    public IReadOnlyList<SharedMarker>? SharedPlayers
    {
        get => _sharedPlayers;
        set { _sharedPlayers = value; InvalidateVisual(); }
    }

    private static readonly Brush FriendFill = Frozen(new SolidColorBrush(Color.FromRgb(0x3C, 0xC8, 0x7A)));
    private static readonly Brush SuspectFill = Frozen(new SolidColorBrush(Color.FromRgb(0xE2, 0x3B, 0x3B)));
    private static readonly Pen FriendPen = Frozen(new Pen(Brushes.Black, 1.2));

    private void DrawSharedPlayers(DrawingContext dc)
    {
        if (_projection == null || _sharedPlayers is not { Count: > 0 } friends) return;
        foreach (var f in friends)
        {
            var p = WorldToScreen(new Vec3(f.Loc.X, f.Loc.Y, 0));
            if (Offscreen(p, 12)) continue;
            dc.DrawEllipse(f.Suspect ? SuspectFill : FriendFill, FriendPen, p, 6, 6);
            var name = string.IsNullOrWhiteSpace(f.Loc.Name) ? "friend" : f.Loc.Name;
            Label(dc, f.Suspect ? name + " ⚠" : name, p, 6);
        }
    }
}
