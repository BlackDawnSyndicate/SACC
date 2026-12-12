namespace Sacc.Core.Intel;

/// <summary>
/// The uniform availability of a data feed, so every feed degrades the same way and the shell can show one
/// consistent status surface. Ordered from least to most capable.
/// </summary>
public enum FeedState
{
    /// <summary>Not possible in this build or edition (e.g. no baked credential, feature compiled out).</summary>
    Absent,
    /// <summary>Possible, but the user has not configured it yet (no token / channel / target).</summary>
    Unconfigured,
    /// <summary>Configured, but not reachable right now (offline, game not running, HTTP error).</summary>
    Unreachable,
    /// <summary>Configured and working.</summary>
    Active,
}

/// <summary>
/// A feed's current <see cref="State"/> plus a one-line human explanation — the single status-string
/// pattern that keeps optional features from silently no-opping (S-002). An absent/unconfigured/unreachable
/// feed always has a <see cref="Message"/> saying why, which the UI shows instead of nothing.
/// </summary>
public sealed record FeedStatus(FeedState State, string Message)
{
    /// <summary>True only when the feed is <see cref="FeedState.Active"/>.</summary>
    public bool IsUsable => State == FeedState.Active;

    public static FeedStatus Absent(string message) => new(FeedState.Absent, message);
    public static FeedStatus Unconfigured(string message) => new(FeedState.Unconfigured, message);
    public static FeedStatus Unreachable(string message) => new(FeedState.Unreachable, message);
    public static FeedStatus Active(string message) => new(FeedState.Active, message);
}

/// <summary>
/// A modular source of battlefield <see cref="Observation"/>s (players, vehicles, flags, shared pings, …).
/// Every integration — the game-chat read path, Discord location sharing, scum-map, and future SCUMbot /
/// GPortal / FTP — implements this one contract, so the app handles presence, absence and unreachability
/// uniformly and never silently no-ops (S-002). A feed may <b>push</b> (raise <see cref="Observed"/>) or be
/// <b>pulled</b> (<see cref="PollAsync"/>); whichever it does not do returns empty rather than throwing.
/// </summary>
public interface IFeed
{
    /// <summary>Stable id, also stamped onto each <see cref="Observation.Source"/> this feed produces.</summary>
    string Id { get; }

    /// <summary>Human-readable name for the status surface and feed list.</summary>
    string DisplayName { get; }

    /// <summary>The feed's current availability and a one-line reason.</summary>
    FeedStatus Status { get; }

    /// <summary>Raised when a push feed produces observations on its own.</summary>
    event Action<IReadOnlyList<Observation>>? Observed;

    /// <summary>Pull the latest observations now; returns empty for a pure push feed or when idle/unavailable.</summary>
    Task<IReadOnlyList<Observation>> PollAsync(CancellationToken ct = default);

    /// <summary>Probe configuration/connectivity and return the resulting status (backs a "Test" button).</summary>
    Task<FeedStatus> TestAsync(CancellationToken ct = default);
}
