using Sacc.Core.Intel;
using Sacc.Core.Model;
using Xunit;

namespace Sacc.Core.Tests;

public class ObservationLogTests
{
    private static DateTime T(int minute) => new(2026, 1, 1, 12, minute, 0, DateTimeKind.Utc);

    private static Observation Obs(string id, int minute, EntityKind kind = EntityKind.Player, string src = "game") =>
        new(kind, id, T(minute), new Vec3(minute, 0, 0), Name: id, Source: src);

    [Fact]
    public void Add_And_Count()
    {
        var log = new ObservationLog();
        log.Add(Obs("A", 0));
        log.AddRange(new[] { Obs("A", 1), Obs("B", 2) });
        Assert.Equal(3, log.Count);
    }

    [Fact]
    public void Appended_FiresWithJustTheNewBatch()
    {
        var log = new ObservationLog();
        var seen = new List<Observation>();
        log.Appended += batch => seen.AddRange(batch);

        log.Add(Obs("A", 0));
        log.AddRange(new[] { Obs("B", 1), Obs("C", 2) });
        log.AddRange(Array.Empty<Observation>());   // no-op: must not fire

        Assert.Equal(3, seen.Count);
    }

    [Fact]
    public void ForEntity_ReturnsOnlyThatEntity_OldestFirst()
    {
        var log = new ObservationLog();
        log.AddRange(new[] { Obs("A", 2), Obs("B", 1), Obs("A", 0) });

        var track = log.ForEntity(EntityKind.Player, "A");

        Assert.Equal(2, track.Count);
        Assert.All(track, o => Assert.Equal("A", o.Id));
        Assert.True(track[0].Time < track[1].Time);   // oldest first
    }

    [Fact]
    public void ForEntity_IsKindScoped()
    {
        var log = new ObservationLog();
        log.Add(Obs("7", 0, EntityKind.Player));
        log.Add(Obs("7", 1, EntityKind.Vehicle));   // same id, different kind

        Assert.Single(log.ForEntity(EntityKind.Player, "7"));
        Assert.Single(log.ForEntity(EntityKind.Vehicle, "7"));
    }

    [Fact]
    public void OfKind_Filters()
    {
        var log = new ObservationLog();
        log.Add(Obs("A", 0, EntityKind.Player));
        log.Add(Obs("V1", 1, EntityKind.Vehicle));
        log.Add(Obs("B", 2, EntityKind.Player));

        Assert.Equal(2, log.OfKind(EntityKind.Player).Count);
        Assert.Single(log.OfKind(EntityKind.Vehicle));
    }

    [Fact]
    public void Between_IsInclusive()
    {
        var log = new ObservationLog();
        log.AddRange(new[] { Obs("A", 0), Obs("A", 5), Obs("A", 10) });

        var window = log.Between(T(5), T(10));

        Assert.Equal(2, window.Count);
        Assert.Equal(T(5), window[0].Time);
        Assert.Equal(T(10), window[1].Time);
    }

    [Fact]
    public void LatestPerEntity_TakesNewestPerEntity()
    {
        var log = new ObservationLog();
        log.AddRange(new[] { Obs("A", 0), Obs("B", 1), Obs("A", 5) });

        var latest = log.LatestPerEntity();

        Assert.Equal(2, latest.Count);
        Assert.Equal(T(5), Assert.Single(latest, o => o.Id == "A").Time);
        Assert.Equal(T(1), Assert.Single(latest, o => o.Id == "B").Time);
    }

    [Fact]
    public void LatestPerEntity_AsOf_IgnoresLaterObservations()
    {
        var log = new ObservationLog();
        log.AddRange(new[] { Obs("A", 0), Obs("A", 8) });

        // As of minute 5, the latest known A is the minute-0 sighting, not the minute-8 one.
        var snapshot = log.LatestPerEntity(asOf: T(5));

        var a = Assert.Single(snapshot);
        Assert.Equal(T(0), a.Time);
    }

    [Fact]
    public void LatestPerEntity_EqualTime_BreaksTieTowardMoreRecentlyRecorded()
    {
        var log = new ObservationLog();
        log.Add(new Observation(EntityKind.Player, "A", T(3), new Vec3(1, 0, 0), Source: "old"));
        log.Add(new Observation(EntityKind.Player, "A", T(3), new Vec3(2, 0, 0), Source: "new"));

        var a = Assert.Single(log.LatestPerEntity());
        Assert.Equal("new", a.Source);
    }
}
