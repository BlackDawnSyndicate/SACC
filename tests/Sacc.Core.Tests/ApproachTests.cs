using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class TerrainPredictionTests
{
    private static double? Flat(double h) => h;

    [Fact]
    public void LevelFlightHighAboveFlatGround_DoesNotWarn()
    {
        var r = TerrainPrediction.Evaluate((_, _) => Flat(100), 0, 0, altM: 300, vxMs: 50, vyMs: 0, vzMs: 0);
        Assert.False(r.Warn);
        Assert.True(double.IsPositiveInfinity(r.TimeToImpactS));
    }

    [Fact]
    public void DescendingTowardRisingGround_WarnsBeforeImpact()
    {
        // 120 m up, ground rises 10 m per metre ahead → reaches clearance quickly while descending.
        Func<double, double, double?> ground = (x, _) => 100 + Math.Max(0, x) * 0.1;
        var r = TerrainPrediction.Evaluate(ground, 0, 0, altM: 130, vxMs: 50, vyMs: 0, vzMs: -5);
        Assert.True(r.Warn);
        Assert.InRange(r.TimeToImpactS, 0, TerrainPrediction.LookaheadS);
    }

    [Fact]
    public void ClimbingOverRisingGround_DoesNotWarn()
    {
        Func<double, double, double?> ground = (x, _) => 100 + Math.Max(0, x) * 0.05;
        var r = TerrainPrediction.Evaluate(ground, 0, 0, altM: 150, vxMs: 40, vyMs: 0, vzMs: 8);
        Assert.False(r.Warn);
    }

    [Fact]
    public void UnknownGround_IsSilent()
    {
        var r = TerrainPrediction.Evaluate((_, _) => null, 0, 0, altM: 5, vxMs: 0, vyMs: 0, vzMs: -10);
        Assert.False(r.Warn);
    }

    [Fact]
    public void NoGridAtAll_IsSilent()
    {
        var r = TerrainPrediction.Evaluate(null!, 0, 0, altM: 5, vxMs: 0, vyMs: 0, vzMs: -10);
        Assert.False(r.Warn);
    }

    [Fact]
    public void ClearanceMarginIsRespected()
    {
        // Flat ground, aircraft 40 m up, descending slowly: stays above the 30 m clearance for the look-ahead.
        var r = TerrainPrediction.Evaluate((_, _) => 0, 0, 0, altM: 40, vxMs: 0, vyMs: 0, vzMs: -0.5);
        Assert.False(r.Warn);
        // Same aircraft at 25 m is already inside the margin.
        var r2 = TerrainPrediction.Evaluate((_, _) => 0, 0, 0, altM: 25, vxMs: 0, vyMs: 0, vzMs: 0);
        Assert.True(r2.Warn);
        Assert.Equal(0, r2.TimeToImpactS);
    }
}

public class GlideslopeTests
{
    // Touchdown at the origin, ground 50 m, approaching from the south (course 0° = north/+Y).
    private const double TdX = 0, TdY = 0, TdElev = 50;

    [Fact]
    public void TargetHeightFollowsThreeDegreePath()
    {
        // 1000 m out at 3° is about 52.4 m above touchdown.
        var target = Glideslope.TargetAltM(TdElev, 1000, 3.0);
        Assert.InRange(target - TdElev, 52.3, 52.5);
    }

    [Fact]
    public void OnPath_ReportsOnSlope()
    {
        var target = Glideslope.TargetAltM(TdElev, 1000, 3.0);
        // Aircraft 1000 m upstream (south, along -Y for course 0), exactly on the path.
        var r = Glideslope.Evaluate(0, -1000, target, TdX, TdY, TdElev, approachCourseDeg: 0);
        Assert.Equal(GlideState.OnSlope, r.State);
        Assert.InRange(r.DeviationM, -0.001, 0.001);
        Assert.InRange(r.AlongM, 999.9, 1000.1);
    }

    [Fact]
    public void AboveOrBelowPath_ReportsHighOrLow()
    {
        var target = Glideslope.TargetAltM(TdElev, 1000, 3.0);
        Assert.Equal(GlideState.High, Glideslope.Evaluate(0, -1000, target + 40, TdX, TdY, TdElev, 0).State);
        Assert.Equal(GlideState.Low, Glideslope.Evaluate(0, -1000, target - 40, TdX, TdY, TdElev, 0).State);
    }

    [Fact]
    public void PastTouchdown_ReportsNone()
    {
        var r = Glideslope.Evaluate(0, 200, 50, TdX, TdY, TdElev, approachCourseDeg: 0);
        Assert.Equal(GlideState.None, r.State);
    }

    [Fact]
    public void DeviationWithinToleranceIsOnSlope()
    {
        var target = Glideslope.TargetAltM(TdElev, 500, 3.0);
        var r = Glideslope.Evaluate(0, -500, target + Glideslope.ToleranceM - 1, TdX, TdY, TdElev, 0);
        Assert.Equal(GlideState.OnSlope, r.State);
    }
}

public class CenterlineTests
{
    [Fact]
    public void OnCentreline_HasZeroCrossTrack()
    {
        Assert.InRange(Centreline.CrossTrackM(0, -800, 0, 0, approachCourseDeg: 0), -1e-9, 1e-9);
    }

    [Fact]
    public void RightOfCentreline_IsPositive_AndInterceptTurnsLeft()
    {
        // Heading north toward touchdown at the origin; aircraft 200 m east (right of the line).
        var xt = Centreline.CrossTrackM(200, -800, 0, 0, approachCourseDeg: 0);
        Assert.True(xt > 0);
        var course = Centreline.InterceptCourseDeg(xt, approachCourseDeg: 0);
        // Turning left from north means a course west of north: between 270° and 360°.
        Assert.True(course > 270 && course < 360);
    }

    [Fact]
    public void LeftOfCentreline_InterceptTurnsRight()
    {
        var xt = Centreline.CrossTrackM(-200, -800, 0, 0, approachCourseDeg: 0);
        Assert.True(xt < 0);
        var course = Centreline.InterceptCourseDeg(xt, approachCourseDeg: 0);
        Assert.True(course > 0 && course < 90);
    }

    [Fact]
    public void InterceptAngleIsCappedAtMaximum()
    {
        var course = Centreline.InterceptCourseDeg(10_000, approachCourseDeg: 0);
        Assert.InRange(course, 360 - Centreline.MaxInterceptDeg - 1e-9, 360 - Centreline.MaxInterceptDeg + 1e-9);
    }

    [Fact]
    public void AlignedOnLine_InterceptIsApproachCourse()
    {
        Assert.Equal(90, Centreline.InterceptCourseDeg(0, approachCourseDeg: 90), 6);
    }

    [Fact]
    public void TurnCue_UsesStandardRate()
    {
        // 90° turn at 3°/s is 30 s; at 50 m/s that is 1500 m.
        var (turn, time, dist) = Centreline.TurnCue(0, 90, groundSpeedMs: 50);
        Assert.Equal(90, turn, 6);
        Assert.Equal(30, time, 6);
        Assert.Equal(1500, dist, 6);
    }

    [Fact]
    public void TurnCue_TakesShortWayAcrossNorth()
    {
        var (turn, _, _) = Centreline.TurnCue(350, 10, groundSpeedMs: 0);
        Assert.Equal(20, turn, 6);
    }

    [Fact]
    public void TurnCue_StationaryHasNoTurnDistance()
    {
        var (_, time, dist) = Centreline.TurnCue(0, 90, groundSpeedMs: 0);
        Assert.Equal(30, time, 6);
        Assert.Equal(0, dist);
    }
}
