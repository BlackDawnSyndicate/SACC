using Sacc.Core;
using Sacc.Core.Model;
using Xunit;

namespace Sacc.Core.Tests;

public class FlightDynamicsTests
{
    [Fact]
    public void LevelFlight_GroundAndAirspeedMatch_NoClimb()
    {
        // 100 m due +Y in 2 s = 50 m/s = 180 km/h, level.
        var d = FlightDynamics.From(new Vec3(0, 0, 1000), 0, new Vec3(0, 10000, 1000), 2);
        Assert.True(d.Valid);
        Assert.Equal(180, d.GroundSpeedKmh, 3);
        Assert.Equal(180, d.AirspeedKmh, 3);
        Assert.Equal(0, d.VerticalSpeedMs, 6);
        Assert.Equal(0, d.FlightPathAngleDeg, 6);
    }

    [Fact]
    public void Climb_AirspeedExceedsGroundSpeed_PositiveFlightPath()
    {
        // Equal horizontal (+Y) and vertical (+Z) travel over 1 s: 45° climb; airspeed = ground * sqrt(2).
        var d = FlightDynamics.From(new Vec3(0, 0, 0), 0, new Vec3(0, 10000, 10000), 1);
        Assert.True(d.Valid);
        Assert.Equal(360, d.GroundSpeedKmh, 3);                 // 100 m/s horizontal
        Assert.Equal(360 * System.Math.Sqrt(2), d.AirspeedKmh, 2);
        Assert.Equal(100, d.VerticalSpeedMs, 3);
        Assert.Equal(45, d.FlightPathAngleDeg, 3);
    }

    [Fact]
    public void Descent_GivesNegativeVerticalSpeedAndFlightPath()
    {
        var d = FlightDynamics.From(new Vec3(0, 0, 10000), 0, new Vec3(0, 10000, 0), 1);
        Assert.True(d.Valid);
        Assert.True(d.VerticalSpeedMs < 0);
        Assert.Equal(-45, d.FlightPathAngleDeg, 3);
    }

    [Fact]
    public void Course_IsClockwiseFromPositiveY()
    {
        var north = FlightDynamics.From(new Vec3(0, 0, 0), 0, new Vec3(0, 100, 0), 1);
        Assert.Equal(0, north.CourseDeg, 3);
        var east = FlightDynamics.From(new Vec3(0, 0, 0), 0, new Vec3(100, 0, 0), 1);
        Assert.Equal(90, east.CourseDeg, 3);
    }

    [Fact]
    public void DtTooSmall_OrTooLarge_IsInvalid()
    {
        Assert.False(FlightDynamics.From(new Vec3(0, 0, 0), 0, new Vec3(0, 100, 0), 0.05).Valid);
        Assert.False(FlightDynamics.From(new Vec3(0, 0, 0), 0, new Vec3(0, 100, 0), 20).Valid);
    }
}
