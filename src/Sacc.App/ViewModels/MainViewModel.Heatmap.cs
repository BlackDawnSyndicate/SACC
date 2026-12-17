using System;
using System.Collections.Generic;
using Sacc.Core.Intel;

namespace Sacc.App.ViewModels;

/// <summary>
/// Phase E, slice E1 — collection analytics: a player presence heatmap over the observation log. SACC has been
/// recording every player sighting as a passive sensor; this bins those positions by density to show where a
/// player (or everyone) spends their time. Pure binning lives in <see cref="HeatMap"/>; this only chooses the
/// observations and the window and hands the result to the map. Recomputed when the toggle, the window, the
/// selected player, or the log itself changes.
/// </summary>
public sealed partial class MainViewModel
{
    // ~150 m cells: fine enough to read movement corridors, coarse enough that sparse history still lights up.
    private const double HeatmapCellCm = 15000;

    private HeatMapResult? _mapHeat;

    /// <summary>The density grid the map paints, or null when the heatmap is off or there's nothing to show.</summary>
    public HeatMapResult? MapHeat => _mapHeat;

    public bool HasHeat => _mapHeat is { IsEmpty: false };

    /// <summary>Map tab: draw the player presence heatmap. Persisted.</summary>
    public bool MapShowHeatmap
    {
        get => Settings.MapShowHeatmap;
        set
        {
            if (value == Settings.MapShowHeatmap) return;
            Settings.MapShowHeatmap = value;
            Raise();
            Save();
            RecomputeHeatmap();
        }
    }

    public IReadOnlyList<string> HeatmapWindowChoices { get; } = new[] { "Last 24 hours", "Last 7 days", "All history" };

    /// <summary>The window selector text, mapped to <see cref="Sacc.Core.Model.Settings.MapHeatmapWindowHours"/>.</summary>
    public string HeatmapWindowText
    {
        get => Settings.MapHeatmapWindowHours switch { 24 => "Last 24 hours", 168 => "Last 7 days", _ => "All history" };
        set
        {
            var hours = value switch { "Last 24 hours" => 24, "Last 7 days" => 168, _ => 0 };
            if (hours == Settings.MapHeatmapWindowHours) return;
            Settings.MapHeatmapWindowHours = hours;
            Raise();
            Save();
            RecomputeHeatmap();
        }
    }

    /// <summary>What the current heatmap covers, for the UI.</summary>
    public string HeatmapScopeLabel => SelectedPlayer is { } p
        ? $"Where {(string.IsNullOrWhiteSpace(p.Nickname) ? p.SteamId : p.Nickname)} has been"
        : "Where everyone has been";

    private void InitHeatmap()
    {
        // A fresh read adds observations; refresh the live heatmap so it tracks the latest movements.
        _observations.Appended += _ => { if (Settings.MapShowHeatmap) RecomputeHeatmap(); };
        if (Settings.MapShowHeatmap) RecomputeHeatmap();
    }

    /// <summary>Rebuild the density grid for the current scope and window, and repaint.</summary>
    private void RecomputeHeatmap()
    {
        HeatMapResult? heat = null;
        if (Settings.MapShowHeatmap)
        {
            // One player if selected, otherwise every player we've logged.
            var obs = SelectedPlayer is { SteamId.Length: > 0 } p
                ? _observations.ForEntity(EntityKind.Player, p.SteamId)
                : _observations.OfKind(EntityKind.Player);

            // The log stamps observations in UTC, so bound the window in UTC too.
            DateTime? from = Settings.MapHeatmapWindowHours > 0
                ? DateTime.UtcNow.AddHours(-Settings.MapHeatmapWindowHours)
                : null;

            var built = HeatMap.Build(obs, HeatmapCellCm, from);
            if (!built.IsEmpty) heat = built;
        }

        _mapHeat = heat;
        Raise(nameof(MapHeat));
        Raise(nameof(HasHeat));
        Raise(nameof(HeatmapScopeLabel));
        MapChanged?.Invoke();
    }
}
