using System;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Intel;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>
/// Phase F — line of sight. A two-click map tool: pick the observer, then the target, and SACC walks the ground
/// profile between them (bilinear over the terrain grid) and says whether the view is clear or terrain blocks it,
/// drawing the sight line on the map. The geometry is the pure <see cref="LineOfSight"/> in Core; this holds the
/// two points, the eye heights, and the result, and pushes the overlay to the map. Needs a terrain grid loaded —
/// with none it says so rather than silently doing nothing (S-002).
/// </summary>
public sealed partial class MainViewModel
{
    private const double EarthRadiusCm = 6_371_000d * 100;   // mean Earth radius, for the optional curvature term

    private bool _losToolActive;
    private Vec3? _losObserver;
    private Vec3? _losTarget;
    private LosOutcome? _losResult;
    private ICommand? _clearLos;

    /// <summary>Whether the line-of-sight tool is armed (clicks on the map set the observer then the target).</summary>
    public bool LosToolActive
    {
        get => _losToolActive;
        set
        {
            if (!Set(ref _losToolActive, value)) return;
            if (value) ViewshedActive = false;   // the two click-tools can't both own the map click
            else ResetLos();                     // disarming clears the points and the overlay
            Raise(nameof(LosHint));
        }
    }

    /// <summary>Whether a terrain grid is loaded — the tool can't compute without one.</summary>
    public bool HasTerrain => Terrain is not null;

    /// <summary>The overlay the map draws: the two points, the verdict, and the obstruction (null = nothing to draw).</summary>
    public (Vec3 Observer, Vec3 Target, bool Visible, Vec3? Obstruction)? MapLos =>
        _losObserver is { } o && _losTarget is { } t && _losResult is { } r && r.Status != LosStatus.NoTerrain
            ? (o, t, r.IsVisible, r.Obstruction)
            : null;

    /// <summary>Observer eye height, in metres (stored in cm). Recomputes if both points are set.</summary>
    public double LosObserverHeightM
    {
        get => Settings.LosObserverHeightCm / 100.0;
        set { var cm = value * 100.0; if (cm == Settings.LosObserverHeightCm) return; Settings.LosObserverHeightCm = cm; Raise(); Save(); ComputeLos(); }
    }

    /// <summary>Target height, in metres (stored in cm).</summary>
    public double LosTargetHeightM
    {
        get => Settings.LosTargetHeightCm / 100.0;
        set { var cm = value * 100.0; if (cm == Settings.LosTargetHeightCm) return; Settings.LosTargetHeightCm = cm; Raise(); Save(); ComputeLos(); }
    }

    /// <summary>Account for Earth's curvature along the sight line. Persisted.</summary>
    public bool LosUseCurvature
    {
        get => Settings.LosUseCurvature;
        set { if (value == Settings.LosUseCurvature) return; Settings.LosUseCurvature = value; Raise(); Save(); ComputeLos(); }
    }

    public bool HasLosResult => _losResult is { } r && r.Status != LosStatus.NoTerrain;

    /// <summary>Instruction / result line for the tool.</summary>
    public string LosHint
    {
        get
        {
            if (!_losToolActive) return "Turn on the tool, then click the observer and the target on the map.";
            if (!HasTerrain) return "Load a terrain grid first (Map → GM spawn → Terrain: Load…).";
            if (_losObserver is null) return "Click the observer's position on the map.";
            if (_losTarget is null) return "Now click the target's position.";
            return LosStatusText;
        }
    }

    /// <summary>The verdict line once both points are set.</summary>
    public string LosStatusText => _losResult switch
    {
        { Status: LosStatus.Visible } r => $"✓ Clear line of sight · {Dist(r.RangeCm)}",
        { Status: LosStatus.Blocked } r => $"✗ Blocked by terrain · {Dist(r.RangeCm)}",
        { Status: LosStatus.NoTerrain } => "No terrain under the observer or target.",
        _ => "",
    };

    public ICommand ClearLosCommand => _clearLos ??= new RelayCommand(ResetLos, () => _losObserver != null || _losTarget != null);

    /// <summary>Called from the map-click handler while the tool is armed: first click sets the observer, second the target.</summary>
    private void LosClick(Vec3 world)
    {
        if (_losObserver is null || _losTarget is not null)
        {
            // Start fresh: this click is the observer.
            _losObserver = world;
            _losTarget = null;
            _losResult = null;
        }
        else
        {
            _losTarget = world;
        }
        ComputeLos();
        Raise(nameof(LosHint));
    }

    private void ComputeLos()
    {
        if (_losObserver is { } o && _losTarget is { } t)
        {
            if (Terrain is { } grid)
            {
                _losResult = LineOfSight.Compute(
                    o.X, o.Y, Settings.LosObserverHeightCm,
                    t.X, t.Y, Settings.LosTargetHeightCm,
                    (x, y) => grid.AtBilinear(x, y),
                    grid.CellSizeCm,
                    maxRangeCm: 0,
                    earthRadiusCm: Settings.LosUseCurvature ? EarthRadiusCm : 0);
            }
            else
            {
                _losResult = new LosOutcome(LosStatus.NoTerrain, 0, null);
            }
        }

        Raise(nameof(MapLos));
        Raise(nameof(HasLosResult));
        Raise(nameof(LosStatusText));
        Raise(nameof(LosHint));
        MapChanged?.Invoke();
    }

    private void ResetLos()
    {
        _losObserver = null;
        _losTarget = null;
        _losResult = null;
        Raise(nameof(MapLos));
        Raise(nameof(HasLosResult));
        Raise(nameof(LosStatusText));
        Raise(nameof(LosHint));
        MapChanged?.Invoke();
    }

    private string Dist(double cm) => Units.FormatDistance(cm / 100.0, Settings.DistanceUnit);
}
