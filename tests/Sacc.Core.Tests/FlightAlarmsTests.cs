using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class FlightAlarmsTests
{
    // ~1000 ft/min as a positive metres/second descent threshold, used by the non-sink cases (level flight → no sink).
    private const double SinkWarnMs = 5.08;
    // ~50 ft landing floor in metres; below it the landing inhibit silences everything.
    private const double LandFloorM = 15;
    // A cruising ground speed, comfortably above the "stopped" threshold, for cases that should stay airborne-warning.
    private const double Cruise = 200;

    [Fact]
    public void OnGround_NothingFires_EvenWhenSlowAndLow()
    {
        var a = FlightAlarms.Evaluate(aglM: 0, airspeedKmh: 0, groundSpeedKmh: 0, verticalSpeedMs: -20, airborne: false,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.False(a.Any);
    }

    [Fact]
    public void LowAgl_WhileAirborne_FiresAltitude()
    {
        var a = FlightAlarms.Evaluate(aglM: 40, airspeedKmh: Cruise, groundSpeedKmh: Cruise, verticalSpeedMs: 0, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.True(a.Altitude);
        Assert.False(a.SinkRate);
        Assert.False(a.Stall);
    }

    [Fact]
    public void SlowAirspeed_WhileAirborneAndHigh_FiresStall()
    {
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: 50, groundSpeedKmh: 45, verticalSpeedMs: 0, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.False(a.Altitude);
        Assert.False(a.SinkRate);
        Assert.True(a.Stall);
    }

    [Fact]
    public void LowAndSlow_FiresAltitudeAndStallTogether()
    {
        var a = FlightAlarms.Evaluate(aglM: 40, airspeedKmh: 30, groundSpeedKmh: 25, verticalSpeedMs: 0, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.True(a.Altitude);
        Assert.True(a.Stall);
        Assert.False(a.SinkRate);
    }

    [Fact]
    public void UnknownAgl_DoesNotFireAltitude()
    {
        var a = FlightAlarms.Evaluate(aglM: null, airspeedKmh: Cruise, groundSpeedKmh: Cruise, verticalSpeedMs: 0, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.False(a.Altitude);
    }

    [Fact]
    public void LowButClimbing_DoesNotFireAltitude()
    {
        var a = FlightAlarms.Evaluate(aglM: 40, airspeedKmh: Cruise, groundSpeedKmh: Cruise, verticalSpeedMs: 5, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.False(a.Altitude);
    }

    [Fact]
    public void LowAndClimbingButSlow_StillFiresStall_NotAltitude()
    {
        var a = FlightAlarms.Evaluate(aglM: 40, airspeedKmh: 50, groundSpeedKmh: 45, verticalSpeedMs: 5, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.False(a.Altitude);
        Assert.True(a.Stall);
    }

    [Fact]
    public void LowAndLevel_StillFiresAltitude()
    {
        var a = FlightAlarms.Evaluate(aglM: 40, airspeedKmh: Cruise, groundSpeedKmh: Cruise, verticalSpeedMs: 0.2, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.True(a.Altitude);
    }

    [Fact]
    public void FastDescent_WhileAirborne_FiresSinkRate()
    {
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: Cruise, groundSpeedKmh: Cruise, verticalSpeedMs: -10, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.False(a.Altitude);
        Assert.True(a.SinkRate);
        Assert.False(a.Stall);
    }

    [Fact]
    public void GentleDescent_WithinLimit_DoesNotFireSinkRate()
    {
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: Cruise, groundSpeedKmh: Cruise, verticalSpeedMs: -3, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.False(a.SinkRate);
    }

    [Fact]
    public void Climb_NeverFiresSinkRate()
    {
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: Cruise, groundSpeedKmh: Cruise, verticalSpeedMs: +15, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.False(a.SinkRate);
    }

    [Fact]
    public void LowAndDescendingFast_FiresAltitudeAndSinkRateTogether()
    {
        var a = FlightAlarms.Evaluate(aglM: 40, airspeedKmh: Cruise, groundSpeedKmh: Cruise, verticalSpeedMs: -12, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.True(a.Altitude);
        Assert.True(a.SinkRate);
    }

    [Fact]
    public void SlowAndDescendingFast_FiresSinkRateAndStallTogether()
    {
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: 50, groundSpeedKmh: 45, verticalSpeedMs: -12, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.True(a.SinkRate);
        Assert.True(a.Stall);
        Assert.False(a.Altitude);
    }

    [Fact]
    public void LowSlowAndDescendingFast_FiresAllThree()
    {
        var a = FlightAlarms.Evaluate(aglM: 40, airspeedKmh: 50, groundSpeedKmh: 45, verticalSpeedMs: -12, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.True(a.Altitude);
        Assert.True(a.SinkRate);
        Assert.True(a.Stall);
    }

    [Fact]
    public void ZeroSinkThreshold_DisablesSinkRate()
    {
        var a = FlightAlarms.Evaluate(aglM: 300, airspeedKmh: Cruise, groundSpeedKmh: Cruise, verticalSpeedMs: -20, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: 0, landingInhibitAglM: LandFloorM);
        Assert.False(a.SinkRate);
    }

    [Fact]
    public void Stopped_SilencesEverything_ProbablyLanding()
    {
        // Hovering/parked (ground speed at the stopped threshold) low and descending: landing inhibit → silence.
        var a = FlightAlarms.Evaluate(aglM: 100, airspeedKmh: 3, groundSpeedKmh: 3, verticalSpeedMs: -12, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.False(a.Any);
    }

    [Fact]
    public void BelowLandingFloor_SilencesEverything_ProbablyLanding()
    {
        // Below the 50 ft floor, moving and slow and sinking: still silenced — you're touching down.
        var a = FlightAlarms.Evaluate(aglM: 10, airspeedKmh: 30, groundSpeedKmh: Cruise, verticalSpeedMs: -12, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.False(a.Any);
    }

    [Fact]
    public void AboveLandingFloor_StillWarns()
    {
        // Just above the floor, low and slow and sinking → all three still fire.
        var a = FlightAlarms.Evaluate(aglM: 40, airspeedKmh: 50, groundSpeedKmh: 45, verticalSpeedMs: -12, airborne: true,
                                      terrainWarnAglM: 60, stallKmh: 90, sinkRateWarnMs: SinkWarnMs, landingInhibitAglM: LandFloorM);
        Assert.True(a.Any);
    }
}
