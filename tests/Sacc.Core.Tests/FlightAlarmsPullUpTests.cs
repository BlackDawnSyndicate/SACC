using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class FlightAlarmsPullUpTests
{
    // Truth table for the rule: PullUp = !Stall && (Terrain || (Altitude && SinkRate)).
    // Terrain alone triggers it, as does any two-hazard pair (every pair with terrain is covered by terrain alone,
    // leaving altitude+sink rate as the only extra pair to spell out).

    [Fact]
    public void Terrain_alone_is_pull_up()
        => Assert.True(FlightAlarms.Make(altitude: false, terrain: true, sinkRate: false, stall: false).PullUp);

    [Fact]
    public void Altitude_and_sink_rate_is_pull_up()
        => Assert.True(FlightAlarms.Make(altitude: true, terrain: false, sinkRate: true, stall: false).PullUp);

    [Fact]
    public void Terrain_and_sink_rate_is_pull_up()
        => Assert.True(FlightAlarms.Make(altitude: false, terrain: true, sinkRate: true, stall: false).PullUp);

    [Fact]
    public void Terrain_and_altitude_is_pull_up()
        => Assert.True(FlightAlarms.Make(altitude: true, terrain: true, sinkRate: false, stall: false).PullUp);

    [Fact]
    public void All_three_is_pull_up()
        => Assert.True(FlightAlarms.Make(altitude: true, terrain: true, sinkRate: true, stall: false).PullUp);

    // Altitude or sink rate on its own (no terrain, no pair) is an advisory, not a pull-up.
    [Theory]
    [InlineData(true, false, false)]   // altitude alone
    [InlineData(false, false, true)]   // sink rate alone
    [InlineData(false, false, false)]  // nothing active
    public void A_lone_altitude_or_sink_rate_is_not_pull_up(bool altitude, bool terrain, bool sinkRate)
        => Assert.False(FlightAlarms.Make(altitude, terrain, sinkRate, stall: false).PullUp);

    [Theory]
    [InlineData(false, true, false)]   // terrain while stalled
    [InlineData(true, false, true)]    // altitude + sink while stalled
    [InlineData(true, true, true)]     // everything at once while stalled
    public void A_stall_suppresses_pull_up(bool altitude, bool terrain, bool sinkRate)
        => Assert.False(FlightAlarms.Make(altitude, terrain, sinkRate, stall: true).PullUp);

    [Fact]
    public void WithTerrain_recomputes_pull_up()
    {
        // Altitude + sink rate is already a pull-up; a merged terrain warning keeps it one.
        var sinkAndAlt = FlightAlarms.Make(altitude: true, terrain: false, sinkRate: true, stall: false);
        Assert.True(sinkAndAlt.PullUp);
        Assert.True(sinkAndAlt.WithTerrain(true).PullUp);

        // Terrain merged into an otherwise-quiet state is a pull-up on its own.
        Assert.True(FlightAlarms.Make(altitude: false, terrain: false, sinkRate: false, stall: false).WithTerrain(true).PullUp);

        // A stall still suppresses it even with a merged terrain warning.
        Assert.False(FlightAlarms.Make(altitude: false, terrain: false, sinkRate: false, stall: true).WithTerrain(true).PullUp);
    }
}
