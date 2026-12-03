using System.Collections.Generic;
using System.IO;
using System.Windows.Media;

namespace Sacc.App.Infrastructure;

/// <summary>
/// Plays the short, gentle shared-locations alert chimes (friend online/offline, imposter, Mayday, Need a Ride). Unlike
/// the looping flight callouts these are one-shots: a single WPF <see cref="MediaPlayer"/> plays them in turn through a
/// small queue, so two chimes landing on the same poll don't talk over each other. Clips resolve from the user's events
/// folder first, then the bundled set (<see cref="AppPaths.EventClip"/>), so a player can drop in their own WAVs.
/// Create and drive this on the UI thread — MediaPlayer is a DispatcherObject.
/// </summary>
public sealed class EventAudio
{
    private readonly MediaPlayer _player = new();
    private readonly Queue<string> _queue = new();
    private bool _playing;

    public EventAudio() => _player.MediaEnded += (_, _) => Next();

    /// <summary>Queue a named chime (e.g. "online.wav"). It plays after any already in flight.</summary>
    public void Play(string file)
    {
        if (_queue.Count >= 8) return;   // a flood of events shouldn't build an unbounded backlog of chimes
        _queue.Enqueue(file);
        if (!_playing) Next();
    }

    /// <summary>Drop anything queued and stop (e.g. when sharing is turned off).</summary>
    public void Clear()
    {
        _queue.Clear();
        _playing = false;
        _player.Stop();
    }

    // Play the next queued clip, skipping any that are missing; goes idle when the queue drains.
    private void Next()
    {
        while (_queue.Count > 0)
        {
            var path = AppPaths.EventClip(_queue.Dequeue());
            if (!File.Exists(path)) continue;
            try { _player.Open(new Uri(path)); _player.Play(); _playing = true; return; }
            catch { /* audio must never take the app down; try the next */ }
        }
        _playing = false;
    }
}
