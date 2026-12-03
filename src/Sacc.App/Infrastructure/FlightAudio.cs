using System.IO;
using System.Windows.Media;
using Sacc.Core;

namespace Sacc.App.Infrastructure;

/// <summary>
/// Plays the flight-mode GPWS/stall callouts. A single WPF <see cref="MediaPlayer"/> cycles a clip program while an
/// alarm is active (terrain: warble → "terrain" → "pull up"; stall: warble → "stall") and stops when it clears.
/// Clips resolve from the user's flight folder first, then the bundled set (<see cref="AppPaths.FlightClip"/>), so a
/// player can drop in their own WAVs. Create and drive this on the UI thread — MediaPlayer is a DispatcherObject.
/// </summary>
public sealed class FlightAudio
{
    private static readonly string[] TerrainProgram = { "warble.wav", "terrain.wav", "pullup.wav" };
    private static readonly string[] StallProgram = { "warble.wav", "stall.wav" };

    private readonly MediaPlayer _player = new();
    private string[]? _program;   // the currently looping program; null = silent
    private int _index;

    public FlightAudio() => _player.MediaEnded += (_, _) => Advance();

    /// <summary>
    /// Drive the audio from the current alarm state. Idempotent: starts or keeps the right loop, or stops when there
    /// is nothing to sound (alarm cleared, or audio disabled). <see cref="FlightAlarms"/> already gives Terrain
    /// priority over Stall, so at most one program is active.
    /// </summary>
    public void Apply(FlightAlarms alarms, bool audioEnabled)
    {
        var want = !audioEnabled ? null
                 : alarms.Terrain ? TerrainProgram
                 : alarms.Stall ? StallProgram
                 : null;

        if (ReferenceEquals(want, _program)) return;   // unchanged — let the current loop run
        _program = want;
        _index = 0;
        _player.Stop();
        if (_program != null) PlayCurrent();
    }

    /// <summary>Silence any callout (e.g. when flight mode or the minimap is turned off).</summary>
    public void Stop()
    {
        _program = null;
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
