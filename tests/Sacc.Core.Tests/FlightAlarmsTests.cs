using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class FlightAlarmsTests
{
    // ~1000 ft/min as a positive metres/second descent threshold, used by the non-sink cases (level flight → no sink).
    private const double SinkWarnMs = 5.08;

    [Fact]
    public void OnGround_NothingFires_EvenWhenSlowAndLow()
    {
        var a = FlightAlarms.Evaluate(aglM: 0, airspeedKmh: 0, verticalSpeedMs: -20, airborne: false,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.False(a.Terrain);
        Assert.False(a.SinkRate);
        Assert.False(a.Stall);
    }

    [Fact]
    public void LowAgl_WhileAirborne_FiresTerrain()
    {
        var a = FlightAlarms.Evaluate(aglM: 40, airspeedKmh: 200, verticalSpeedMs: 0, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.True(a.Terrain);
        Assert.False(a.Stall);
    }

    [Fact]
    public void SlowAirspeed_WhileAirborneAndHigh_FiresStall()
    {
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: 50, verticalSpeedMs: 0, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.False(a.Terrain);
        Assert.False(a.SinkRate);
        Assert.True(a.Stall);
    }

    [Fact]
    public void LowAndSlow_FiresTerrainAndStallTogether()
    {
        var a = FlightAlarms.Evaluate(aglM: 20, airspeedKmh: 30, verticalSpeedMs: 0, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.True(a.Terrain);
        Assert.True(a.Stall);
        Assert.False(a.SinkRate);
    }

    [Fact]
    public void UnknownAgl_DoesNotFireTerrain()
    {
        var a = FlightAlarms.Evaluate(aglM: null, airspeedKmh: 200, verticalSpeedMs: 0, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.False(a.Terrain);
    }

    [Fact]
    public void NegativeAgl_BelowSampledTerrain_FiresTerrain()
    {
        var a = FlightAlarms.Evaluate(aglM: -5, airspeedKmh: 200, verticalSpeedMs: 0, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.True(a.Terrain);
    }

    [Fact]
    public void LowButClimbing_DoesNotFireTerrain()
    {
        // Below the terrain floor but climbing at 5 m/s — the terrain "pull up" is inhibited.
        var a = FlightAlarms.Evaluate(aglM: 20, airspeedKmh: 200, verticalSpeedMs: 5, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.False(a.Terrain);
    }

    [Fact]
    public void LowAndClimbingButSlow_StillFiresStall_NotTerrain()
    {
        // Stall is independent of climb state, so it still sounds; terrain stays inhibited while climbing.
        var a = FlightAlarms.Evaluate(aglM: 20, airspeedKmh: 50, verticalSpeedMs: 5, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.False(a.Terrain);
        Assert.True(a.Stall);
    }

    [Fact]
    public void LowAndLevel_StillFiresTerrain()
    {
        // A gentle climb under the inhibit threshold (here level) does not inhibit terrain.
        var a = FlightAlarms.Evaluate(aglM: 20, airspeedKmh: 200, verticalSpeedMs: 0.2, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.True(a.Terrain);
    }

    [Fact]
    public void FastDescent_WhileAirborne_FiresSinkRate()
    {
        // Descending at 10 m/s (~1,969 ft/min), well past the ~1,000 ft/min threshold, with AGL safe and airspeed fine.
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: 200, verticalSpeedMs: -10, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.False(a.Terrain);
        Assert.True(a.SinkRate);
        Assert.False(a.Stall);
    }

    [Fact]
    public void GentleDescent_WithinLimit_DoesNotFireSinkRate()
    {
        // Descending at 3 m/s (~591 ft/min), inside the threshold.
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: 200, verticalSpeedMs: -3, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.False(a.SinkRate);
    }

    [Fact]
    public void Climb_NeverFiresSinkRate()
    {
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: 200, verticalSpeedMs: +15, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.False(a.SinkRate);
    }

    [Fact]
    public void LowAndDescendingFast_FiresTerrainAndSinkRateTogether()
    {
        var a = FlightAlarms.Evaluate(aglM: 20, airspeedKmh: 200, verticalSpeedMs: -12, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.True(a.Terrain);
        Assert.True(a.SinkRate);
    }

    [Fact]
    public void SlowAndDescendingFast_FiresSinkRateAndStallTogether()
    {
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: 50, verticalSpeedMs: -12, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.True(a.SinkRate);
        Assert.True(a.Stall);
        Assert.False(a.Terrain);
    }

    [Fact]
    public void LowSlowAndDescendingFast_FiresAllThree()
    {
        var a = FlightAlarms.Evaluate(aglM: 20, airspeedKmh: 50, verticalSpeedMs: -12, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs);
        Assert.True(a.Terrain);
        Assert.True(a.SinkRate);
        Assert.True(a.Stall);
    }

    [Fact]
    public void ZeroSinkThreshold_DisablesSinkRate()
    {
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: 200, verticalSpeedMs: -20, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: 0);
        Assert.False(a.SinkRate);
    }
}
