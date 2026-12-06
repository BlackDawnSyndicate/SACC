using Sacc.Core.Intel;

namespace Sacc.Core.Tests;

public class AgeFadeTests
{
    private static readonly AgeFade Fade = new(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(60), 0.25);

    [Fact]
    public void FreshAgeIsFullOpacity()
    {
        Assert.Equal(1.0, Fade.OpacityFor(TimeSpan.Zero));
        Assert.Equal(1.0, Fade.OpacityFor(TimeSpan.FromMinutes(5)));   // exactly at the Fresh boundary
        Assert.Equal(1.0, Fade.OpacityFor(TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void NegativeAgeCountsAsFresh()
    {
        Assert.Equal(1.0, Fade.OpacityFor(TimeSpan.FromMinutes(-10)));
    }

    [Fact]
    public void AtAndBeyondStaleSitsAtFloor()
    {
        Assert.Equal(0.25, Fade.OpacityFor(TimeSpan.FromMinutes(60)));
        Assert.Equal(0.25, Fade.OpacityFor(TimeSpan.FromMinutes(120)));
        Assert.Equal(0.25, Fade.OpacityFor(TimeSpan.FromDays(7)));
    }

    [Fact]
    public void FadesLinearlyAcrossTheWindow()
    {
        // Halfway between Fresh (5m) and Stale (60m) is 32.5m → opacity halfway between 1 and 0.25 = 0.625.
        Assert.Equal(0.625, Fade.OpacityFor(TimeSpan.FromMinutes(32.5)), 6);
        // A quarter of the way: 5 + 0.25*55 = 18.75m → 1 - 0.25*(0.75) = 0.8125.
        Assert.Equal(0.8125, Fade.OpacityFor(TimeSpan.FromMinutes(18.75)), 6);
    }

    [Fact]
    public void OpacityNeverLeavesFloorToOne()
    {
        for (var m = 0; m <= 180; m += 3)
        {
            var op = Fade.OpacityFor(TimeSpan.FromMinutes(m));
            Assert.InRange(op, 0.25, 1.0);
        }
    }

    [Fact]
    public void OpacityIsMonotonicNonIncreasing()
    {
        var prev = 1.1;
        for (var m = 0; m <= 180; m += 1)
        {
            var op = Fade.OpacityFor(TimeSpan.FromMinutes(m));
            Assert.True(op <= prev + 1e-9, $"opacity rose at {m}m: {op} > {prev}");
            prev = op;
        }
    }

    [Fact]
    public void FloorIsClampedIntoRange()
    {
        var over = new AgeFade(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(60), 1.5);
        Assert.Equal(1.0, over.OpacityFor(TimeSpan.FromHours(10)));   // clamped to 1
        var under = new AgeFade(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(60), -0.5);
        Assert.Equal(0.0, under.OpacityFor(TimeSpan.FromHours(10)));  // clamped to 0
    }

    [Fact]
    public void ZeroFadeSpanIsAHardStep()
    {
        var step = new AgeFade(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), 0.3);
        Assert.Equal(1.0, step.OpacityFor(TimeSpan.FromMinutes(5)));    // at/under Fresh
        Assert.Equal(0.3, step.OpacityFor(TimeSpan.FromMinutes(5.001)));// just past → floor
        // Stale earlier than Fresh must not throw or go out of range: at/under Fresh is still full,
        // at/over Stale is still the floor (the degenerate middle resolves to full via the Fresh check).
        var inverted = new AgeFade(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(5), 0.3);
        Assert.Equal(1.0, inverted.OpacityFor(TimeSpan.FromMinutes(3)));    // under Fresh
        Assert.Equal(0.3, inverted.OpacityFor(TimeSpan.FromMinutes(12)));   // over both bounds
    }

    [Fact]
    public void OpacityAtUsesNowMinusSeen()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var seen = now - TimeSpan.FromMinutes(32.5);
        Assert.Equal(0.625, Fade.OpacityAt(seen, now), 6);
    }

    [Fact]
    public void BucketIsZeroWhenFreshAndMaxWhenStale()
    {
        Assert.Equal(0, Fade.Bucket(TimeSpan.Zero, 6));
        Assert.Equal(0, Fade.Bucket(TimeSpan.FromMinutes(5), 6));
        Assert.Equal(5, Fade.Bucket(TimeSpan.FromMinutes(60), 6));
        Assert.Equal(5, Fade.Bucket(TimeSpan.FromHours(5), 6));
    }

    [Fact]
    public void BucketIsMonotonicNonDecreasing()
    {
        var prev = -1;
        for (var m = 0; m <= 90; m += 1)
        {
            var b = Fade.Bucket(TimeSpan.FromMinutes(m), 6);
            Assert.InRange(b, 0, 5);
            Assert.True(b >= prev, $"bucket fell at {m}m: {b} < {prev}");
            prev = b;
        }
    }

    [Fact]
    public void BucketDegeneratesToZeroForTrivialInputs()
    {
        Assert.Equal(0, Fade.Bucket(TimeSpan.FromHours(10), 1));   // one step
        Assert.Equal(0, Fade.Bucket(TimeSpan.FromHours(10), 0));   // no steps
        var noFade = new AgeFade(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(60), 1.0);
        Assert.Equal(0, noFade.Bucket(TimeSpan.FromHours(10), 6)); // floor == 1, never fades
    }
}
