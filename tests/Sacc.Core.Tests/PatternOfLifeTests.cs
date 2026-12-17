using System;
using System.Collections.Generic;
using System.Linq;
using Sacc.Core.Intel;
using Sacc.Core.Model;
using Xunit;

namespace Sacc.Core.Tests;

public class PatternOfLifeTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private const double CellCm = 15000;

    // A player sighting at a given UTC hour and position.
    private static Observation P(string id, int hour, double x = 0, double y = 0) =>
        new(EntityKind.Player, id, Day.AddHours(hour), new Vec3(x, y, 0));

    // History: 'count' sightings, all at the given hour and spot.
    private static IEnumerable<Observation> History(string id, int hour, int count, double x = 0, double y = 0) =>
        Enumerable.Range(0, count).Select(i => new Observation(EntityKind.Player, id,
            Day.AddDays(i).AddHours(hour), new Vec3(x, y, 0)));

    [Fact]
    public void BuildAllEmptyIsEmpty() =>
        Assert.Empty(PatternOfLife.BuildAll(Array.Empty<Observation>(), CellCm));

    [Fact]
    public void BuildAllIgnoresNonPlayers()
    {
        var obs = new[]
        {
            P("a", 10),
            new Observation(EntityKind.Vehicle, "v", Day, new Vec3(0, 0, 0)),
        };
        var all = PatternOfLife.BuildAll(obs, CellCm);
        Assert.True(all.ContainsKey("a"));
        Assert.False(all.ContainsKey("v"));
    }

    [Fact]
    public void BuildAllCountsHoursAndTotal()
    {
        var obs = new[] { P("a", 10), P("a", 10), P("a", 22) };
        var p = PatternOfLife.BuildAll(obs, CellCm)["a"];
        Assert.Equal(3, p.Total);
        Assert.Equal(2, p.HourCounts[10]);
        Assert.Equal(1, p.HourCounts[22]);
        Assert.Equal(10, p.PeakHour);
        Assert.Equal(2, p.ActiveHourCount);
    }

    [Fact]
    public void HomeCellIsBusiestAndDeterministicOnTies()
    {
        // Two sightings in cell (0,0), two in (1,0) → tie; deterministic tiebreak picks the lower (0,0).
        var obs = new[]
        {
            P("a", 10, 0, 0), P("a", 10, 100, 100),           // cell (0,0)
            P("a", 10, 20000, 0), P("a", 10, 20100, 0),       // cell (1,0)
        };
        var p = PatternOfLife.BuildAll(obs, CellCm)["a"];
        Assert.Equal((0L, 0L), p.HomeCell);
        Assert.Equal(2, p.HomeCount);
    }

    [Fact]
    public void HourShareIsFraction()
    {
        var p = PatternOfLife.BuildAll(History("a", 10, 4).ToList(), CellCm)["a"];
        Assert.Equal(1.0, p.HourShare(10));
        Assert.Equal(0.0, p.HourShare(3));
    }

    [Fact]
    public void NotEstablishedYieldsNoBreak()
    {
        var p = PatternOfLife.BuildAll(History("a", 10, 5).ToList(), CellCm)["a"]; // only 5 < 20
        var b = PatternOfLife.Assess(p, P("a", 3), new PolThresholds());
        Assert.False(b.IsBreak);
    }

    [Fact]
    public void NovelHourIsUnusualTime()
    {
        var p = PatternOfLife.BuildAll(History("a", 10, 30).ToList(), CellCm)["a"]; // always hour 10
        var b = PatternOfLife.Assess(p, P("a", 3), new PolThresholds());
        Assert.True(b.UnusualTime);
        Assert.Equal(3, b.Hour);
    }

    [Fact]
    public void KnownHourIsNotUnusualTime()
    {
        var p = PatternOfLife.BuildAll(History("a", 10, 30).ToList(), CellCm)["a"];
        var b = PatternOfLife.Assess(p, P("a", 10), new PolThresholds());
        Assert.False(b.UnusualTime);
    }

    [Fact]
    public void FarFromHomeIsUnusualPlace()
    {
        var p = PatternOfLife.BuildAll(History("a", 10, 30, 0, 0).ToList(), CellCm)["a"]; // home near origin
        var b = PatternOfLife.Assess(p, P("a", 10, 1_000_000, 0), new PolThresholds()); // 10 km east
        Assert.True(b.UnusualPlace);
        Assert.False(b.UnusualTime);
        Assert.True(b.DistanceFromHomeCm > 400000);
    }

    [Fact]
    public void NearHomeIsNotUnusualPlace()
    {
        var p = PatternOfLife.BuildAll(History("a", 10, 30, 0, 0).ToList(), CellCm)["a"];
        var b = PatternOfLife.Assess(p, P("a", 10, 1000, 0), new PolThresholds()); // 10 m away
        Assert.False(b.UnusualPlace);
    }

    [Fact]
    public void NoPositionSkipsPlaceCheck()
    {
        var p = PatternOfLife.BuildAll(History("a", 10, 30, 0, 0).ToList(), CellCm)["a"];
        var latest = new Observation(EntityKind.Player, "a", Day.AddHours(10), null);
        var b = PatternOfLife.Assess(p, latest, new PolThresholds());
        Assert.False(b.UnusualPlace);
        Assert.False(b.IsBreak); // known hour, no position → nothing to flag
    }

    [Fact]
    public void RareHourThresholdFlagsLowButNonzeroHours()
    {
        // 27 sightings at hour 10, 3 at hour 3 → hour 3 share = 0.1.
        var obs = History("a", 10, 27).Concat(History("a", 3, 3)).ToList();
        var p = PatternOfLife.BuildAll(obs, CellCm)["a"];
        // Default (share <= 0) does NOT flag hour 3 (it's been seen there).
        Assert.False(PatternOfLife.Assess(p, P("a", 3), new PolThresholds()).UnusualTime);
        // A 0.15 threshold flags it (0.1 <= 0.15).
        Assert.True(PatternOfLife.Assess(p, P("a", 3), new PolThresholds(RareHourMaxShare: 0.15)).UnusualTime);
    }

    [Fact]
    public void BothAxesCanBreakAtOnce()
    {
        var p = PatternOfLife.BuildAll(History("a", 10, 30, 0, 0).ToList(), CellCm)["a"];
        var b = PatternOfLife.Assess(p, P("a", 3, 1_000_000, 0), new PolThresholds());
        Assert.True(b.UnusualTime);
        Assert.True(b.UnusualPlace);
        Assert.True(b.IsBreak);
    }
}
