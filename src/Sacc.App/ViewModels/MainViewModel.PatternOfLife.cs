using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Intel;

namespace Sacc.App.ViewModels;

/// <summary>
/// Phase E, slice E3 — pattern-of-life + anomaly detection. SACC learns each player's usual hours and usual area
/// from the observation log, then watches fresh reads for a deviation: on at an odd hour, or turning up far from
/// home. A break is routed through the <em>same</em> alert surface as the Phase-D watchboxes — an on-map notice
/// and the optional chime — so "something's off" lands the same way "a player entered Zone 3" does. The learning
/// and judgement are the pure <see cref="PatternOfLife"/> in Core; this chooses the history, dedupes, and
/// composes the message. Gated by a toggle because it scans history on each read.
/// </summary>
public sealed partial class MainViewModel
{
    private const double PolCellCm = 15000;           // same ~150 m grid as the heatmap for the "home" cell
    private const int MaxPatternBreaks = 20;
    private static readonly PolThresholds PolRules = new();

    private readonly Dictionary<string, string> _lastPolSignature = new(StringComparer.Ordinal);
    private ICommand? _clearPatternBreaks;

    /// <summary>Raised when a player breaks their pattern of life; the window surfaces it (notice + chime).</summary>
    public event Action<string>? PatternBreakAlerted;

    /// <summary>Recent pattern-of-life breaks, newest first — a visible record beyond the fading notice.</summary>
    public ObservableCollection<PatternBreakVM> RecentPatternBreaks { get; } = new();

    public bool HasPatternBreaks => RecentPatternBreaks.Count > 0;
    public string PatternBreaksLabel => $"Unusual activity ({RecentPatternBreaks.Count})";

    /// <summary>Watchbox tab: flag pattern-of-life breaks. Persisted.</summary>
    public bool FlagPatternBreaks
    {
        get => Settings.FlagPatternBreaks;
        set
        {
            if (value == Settings.FlagPatternBreaks) return;
            Settings.FlagPatternBreaks = value;
            Raise();
            Save();
            if (!value) _lastPolSignature.Clear();   // re-arm cleanly when switched back on
        }
    }

    public ICommand ClearPatternBreaksCommand => _clearPatternBreaks ??= new RelayCommand(() =>
    {
        RecentPatternBreaks.Clear();
        Raise(nameof(HasPatternBreaks));
        Raise(nameof(PatternBreaksLabel));
    }, () => RecentPatternBreaks.Count > 0);

    /// <summary>
    /// Judge each online player's latest sighting against their established pattern and surface the breaks. Called
    /// on each player refresh. For each player, the pattern is built from history <em>excluding</em> that latest
    /// sighting, so a genuinely novel hour or place registers as a deviation rather than folding into the baseline.
    /// A per-player signature dedupes, so one break alerts once and only re-fires after the player returns to form.
    /// </summary>
    public void EvaluatePatternBreaks()
    {
        if (!Settings.FlagPatternBreaks) return;

        var online = Players.Where(p => p.SteamId.Length > 0 && p.Location is not null
            && _profile.PlayersListedAt is { } at && p.LastSeen >= at);

        foreach (var pl in online)
        {
            var hist = _observations.ForEntity(EntityKind.Player, pl.SteamId);
            if (hist.Count < PolRules.MinObservations + 1) continue;   // need history beyond the probe sighting

            var probe = hist[hist.Count - 1];
            var pattern = PatternOfLife.BuildAll(hist.Take(hist.Count - 1), PolCellCm)
                .GetValueOrDefault(pl.SteamId);
            var brk = PatternOfLife.Assess(pattern, probe, PolRules);

            if (!brk.IsBreak)
            {
                _lastPolSignature.Remove(pl.SteamId);   // back in pattern — a later break can fire again
                continue;
            }

            var sig = $"{brk.UnusualTime}:{brk.UnusualPlace}:{brk.Hour}";
            if (_lastPolSignature.TryGetValue(pl.SteamId, out var prev) && prev == sig) continue;
            _lastPolSignature[pl.SteamId] = sig;

            var msg = ComposePatternBreak(pl, brk);
            RecentPatternBreaks.Insert(0, new PatternBreakVM(DateTime.Now, msg));
            while (RecentPatternBreaks.Count > MaxPatternBreaks) RecentPatternBreaks.RemoveAt(RecentPatternBreaks.Count - 1);
            Raise(nameof(HasPatternBreaks));
            Raise(nameof(PatternBreaksLabel));

            PatternBreakAlerted?.Invoke(msg);
            Status = msg;
        }
    }

    private string ComposePatternBreak(Sacc.Core.Model.PlayerRecord pl, PolBreak brk)
    {
        var name = string.IsNullOrWhiteSpace(pl.Nickname) ? pl.SteamId : pl.Nickname;
        var parts = new List<string>(2);
        if (brk.UnusualTime) parts.Add($"at an unusual hour ({brk.Hour:00}:00 UTC)");
        if (brk.UnusualPlace)
            parts.Add($"{Units.FormatDistance(brk.DistanceFromHomeCm / 100.0, Settings.DistanceUnit)} from their usual area");
        return $"Pattern break: {name} seen {string.Join(" and ", parts)}";
    }
}

/// <summary>One surfaced pattern-of-life break: when it was flagged and the one-line message.</summary>
public sealed class PatternBreakVM
{
    public PatternBreakVM(DateTime at, string message)
    {
        At = at;
        Message = message;
    }

    public DateTime At { get; }
    public string Message { get; }
    public string TimeText => At.ToString("HH:mm:ss");
}
