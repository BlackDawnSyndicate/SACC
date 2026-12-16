using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class FlightAlarmsPullUpTests
{
    // Truth table for the rule: PullUp = !Stall && (Terrain || (SinkRate && Altitude)).

    [Fact]
    public void Terrain_alone_is_pull_up()
        => Assert.True(FlightAlarms.Make(altitude: false, terrain: true, sinkRate: false, stall: false).PullUp);

    [Fact]
    public void Sink_rate_with_altitude_is_pull_up()
        => Assert.True(FlightAlarms.Make(altitude: true, terrain: false, sinkRate: true, stall: false).PullUp);

    [Fact]
    public void Sink_rate_alone_is_not_pull_up()
        => Assert.False(FlightAlarms.Make(altitude: false, terrain: false, sinkRate: true, stall: false).PullUp);

    [Fact]
    public void Altitude_alone_is_not_pull_up()
        => Assert.False(FlightAlarms.Make(altitude: true, terrain: false, sinkRate: false, stall: false).PullUp);

    [Theory]
    [InlineData(true, false, false)]   // terrain while stalled
    [InlineData(false, true, true)]    // sink + altitude while stalled
    [InlineData(true, true, true)]     // everything at once
    public void A_stall_suppresses_pull_up(bool altitude, bool terrain, bool sinkRate)
        => Assert.False(FlightAlarms.Make(altitude, terrain, sinkRate, stall: true).PullUp);

    [Fact]
    public void Nothing_active_is_not_pull_up()
        => Assert.False(FlightAlarms.Make(false, false, false, false).PullUp);

    [Fact]
    public void WithTerrain_recomputes_pull_up()
    {
        var sinkAndAlt = FlightAlarms.Make(altitude: true, terrain: false, sinkRate: true, stall: false);
        Assert.True(sinkAndAlt.PullUp);
        Assert.True(sinkAndAlt.WithTerrain(true).PullUp);
        Assert.True(FlightAlarms.Make(altitude: false, terrain: false, sinkRate: false, stall: false).WithTerrain(true).PullUp);
        Assert.False(FlightAlarms.Make(altitude: false, terrain: false, sinkRate: false, stall: true).WithTerrain(true).PullUp);
    }
}
