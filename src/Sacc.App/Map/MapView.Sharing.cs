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
    private bool _showMessageFlags;
    private string? _selectedFriendId;   // friend whose full status flag is shown after a click (null = none)

    public IReadOnlyList<SharedMarker>? SharedPlayers
    {
        get => _sharedPlayers;
        set { _sharedPlayers = value; InvalidateVisual(); }
    }

    /// <summary>Show every friend's status as a flag (12-char preview) rather than only the one clicked.</summary>
    public bool ShowMessageFlags
    {
        get => _showMessageFlags;
        set { if (_showMessageFlags == value) return; _showMessageFlags = value; InvalidateVisual(); }
    }

    /// <summary>The number of on-map characters a friend's status preview flag is truncated to.</summary>
    private const int StatusFlagChars = 12;

    private static readonly Brush FriendFill = Frozen(new SolidColorBrush(Color.FromRgb(0x3C, 0xC8, 0x7A)));
    private static readonly Brush SuspectFill = Frozen(new SolidColorBrush(Color.FromRgb(0xE2, 0x3B, 0x3B)));
    private static readonly Brush MaydayFill = Frozen(new SolidColorBrush(Color.FromRgb(0xE2, 0x3B, 0x3B)));
    private static readonly Brush NeedRideFill = Frozen(new SolidColorBrush(Color.FromRgb(0xF2, 0xB1, 0x3B)));
    private static readonly Pen MaydayRing = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xE2, 0x3B, 0x3B)), 1.5));
    private static readonly Pen NeedRideRing = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xF2, 0xB1, 0x3B)), 1.5));
    private static readonly Pen FriendPen = Frozen(new Pen(Brushes.Black, 1.2));
    private static readonly Brush StatusBack = Frozen(new SolidColorBrush(Color.FromArgb(0xC8, 0x10, 0x14, 0x18)));
    private static readonly Pen StatusPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x5F, 0xCB, 0x6B)), 1));

    private void DrawSharedPlayers(DrawingContext dc)
    {
        if (_projection == null || _sharedPlayers is not { Count: > 0 } friends) return;
        var nowAge = DateTimeOffset.Now;   // friend fixes carry a DateTimeOffset; one read per frame (S-001: no alloc)
        foreach (var f in friends)
        {
            var p = WorldToScreen(new Vec3(f.Loc.X, f.Loc.Y, 0));
            if (Offscreen(p, 14)) continue;
            var op = _markerAgeFade is { } fade ? fade.OpacityFor(nowAge - f.Loc.Updated) : 1.0;
            var pushed = op < 1.0;
            if (pushed) dc.PushOpacity(op);
            var tag = f.Loc.Tag;
            // Fill precedence: a suspected imposter stays red; otherwise a distress tag recolours the marker.
            var fill = f.Suspect ? SuspectFill
                : tag == ShareStatusTag.Mayday ? MaydayFill
                : tag == ShareStatusTag.NeedRide ? NeedRideFill
                : FriendFill;
            dc.DrawEllipse(fill, FriendPen, p, 6, 6);
            // A tag draws an alert ring around the marker so it stands out at a glance (cheap, allocation-free — S-001).
            if (tag == ShareStatusTag.Mayday) dc.DrawEllipse(null, MaydayRing, p, 9, 9);
            else if (tag == ShareStatusTag.NeedRide) dc.DrawEllipse(null, NeedRideRing, p, 9, 9);
            var name = string.IsNullOrWhiteSpace(f.Loc.Name) ? "friend" : f.Loc.Name;
            Label(dc, f.Suspect ? name + " ⚠" : name, p, 6);

            var status = f.Loc.Status;
            var selected = f.Loc.Id == _selectedFriendId;
            if (selected && !string.IsNullOrWhiteSpace(status))
                DrawStatusFlag(dc, status, p, full: true);                     // click → full message, wrapped
            else if (tag != ShareStatusTag.None)
                DrawStatusFlag(dc, ShortStatus(ShareStatusPresets.For(tag).Message), p, full: false);   // tag always shows
            else if (_showMessageFlags && !string.IsNullOrWhiteSpace(status))
                DrawStatusFlag(dc, ShortStatus(status), p, full: false);       // flags on → 12-char preview
            if (pushed) dc.Pop();
        }
    }

    // One-line preview, truncated to StatusFlagChars with an ellipsis; newlines collapse to spaces.
    private static string ShortStatus(string s)
    {
        var one = s.ReplaceLineEndings(" ").Trim();
        return one.Length > StatusFlagChars ? one[..StatusFlagChars] + "…" : one;
    }

    // A small status banner below-right of the marker: one short line (preview) or up to three wrapped lines (full).
    private void DrawStatusFlag(DrawingContext dc, string text, Point at, bool full)
    {
        var ft = new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            LabelFace, 10.5, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (full) { ft.MaxTextWidth = 220; ft.MaxLineCount = 3; ft.Trimming = TextTrimming.CharacterEllipsis; }
        var origin = new Point(at.X + 9, at.Y + 7);
        if (_labelUpright != 0) dc.PushTransform(new RotateTransform(_labelUpright, at.X, at.Y));
        dc.DrawRoundedRectangle(StatusBack, StatusPen, new Rect(origin.X - 4, origin.Y - 2, ft.Width + 8, ft.Height + 4), 3, 3);
        dc.DrawText(ft, origin);
        if (_labelUpright != 0) dc.Pop();
    }

    // Hit-test a click against friend markers; sets the one whose full status flag to show (or clears it).
    internal void SelectFriendAt(Point p)
    {
        string? hit = null;
        if (_projection != null && _sharedPlayers is { Count: > 0 } friends)
        {
            var bestD = 10.0 * 10.0;
            foreach (var f in friends)
            {
                var s = WorldToScreen(new Vec3(f.Loc.X, f.Loc.Y, 0));
                var d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
                if (d < bestD) { bestD = d; hit = f.Loc.Id; }
            }
        }
        if (hit != _selectedFriendId) { _selectedFriendId = hit; InvalidateVisual(); }
    }
}
