using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Navigation;
using System.Windows.Threading;
using Sacc.App.Map;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App;

/// <summary>
/// A small always-on-top overlay that shows the player's last copied position on the island map.
/// It never takes focus (so it can't steal keystrokes from the game) and is driven by the main window,
/// which feeds it a position each time SCUM copies coordinates with Ctrl+C.
/// </summary>
public partial class MinimapWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    private readonly DispatcherTimer _fade;

    public MinimapWindow()
    {
        InitializeComponent();
        _fade = new DispatcherTimer();
        _fade.Tick += (_, _) => StartFade();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Never activate (so the game keeps focus) and stay out of the taskbar / alt-tab.
        var h = new WindowInteropHelper(this).Handle;
        var ex = GetWindowLong(h, GWL_EXSTYLE);
        SetWindowLong(h, GWL_EXSTYLE, ex | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
    }

    public bool HasMap { get; private set; }

    /// <summary>The overlay's map view, so the owner can mirror the main map's layers onto it.</summary>
    public MapView Map => MiniMap;

    private Vec3? _prev;
    private double _heading; // degrees clockwise from north; kept across stationary samples

    /// <summary>Point the minimap at the loaded map tiles (call once the map is ready).</summary>
    public void SetMap(MapTemplate template, string tileTemplate, MapDataService data)
    {
        MiniMap.Data = data;
        MiniMap.SetMap(template, tileTemplate);
        HasMap = true;
    }

    /// <summary>Move the marker to a world position, recenter on it, and (optionally) rotate to the direction of travel.</summary>
    public void MoveTo(Vec3 world, double zoom, bool rotate)
    {
        MiniMap.SelfPosition = world;
        MiniMap.CenterOn(world.X, world.Y, zoom);
        if (rotate && _prev is { } p)
        {
            var b = MiniMap.MapBearing(p, world);
            if (!double.IsNaN(b)) _heading = b;
        }
        _prev = world;
        // Rotate the map so travel points up; the compass needle rotates with it so N still points north.
        var angle = rotate ? -_heading : 0;
        MapRotate.Angle = angle;
        NeedleRotate.Angle = angle;
        MiniMap.LabelUprightAngle = -angle;  // counter-rotate text so labels stay upright
    }

    /// <summary>
    /// Show the player's altitude: <paramref name="mslMetres"/> above sea level (always known from Z) and
    /// <paramref name="aglMetres"/> above the terrain grid (null when no grid height is known at the position).
    /// </summary>
    public void SetAltitude(double mslMetres, double? aglMetres, HeightUnit unit)
    {
        MslText.Text = $"MSL {Units.FormatHeight(mslMetres, unit)}";
        AglText.Text = aglMetres is { } agl ? $"AGL {Units.FormatHeight(agl, unit)}" : "AGL —";
        // In flight mode the HUD's own dials show altitude; keep the plain readout hidden so they don't overlap.
        AltitudePanel.Visibility = _flightMode ? Visibility.Collapsed : Visibility.Visible;
    }

    private bool _flightMode;

    /// <summary>Turn the flight HUD on/off: instrument overlays replace the plain MSL/AGL readout.</summary>
    public void SetFlightMode(bool on)
    {
        _flightMode = on;
        FlightPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) AltitudePanel.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// Update the flight instruments. Altitudes and vertical speed read in aviation units (feet, feet/minute)
    /// regardless of the app's height-unit setting. Altitudes always show; airspeed, ground speed and vertical speed
    /// show only when the fix pair is <see cref="FlightDynamics.Valid"/> (regular fixes), else "—". The attitude card
    /// and heading have two sources chosen by <paramref name="fromMotion"/>: Camera (false) uses the real view
    /// <paramref name="attitude"/> rotator from SCUM's copy (nose yaw for heading), falling back to flight-path pitch /
    /// wings level / course when a copy has none; Motion (true) uses the flight-path angle for pitch,
    /// <paramref name="inferredBankDeg"/> for bank and course over ground for heading, so it works in any camera view.
    /// Pitch translates 2 px per degree, clamped to ±40°; bank rotates the card.
    /// </summary>
    public void SetFlight(FlightDynamics d, double? aglMetres, double mslMetres,
                          Attitude? attitude = null, double? inferredBankDeg = null, bool fromMotion = false)
    {
        FltMslValue.Text = Units.FormatHeight(mslMetres, HeightUnit.Feet);
        FltAglValue.Text = aglMetres is { } agl ? Units.FormatHeight(agl, HeightUnit.Feet) : "—";
        if (d.Valid)
        {
            FltAirValue.Text = ((int)Math.Round(d.AirspeedKmh)).ToString();
            FltGsValue.Text = ((int)Math.Round(d.GroundSpeedKmh)).ToString();
            FltVsValue.Text = Units.FormatFpm(d.VerticalSpeedMs);
        }
        else
        {
            FltAirValue.Text = "—";
            FltGsValue.Text = "—";
            FltVsValue.Text = "—";
        }

        // Motion mode: attitude estimated from movement (flight-path pitch, bank inferred from turn rate) — works in
        // any camera. Camera mode (default): the real view rotator from the copy, with the motion-derived pitch and
        // wings-level as the fallback when a copy carries no rotator.
        double pitchDeg, rollDeg;
        if (fromMotion)
        {
            pitchDeg = d.Valid ? d.FlightPathAngleDeg : 0.0;
            rollDeg = inferredBankDeg ?? 0.0;
        }
        else
        {
            pitchDeg = attitude?.PitchDeg ?? (d.Valid ? d.FlightPathAngleDeg : 0.0);
            rollDeg = attitude?.RollDeg ?? 0.0;
        }
        AttPitch.Y = Math.Max(-40.0, Math.Min(40.0, pitchDeg)) * 2.0;
        // Right bank (roll positive) tilts the horizon so its right edge rises → rotate the card counter-clockwise.
        AttRoll.Angle = -rollDeg;

        // Heading: Motion mode uses course over ground (_heading, kept across stationary samples). Camera mode uses
        // where the view points (the rotator's yaw), turned into a world forward vector and run through the map's own
        // projection so it reads on the same compass as course; it falls back to _heading when a copy has no rotator.
        var headingDeg = _heading;
        if (!fromMotion && attitude is { } att && MiniMap.SelfPosition is { } here)
        {
            var yawRad = att.YawDeg * Math.PI / 180.0;
            var nose = MiniMap.MapBearing(here,
                new Vec3(here.X + Math.Cos(yawRad) * 1000.0, here.Y + Math.Sin(yawRad) * 1000.0, here.Z));
            if (!double.IsNaN(nose)) headingDeg = nose;
        }
        var hdg = ((int)Math.Round(headingDeg) % 360 + 360) % 360;
        HdgValue.Text = hdg.ToString("000");
    }

    /// <summary>Always-on mode: show and stay (no fade).</summary>
    public void ShowSteady()
    {
        _fade.Stop();
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        if (!IsVisible) Show();
    }

    /// <summary>On-copy mode: show at full opacity, then fade out after <paramref name="seconds"/> (reset on each call).</summary>
    public void Pulse(double seconds)
    {
        _fade.Stop();
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        if (!IsVisible) Show();
        _fade.Interval = TimeSpan.FromSeconds(Math.Max(1, seconds));
        _fade.Start();
    }

    public void HideNow()
    {
        _fade.Stop();
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        Hide();
    }

    private void StartFade()
    {
        _fade.Stop();
        var anim = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(1.2));
        anim.Completed += (_, _) => { if (Opacity < 0.05) Hide(); };
        BeginAnimation(OpacityProperty, anim);
    }

    // Keep the map a centered square the size of the viewport diagonal, so it covers the whole area at any
    // aspect ratio and any rotation (the overhang is clipped by MapHost).
    private void MapHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var w = e.NewSize.Width;
        var h = e.NewSize.Height;
        var diag = Math.Ceiling(Math.Sqrt(w * w + h * h)) + 2;
        MiniMap.Width = diag;
        MiniMap.Height = diag;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Hide_Click(object sender, RoutedEventArgs e) => OnHidden?.Invoke();

    /// <summary>Raised when the user clicks the ✕; the owner turns the minimap setting off.</summary>
    public event Action? OnHidden;

    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
        e.Handled = true;
    }
}
