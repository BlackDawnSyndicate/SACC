namespace Sacc.Core.Intel;

/// <summary>
/// Holds the app's <see cref="IFeed"/>s and funnels everything they produce into one <see cref="ObservationLog"/>.
/// Adding a feed wires its push <see cref="IFeed.Observed"/> event; <see cref="PollAllAsync"/> pulls the rest.
/// Keeps the feed set and their statuses in one place so the shell can render a single uniform status surface.
/// </summary>
public sealed class FeedRegistry
{
    private readonly List<IFeed> _feeds = new();
    private readonly ObservationLog _log;

    public FeedRegistry(ObservationLog log) => _log = log;

    public IReadOnlyList<IFeed> Feeds => _feeds;

    /// <summary>Register a feed and start recording its pushed observations into the log.</summary>
    public void Add(IFeed feed)
    {
        _feeds.Add(feed);
        feed.Observed += OnObserved;
    }

    /// <summary>Unregister a feed and stop recording from it.</summary>
    public void Remove(IFeed feed)
    {
        feed.Observed -= OnObserved;
        _feeds.Remove(feed);
    }

    private void OnObserved(IReadOnlyList<Observation> observations) => _log.AddRange(observations);

    /// <summary>
    /// Poll every feed and record what each returns. A feed that throws is skipped — its own
    /// <see cref="IFeed.Status"/> explains why — so one unreachable feed never breaks the sweep.
    /// </summary>
    public async Task PollAllAsync(CancellationToken ct = default)
    {
        foreach (var feed in _feeds)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                _log.AddRange(await feed.PollAsync(ct));
            }
            catch
            {
                // Swallowed by design: the feed reflects the failure in its Status; the sweep carries on.
            }
        }
    }

    /// <summary>Every feed's current status, keyed by <see cref="IFeed.Id"/>, for the status surface.</summary>
    public IReadOnlyDictionary<string, FeedStatus> Statuses =>
        _feeds.ToDictionary(f => f.Id, f => f.Status, StringComparer.Ordinal);
}
