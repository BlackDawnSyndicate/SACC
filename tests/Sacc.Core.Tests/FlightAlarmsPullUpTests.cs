using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class FlightAlarmsPullUpTests
{
    // Truth table for the rule: PullUp = !Stall && any two of { Altitude, Terrain, SinkRate }.
    // i.e. (Terrain && SinkRate) || (Altitude && SinkRate) || (Terrain && Altitude).

    [Fact]
    public void Terrain_and_sink_rate_is_pull_up()
        => Assert.True(FlightAlarms.Make(altitude: false, terrain: true, sinkRate: true, stall: false).PullUp);

    [Fact]
    public void Altitude_and_sink_rate_is_pull_up()
        => Assert.True(FlightAlarms.Make(altitude: true, terrain: false, sinkRate: true, stall: false).PullUp);

    [Fact]
    public void Terrain_and_altitude_is_pull_up()
        => Assert.True(FlightAlarms.Make(altitude: true, terrain: true, sinkRate: false, stall: false).PullUp);

    [Fact]
    public void All_three_is_pull_up()
        => Assert.True(FlightAlarms.Make(altitude: true, terrain: true, sinkRate: true, stall: false).PullUp);

    // A single hazard on its own is an advisory, not a pull-up — including terrain alone (which used to trigger it).
    [Theory]
    [InlineData(false, true, false)]   // terrain alone
    [InlineData(true, false, false)]   // altitude alone
    [InlineData(false, false, true)]   // sink rate alone
    [InlineData(false, false, false)]  // nothing active
    public void A_single_hazard_is_not_pull_up(bool altitude, bool terrain, bool sinkRate)
        => Assert.False(FlightAlarms.Make(altitude, terrain, sinkRate, stall: false).PullUp);

    [Theory]
    [InlineData(false, true, true)]    // terrain + sink while stalled
    [InlineData(true, false, true)]    // altitude + sink while stalled
    [InlineData(true, true, false)]    // terrain + altitude while stalled
    [InlineData(true, true, true)]     // everything at once while stalled
    public void A_stall_suppresses_pull_up(bool altitude, bool terrain, bool sinkRate)
        => Assert.False(FlightAlarms.Make(altitude, terrain, sinkRate, stall: true).PullUp);

    [Fact]
    public void WithTerrain_recomputes_pull_up()
    {
        // Altitude alone is not a pull-up; merging in a terrain warning makes it a pair, so it becomes one.
        var altOnly = FlightAlarms.Make(altitude: true, terrain: false, sinkRate: false, stall: false);
        Assert.False(altOnly.PullUp);
        Assert.True(altOnly.WithTerrain(true).PullUp);

        // Terrain merged into an otherwise-quiet state is a single hazard: still not a pull-up.
        Assert.False(FlightAlarms.Make(altitude: false, terrain: false, sinkRate: false, stall: false).WithTerrain(true).PullUp);

        // Sink rate + a merged terrain warning is a pair.
        var sinkOnly = FlightAlarms.Make(altitude: false, terrain: false, sinkRate: true, stall: false);
        Assert.True(sinkOnly.WithTerrain(true).PullUp);

        // A stall still suppresses it even with a pair.
        Assert.False(FlightAlarms.Make(altitude: true, terrain: false, sinkRate: true, stall: true).WithTerrain(true).PullUp);
    }
}
