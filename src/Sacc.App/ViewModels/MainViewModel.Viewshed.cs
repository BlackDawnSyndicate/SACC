using System;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Intel;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>
/// Phase F — viewshed. A one-click map tool: pick an observer and SACC sweeps a fan of sightlines out to a chosen
/// radius and shades everywhere the observer can see across the terrain. The geometry is the pure
/// <see cref="Viewshed"/> in Core (same bilinear ground and eye/curvature settings as the line-of-sight tool); this
/// holds the observer, the radius, and the result, and pushes the overlay to the map. Needs a terrain grid loaded —
/// with none it says so rather than silently doing nothing (S-002). Mutually exclusive with the LOS tool so map
/// clicks are never ambiguous.
/// </summary>
public sealed partial class MainViewModel
{
    // A full circle of rays; the step is the grid cell size, so the sweep resolves terrain at its native detail.
    private const int ViewshedRays = 360;

    private bool _viewshedActive;
    private Vec3? _viewObserver;
    private ViewshedResult? _viewResult;
    private ICommand? _clearViewshed;

    /// <summary>Whether the viewshed tool is armed (a click on the map sets the observer and sweeps).</summary>
    public bool ViewshedActive
    {
        get => _viewshedActive;
        set
        {
            if (!Set(ref _viewshedActive, value)) return;
            if (value) LosToolActive = false;   // the two click-tools can't both own the map click
            else ResetViewshed();
            Raise(nameof(ViewshedHint));
        }
    }

    /// <summary>The overlay the map draws: the viewshed sweep, or null when there's nothing to show.</summary>
    public ViewshedResult? MapViewshed =>
        _viewResult is { IsEmpty: false } r ? r : null;

    /// <summary>How far the sweep looks, in metres (stored in cm). Recomputes if an observer is set.</summary>
    public double ViewshedRadiusM
    {
        get => Settings.ViewshedRadiusCm / 100.0;
        set
        {
            var cm = Math.Max(1, value) * 100.0;
            if (cm == Settings.ViewshedRadiusCm) return;
            Settings.ViewshedRadiusCm = cm; Raise(); Save(); ComputeViewshed();
        }
    }

    public bool HasViewshedResult => _viewResult is { IsEmpty: false };

    /// <summary>Instruction / result line for the tool.</summary>
    public string ViewshedHint
    {
        get
        {
            if (!_viewshedActive) return "Turn on the tool, then click an observer on the map to sweep what they can see.";
            if (!HasTerrain) return "Load a terrain grid first (Map → GM spawn → Terrain: Load…).";
            if (_viewObserver is null) return "Click the observer's position on the map.";
            if (_viewResult is { IsEmpty: true }) return "No terrain under that spot — pick another.";
            return $"Visible area within {Dist(Settings.ViewshedRadiusCm)}. Click again to move the observer.";
        }
    }

    public ICommand ClearViewshedCommand => _clearViewshed ??= new RelayCommand(ResetViewshed, () => _viewObserver != null);

    /// <summary>Called from the map-click handler while the tool is armed: set the observer and sweep.</summary>
    private void ViewshedClick(Vec3 world)
    {
        _viewObserver = world;
        ComputeViewshed();
        Raise(nameof(ViewshedHint));
    }

    private void ComputeViewshed()
    {
        if (_viewObserver is { } o)
        {
            if (Terrain is { } grid)
            {
                _viewResult = Viewshed.Compute(
                    o.X, o.Y, Settings.LosObserverHeightCm,
                    (x, y) => grid.AtBilinear(x, y),
                    Settings.ViewshedRadiusCm, ViewshedRays, grid.CellSizeCm,
                    targetHeightCm: Settings.LosTargetHeightCm,
                    earthRadiusCm: Settings.LosUseCurvature ? EarthRadiusCm : 0);
            }
            else
            {
                _viewResult = ViewshedResult.Empty;
            }
        }

        Raise(nameof(MapViewshed));
        Raise(nameof(HasViewshedResult));
        Raise(nameof(ViewshedHint));
        MapChanged?.Invoke();
    }

    private void ResetViewshed()
    {
        _viewObserver = null;
        _viewResult = null;
        Raise(nameof(MapViewshed));
        Raise(nameof(HasViewshedResult));
        Raise(nameof(ViewshedHint));
        MapChanged?.Invoke();
    }
}
