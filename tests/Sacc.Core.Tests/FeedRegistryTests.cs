using Sacc.Core.Intel;
using Sacc.Core.Model;
using Xunit;

namespace Sacc.Core.Tests;

public class FeedRegistryTests
{
    // A test double that can both push (RaisePush) and be polled, and can be told to throw on poll.
    private sealed class FakeFeed : IFeed
    {
        private readonly List<Observation> _pollResult = new();
        private readonly bool _throwOnPoll;

        public FakeFeed(string id, FeedStatus status, bool throwOnPoll = false)
        {
            Id = id;
            DisplayName = id;
            Status = status;
            _throwOnPoll = throwOnPoll;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public FeedStatus Status { get; }
        public event Action<IReadOnlyList<Observation>>? Observed;

        public void QueuePoll(params Observation[] obs) => _pollResult.AddRange(obs);
        public void RaisePush(params Observation[] obs) => Observed?.Invoke(obs);

        public Task<IReadOnlyList<Observation>> PollAsync(CancellationToken ct = default)
        {
            if (_throwOnPoll) throw new InvalidOperationException("feed unreachable");
            return Task.FromResult<IReadOnlyList<Observation>>(_pollResult.ToList());
        }

        public Task<FeedStatus> TestAsync(CancellationToken ct = default) => Task.FromResult(Status);
    }

    private static Observation Obs(string id) =>
        new(EntityKind.Player, id, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), new Vec3(1, 2, 3), Source: "x");

    [Fact]
    public void PushedObservations_AreRecorded()
    {
        var log = new ObservationLog();
        var reg = new FeedRegistry(log);
        var feed = new FakeFeed("push", FeedStatus.Active("ok"));
        reg.Add(feed);

        feed.RaisePush(Obs("A"), Obs("B"));

        Assert.Equal(2, log.Count);
    }

    [Fact]
    public void Remove_StopsRecordingPushes()
    {
        var log = new ObservationLog();
        var reg = new FeedRegistry(log);
        var feed = new FakeFeed("push", FeedStatus.Active("ok"));
        reg.Add(feed);
        reg.Remove(feed);

        feed.RaisePush(Obs("A"));

        Assert.Equal(0, log.Count);
    }

    [Fact]
    public async Task PollAllAsync_RecordsPulledObservations()
    {
        var log = new ObservationLog();
        var reg = new FeedRegistry(log);
        var feed = new FakeFeed("pull", FeedStatus.Active("ok"));
        feed.QueuePoll(Obs("A"), Obs("B"), Obs("C"));
        reg.Add(feed);

        await reg.PollAllAsync();

        Assert.Equal(3, log.Count);
    }

    [Fact]
    public async Task PollAllAsync_OneThrowingFeed_DoesNotBreakTheSweep()
    {
        var log = new ObservationLog();
        var reg = new FeedRegistry(log);
        var bad = new FakeFeed("bad", FeedStatus.Unreachable("offline"), throwOnPoll: true);
        var good = new FakeFeed("good", FeedStatus.Active("ok"));
        good.QueuePoll(Obs("A"));
        reg.Add(bad);
        reg.Add(good);

        await reg.PollAllAsync();   // must not throw

        Assert.Equal(1, log.Count);
    }

    [Fact]
    public void Statuses_AggregatesEveryFeed()
    {
        var log = new ObservationLog();
        var reg = new FeedRegistry(log);
        reg.Add(new FakeFeed("a", FeedStatus.Active("on")));
        reg.Add(new FakeFeed("b", FeedStatus.Unconfigured("set a token")));

        var statuses = reg.Statuses;

        Assert.Equal(FeedState.Active, statuses["a"].State);
        Assert.Equal(FeedState.Unconfigured, statuses["b"].State);
        Assert.False(statuses["b"].IsUsable);
    }
}
