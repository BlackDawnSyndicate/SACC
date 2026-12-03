namespace Sacc.Core;

/// <summary>How a friend's broadcast ended, as announced to the watcher.</summary>
public enum DepartKind
{
    /// <summary>They turned location sharing off (a graceful "stopped" final broadcast).</summary>
    Stopped,
    /// <summary>They closed SACC (a graceful "closed" final broadcast).</summary>
    Closed,
    /// <summary>They went silent without a final broadcast — inferred from a stale/absent fix.</summary>
    TimedOut,
}

/// <summary>One announced departure: who left and why, with the human notice to show.</summary>
public readonly record struct Departure(SharedLocation Who, DepartKind Kind)
{
    private string Name => string.IsNullOrWhiteSpace(Who.Name) ? "A friend" : Who.Name;

    /// <summary>The watcher-facing line, e.g. "Jackie has stopped location sharing".</summary>
    public string Message => Kind switch
    {
        DepartKind.Stopped => $"{Name} has stopped location sharing",
        DepartKind.Closed => $"{Name} has closed the client",
        _ => $"{Name} has timed out",
    };
}

/// <summary>
/// Turns each poll of friends' shared locations into departure notices. A friend is "live" while posting fresh
/// positions; when they stop we announce exactly once, on the live → gone transition: their final broadcast's reason
/// (<see cref="DepartReason.Stopped"/>/<see cref="DepartReason.Closed"/>), or <see cref="DepartKind.TimedOut"/> when
/// they simply went quiet (fix older than the timeout, or their message vanished) without one. If they resume, the
/// announcement re-arms. A friend first seen already-departed is not announced — we never saw them active. Pure and
/// stateful (no IO), so the lifecycle logic is unit-tested; feed it the friends-only list (self excluded) each tick.
/// </summary>
public sealed class DepartureTracker
{
    /// <summary>Default silence before a friend with no final broadcast is treated as timed out (seconds).</summary>
    public const int DefaultTimeoutSeconds = 90;

    private readonly int _timeoutSeconds;
    private readonly Dictionary<string, SharedLocation> _live = new(StringComparer.Ordinal);

    public DepartureTracker(int timeoutSeconds = DefaultTimeoutSeconds) =>
        _timeoutSeconds = timeoutSeconds > 0 ? timeoutSeconds : DefaultTimeoutSeconds;

    /// <summary>Feed the current friends (self already excluded) and the clock; returns departures to announce now.</summary>
    public IReadOnlyList<Departure> Update(IReadOnlyList<SharedLocation> friends, DateTimeOffset now)
    {
        var byId = new Dictionary<string, SharedLocation>(StringComparer.Ordinal);
        foreach (var f in friends)
            if (!byId.TryGetValue(f.Id, out var prev) || f.Updated > prev.Updated) byId[f.Id] = f;

        var departures = new List<Departure>();

        foreach (var loc in byId.Values)
        {
            var alive = loc.Depart == DepartReason.None && (now - loc.Updated).TotalSeconds <= _timeoutSeconds;
            if (alive)
                _live[loc.Id] = loc;   // (re)mark live; a resumed friend can depart and be announced again later
            else if (_live.Remove(loc.Id))   // live → gone transition: announce once (friends first seen gone are skipped)
                departures.Add(new Departure(loc, KindOf(loc)));
        }

        // Friends we were tracking as live who dropped out of the channel entirely → timed out.
        foreach (var id in _live.Keys.ToList())
        {
            if (byId.ContainsKey(id)) continue;
            departures.Add(new Departure(_live[id], DepartKind.TimedOut));
            _live.Remove(id);
        }

        return departures;
    }

    private static DepartKind KindOf(SharedLocation loc) => loc.Depart switch
    {
        DepartReason.Stopped => DepartKind.Stopped,
        DepartReason.Closed => DepartKind.Closed,
        _ => DepartKind.TimedOut,
    };
}
