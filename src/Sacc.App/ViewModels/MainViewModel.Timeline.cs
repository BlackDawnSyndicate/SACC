using System.Windows.Threading;
using Sacc.Core.Intel;

namespace Sacc.App.ViewModels;

/// <summary>
/// The temporal model's control surface (Phase C, slice C2): a global time scrubber over the
/// <see cref="ObservationLog"/>. In <b>live</b> mode the map shows the latest reads as always. In
/// <b>historic</b> mode it is pinned to an as-of time the user scrubs with a slider — the map then draws the
/// snapshot of what SACC last knew of each entity as of that moment (<see cref="MapHistoricSnapshot"/>), dimmed
/// by age via the C1 fade. A play/pause replay sweeps the as-of time across the whole span. Pure span math lives
/// in <see cref="Timeline"/>; this class only holds the mode, the as-of position, and the replay timer.
/// </summary>
public sealed partial class MainViewModel
{
    private bool _mapHistoricMode;
    private DateTime _mapAsOf;                 // the scrub position, in the log's base (UTC)
    private Timeline _mapTimeline;             // cached span; rebuilt lazily when the log grows
    private bool _timelineDirty = true;
    private DispatcherTimer? _replayTimer;
    private bool _replayPlaying;

    /// <summary>Wire the timeline to the historian so the slider's span tracks new observations. Called from InitIntel.</summary>
    private void InitTimeline()
    {
        _observations.Appended += _ =>
        {
            _timelineDirty = true;
            Raise(nameof(MapTimelineHasSpan));
            if (_mapHistoricMode) { Raise(nameof(MapTimelineFraction)); Raise(nameof(MapAsOfLabel)); }
        };
    }

    /// <summary>The span the slider covers; recomputed only when the log has grown since last asked.</summary>
    public Timeline MapTimeline
    {
        get
        {
            if (_timelineDirty) { _mapTimeline = Timeline.Of(_observations.All); _timelineDirty = false; }
            return _mapTimeline;
        }
    }

    /// <summary>True once there is a real span to scrub (at least two observations at different times).</summary>
    public bool MapTimelineHasSpan => !MapTimeline.IsEmpty;

    /// <summary>Replay mode: false = live (follow the latest reads); true = historic (pinned to the as-of time).</summary>
    public bool MapHistoricMode
    {
        get => _mapHistoricMode;
        set
        {
            if (_mapHistoricMode == value) return;
            _mapHistoricMode = value;
            if (value)
            {
                var tl = MapTimeline;
                if (_mapAsOf == default || _mapAsOf < tl.First || _mapAsOf > tl.Last) _mapAsOf = tl.Last;
            }
            else StopReplay();
            Raise();
            Raise(nameof(MapTimelineFraction));
            Raise(nameof(MapAsOfLabel));
            MapChanged?.Invoke();
        }
    }

    /// <summary>The current scrub time (UTC); only meaningful while <see cref="MapHistoricMode"/> is on.</summary>
    public DateTime MapAsOf => _mapAsOf;

    /// <summary>The snapshot the map draws while historic: the last-known observation of each entity as of the scrub time.</summary>
    public IReadOnlyList<Observation> MapHistoricSnapshot => _observations.LatestPerEntity(_mapAsOf);

    /// <summary>The slider position 0..1 across the span; setting it scrubs the as-of time and refreshes the map.</summary>
    public double MapTimelineFraction
    {
        get => MapTimeline.FractionOf(_mapAsOf);
        set
        {
            var tl = MapTimeline;
            if (tl.IsEmpty) return;
            var t = tl.AtFraction(value);
            if (t == _mapAsOf) return;
            _mapAsOf = t;
            Raise();
            Raise(nameof(MapAsOfLabel));
            if (_mapHistoricMode) MapChanged?.Invoke();
        }
    }

    /// <summary>What the scrubber reads out: "Live", the local as-of time while historic, or a no-history hint.</summary>
    public string MapAsOfLabel => _mapHistoricMode
        ? (MapTimeline.IsEmpty ? "No history recorded yet" : _mapAsOf.ToLocalTime().ToString("MMM d  HH:mm:ss"))
        : "Live";

    // ---- replay playback --------------------------------------------------------------------------------
    /// <summary>True while the replay is sweeping the as-of time forward.</summary>
    public bool MapReplayPlaying
    {
        get => _replayPlaying;
        private set { if (Set(ref _replayPlaying, value)) Raise(nameof(MapReplayButtonText)); }
    }

    /// <summary>Play/pause glyph for the replay button.</summary>
    public string MapReplayButtonText => _replayPlaying ? "⏸" : "▶";

    /// <summary>Toggle the replay sweep. A no-op unless historic with a real span; restarts from the start if at the end.</summary>
    public void ToggleReplay()
    {
        if (!_mapHistoricMode || MapTimeline.IsEmpty) return;
        if (_replayPlaying) { StopReplay(); return; }
        if (_mapAsOf >= MapTimeline.Last)
        {
            _mapAsOf = MapTimeline.First;
            Raise(nameof(MapTimelineFraction));
            Raise(nameof(MapAsOfLabel));
            MapChanged?.Invoke();
        }
        _replayTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(66) };   // ~15 fps
        _replayTimer.Tick -= ReplayTick;
        _replayTimer.Tick += ReplayTick;
        _replayTimer.Start();
        MapReplayPlaying = true;
    }

    private void StopReplay()
    {
        _replayTimer?.Stop();
        MapReplayPlaying = false;
    }

    private void ReplayTick(object? sender, EventArgs e)
    {
        var tl = MapTimeline;
        if (tl.IsEmpty) { StopReplay(); return; }
        // Sweep the whole span in ~20 seconds regardless of how long it really is (~300 ticks at 15 fps).
        var step = TimeSpan.FromTicks(Math.Max(1, tl.Span.Ticks / 300));
        var next = _mapAsOf + step;
        if (next >= tl.Last) { next = tl.Last; StopReplay(); }
        _mapAsOf = next;
        Raise(nameof(MapTimelineFraction));
        Raise(nameof(MapAsOfLabel));
        MapChanged?.Invoke();
    }
}
