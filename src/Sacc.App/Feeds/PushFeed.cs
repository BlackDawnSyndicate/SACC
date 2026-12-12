using Sacc.Core.Intel;

namespace Sacc.App.Feeds;

/// <summary>
/// A push-only <see cref="IFeed"/> adapter. The view-model reports observations it has already parsed from a
/// bespoke subsystem — the in-game chat reads, Discord location sharing — via <see cref="Report"/>, and the feed's
/// live availability is a delegate onto the view-model's existing state (GameOk, sharing config, …). This lets
/// those paths flow through the uniform feed → registry → log pipeline without rewriting their internals yet.
/// Pulling is a no-op; these feeds only push.
/// </summary>
public sealed class PushFeed : IFeed
{
    private readonly Func<FeedStatus> _status;

    public PushFeed(string id, string displayName, Func<FeedStatus> status)
    {
        Id = id;
        DisplayName = displayName;
        _status = status;
    }

    public string Id { get; }
    public string DisplayName { get; }
    public FeedStatus Status => _status();

    public event Action<IReadOnlyList<Observation>>? Observed;

    /// <summary>Report freshly observed entities into the pipeline; a no-op when the batch is empty.</summary>
    public void Report(IReadOnlyList<Observation> observations)
    {
        if (observations.Count > 0) Observed?.Invoke(observations);
    }

    public Task<IReadOnlyList<Observation>> PollAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Observation>>(Array.Empty<Observation>());

    public Task<FeedStatus> TestAsync(CancellationToken ct = default) => Task.FromResult(Status);
}
