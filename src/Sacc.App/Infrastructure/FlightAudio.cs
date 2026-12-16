using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using Sacc.Core;

namespace Sacc.App.Infrastructure;

/// <summary>
/// Plays the flight-mode GPWS/stall callouts. A single WPF <see cref="MediaPlayer"/> cycles a clip program while one
/// or more alarms are active and stops when they clear. When several alarms fire at once the program announces them
/// all in turn (terrain: warble → "terrain"; sink rate: "sink rate"; pull up: "pull up", when not stalled and terrain
/// is active or any two of altitude/terrain/sink rate are active; stall: warble → "stall"), concatenated in that order
/// and looped, so no hazard is masked. Clips resolve from the user's flight
/// folder first, then the bundled set (<see cref="AppPaths.FlightClip"/>), so a player can drop in their own WAVs.
/// Create and drive this on the UI thread — MediaPlayer is a DispatcherObject.
/// </summary>
public sealed class FlightAudio
{
    private readonly MediaPlayer _player = new();
    private string[]? _program;   // the currently looping program; null = silent
    private int _index;
    private FlightAlarms _active = FlightAlarms.None;   // alarm state the current program was built from
    private bool _activeEnabled;

    public FlightAudio() => _player.MediaEnded += (_, _) => Advance();

    // Concatenate the callout sequence for every active alarm, in altitude → terrain → sink rate → pull up → stall order,
    // so a loop through the program speaks each active hazard once per cycle. Null when nothing is active.
    // Pull up is one callout, sounded only when FlightAlarms.PullUp is set (never while stalled). The terrain callout
    // is not held back by a stall.
    private static string[]? BuildProgram(FlightAlarms a)
    {
        if (!a.Any) return null;
        var clips = new List<string>(7);
        if (a.Altitude) clips.Add("altitude.wav");
        if (a.Terrain) { clips.Add("warble.wav"); clips.Add("terrain.wav"); }
        if (a.SinkRate) clips.Add("sinkrate.wav");
        if (a.PullUp) clips.Add("pullup.wav");
        if (a.Stall) { clips.Add("warble.wav"); clips.Add("stall.wav"); }
        return clips.Count == 0 ? null : clips.ToArray();
    }

    /// <summary>
    /// Drive the audio from the current alarm state. Idempotent: while the set of active alarms is unchanged the
    /// current loop keeps running; it is rebuilt only when the alarms (or the enabled flag) change, and stops when
    /// nothing is active or audio is disabled.
    /// </summary>
    public void Apply(FlightAlarms alarms, bool audioEnabled)
    {
        if (alarms.Equals(_active) && audioEnabled == _activeEnabled) return;   // unchanged — let the current loop run
        _active = alarms;
        _activeEnabled = audioEnabled;
        _program = audioEnabled ? BuildProgram(alarms) : null;
        _index = 0;
        _player.Stop();
        if (_program != null) PlayCurrent();
    }

    /// <summary>Silence any callout (e.g. when flight mode or the minimap is turned off).</summary>
    public void Stop()
    {
        _program = null;
        _active = FlightAlarms.None;
        _activeEnabled = false;
        _player.Stop();
    }

    private void Advance()
    {
        if (_program == null) return;
        _index = (_index + 1) % _program.Length;
        PlayCurrent();
    }

    // Play the clip at _index, skipping any that are missing. Stops cleanly if none of the program's clips exist,
    // so a missing-file loop can never spin.
    private void PlayCurrent()
    {
        if (_program == null) return;
        for (var tries = 0; tries < _program.Length; tries++)
        {
            var path = AppPaths.FlightClip(_program[_index]);
            if (File.Exists(path))
            {
                try { _player.Open(new Uri(path)); _player.Play(); }
                catch { _program = null; }   // audio must never take the app down
                return;
            }
            _index = (_index + 1) % _program.Length;
        }
        _program = null;   // no clips available at all
    }
}
