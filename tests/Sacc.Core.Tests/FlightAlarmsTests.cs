using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class FlightAlarmsTests
{
    [Fact]
    public void OnGround_NothingFires_EvenWhenSlowAndLow()
    {
        var a = FlightAlarms.Evaluate(aglM: 0, airspeedKmh: 0, airborne: false, terrainWarnAglM: 60, stallKmh: 65);
        Assert.False(a.Terrain);
        Assert.False(a.Stall);
    }

    [Fact]
    public void LowAgl_WhileAirborne_FiresTerrain()
    {
        var a = FlightAlarms.Evaluate(aglM: 40, airspeedKmh: 200, airborne: true, terrainWarnAglM: 60, stallKmh: 65);
        Assert.True(a.Terrain);
        Assert.False(a.Stall);
    }

    [Fact]
    public void SlowAirspeed_WhileAirborneAndHigh_FiresStall()
    {
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: 50, airborne: true, terrainWarnAglM: 60, stallKmh: 65);
        Assert.False(a.Terrain);
        Assert.True(a.Stall);
    }

    [Fact]
    public void Terrain_SuppressesStall_WhenBothWouldFire()
    {
        var a = FlightAlarms.Evaluate(aglM: 20, airspeedKmh: 30, airborne: true, terrainWarnAglM: 60, stallKmh: 65);
        Assert.True(a.Terrain);
        Assert.False(a.Stall);
    }

    [Fact]
    public void UnknownAgl_DoesNotFireTerrain()
    {
        var a = FlightAlarms.Evaluate(aglM: null, airspeedKmh: 200, airborne: true, terrainWarnAglM: 60, stallKmh: 65);
        Assert.False(a.Terrain);
    }

    [Fact]
    public void NegativeAgl_BelowSampledTerrain_FiresTerrain()
    {
        var a = FlightAlarms.Evaluate(aglM: -5, airspeedKmh: 200, airborne: true, terrainWarnAglM: 60, stallKmh: 65);
        Assert.True(a.Terrain);
    }
}
