using Sacc.Core.Intel;
using Sacc.Core.Model;

namespace Sacc.Core.Tests;

public class TimelineTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Timeline Ten = new(T0, T0.AddMinutes(10));

    private static Observation Obs(DateTime t) =>
        new(EntityKind.Player, "p", t, new Vec3(0, 0, 0));

    [Fact]
    public void SpanIsLastMinusFirst()
    {
        Assert.Equal(TimeSpan.FromMinutes(10), Ten.Span);
        Assert.False(Ten.IsEmpty);
    }

    [Fact]
    public void ClampPinsOutsideInside()
    {
        Assert.Equal(T0, Ten.Clamp(T0.AddMinutes(-5)));
        Assert.Equal(T0.AddMinutes(10), Ten.Clamp(T0.AddMinutes(99)));
        Assert.Equal(T0.AddMinutes(4), Ten.Clamp(T0.AddMinutes(4)));
    }

    [Fact]
    public void FractionOfSpansZeroToOne()
    {
        Assert.Equal(0.0, Ten.FractionOf(T0));
        Assert.Equal(1.0, Ten.FractionOf(T0.AddMinutes(10)));
        Assert.Equal(0.5, Ten.FractionOf(T0.AddMinutes(5)), 6);
        Assert.Equal(0.0, Ten.FractionOf(T0.AddMinutes(-3)));   // before First
        Assert.Equal(1.0, Ten.FractionOf(T0.AddMinutes(20)));   // after Last
    }

    [Fact]
    public void AtFractionMapsBack()
    {
        Assert.Equal(T0, Ten.AtFraction(0));
        Assert.Equal(T0.AddMinutes(10), Ten.AtFraction(1));
        Assert.Equal(T0.AddMinutes(5), Ten.AtFraction(0.5));
        Assert.Equal(T0, Ten.AtFraction(-1));         // clamped
        Assert.Equal(T0.AddMinutes(10), Ten.AtFraction(2));   // clamped
    }

    [Fact]
    public void FractionAndTimeRoundTrip()
    {
        var mid = T0.AddMinutes(3.7);
        Assert.Equal(mid, Ten.AtFraction(Ten.FractionOf(mid)));
    }

    [Fact]
    public void EmptyTimelineIsSafe()
    {
        var empty = default(Timeline);
        Assert.True(empty.IsEmpty);
        Assert.Equal(TimeSpan.Zero, empty.Span);
        Assert.Equal(1.0, empty.FractionOf(DateTime.UtcNow));
        Assert.Equal(empty.First, empty.AtFraction(0.5));   // every fraction → First, no div-by-zero
    }

    [Fact]
    public void SingleInstantSpanIsEmpty()
    {
        var instant = new Timeline(T0, T0);
        Assert.True(instant.IsEmpty);
        Assert.Equal(1.0, instant.FractionOf(T0));
        Assert.Equal(T0, instant.AtFraction(0.5));
    }

    [Fact]
    public void OfEmptyIsEmpty()
    {
        Assert.True(Timeline.Of(Array.Empty<Observation>()).IsEmpty);
    }

    [Fact]
    public void OfSingleObservationIsEmptySpan()
    {
        var tl = Timeline.Of(new[] { Obs(T0) });
        Assert.True(tl.IsEmpty);   // one instant — nothing to scrub
        Assert.Equal(T0, tl.First);
        Assert.Equal(T0, tl.Last);
    }

    [Fact]
    public void OfManyFindsFirstAndLastRegardlessOfOrder()
    {
        var tl = Timeline.Of(new[]
        {
            Obs(T0.AddMinutes(3)),
            Obs(T0),
            Obs(T0.AddMinutes(10)),
            Obs(T0.AddMinutes(7)),
        });
        Assert.Equal(T0, tl.First);
        Assert.Equal(T0.AddMinutes(10), tl.Last);
        Assert.Equal(TimeSpan.FromMinutes(10), tl.Span);
    }
}
