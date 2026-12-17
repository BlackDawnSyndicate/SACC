using System;
using Sacc.Core.Intel;
using Xunit;

namespace Sacc.Core.Tests;

public class LineOfSightTests
{
    private const double Step = 100;

    // Flat ground at sea level.
    private static readonly Func<double, double, double?> Flat = (_, _) => 0.0;

    private static LosOutcome Look(Func<double, double, double?> ground, double obsH, double tgtH,
        double tgtX = 1000, double maxRange = 0, double earthR = 0) =>
        LineOfSight.Compute(0, 0, obsH, tgtX, 0, tgtH, ground, Step, maxRange, earthR);

    [Fact]
    public void FlatGroundIsVisible()
    {
        var r = Look(Flat, 180, 180);
        Assert.Equal(LosStatus.Visible, r.Status);
        Assert.Equal(1000, r.RangeCm, 0.1);
        Assert.Null(r.Obstruction);
    }

    [Fact]
    public void SamePointIsVisible()
    {
        var r = LineOfSight.Compute(500, 500, 180, 500, 500, 180, Flat, Step);
        Assert.Equal(LosStatus.Visible, r.Status);
        Assert.Equal(0, r.RangeCm);
    }

    [Fact]
    public void HillBlocksTheView()
    {
        // A tall spike between observer and target.
        Func<double, double, double?> hill = (x, _) => x is > 400 and < 600 ? 10000.0 : 0.0;
        var r = Look(hill, 180, 180);
        Assert.Equal(LosStatus.Blocked, r.Status);
        Assert.NotNull(r.Obstruction);
        Assert.InRange(r.Obstruction!.Value.X, 400, 600);
    }

    [Fact]
    public void EyeHeightCanClearARidge()
    {
        // A 250 cm ridge at the midpoint over otherwise flat ground.
        Func<double, double, double?> ridge = (x, _) => x is > 450 and < 550 ? 250.0 : 0.0;

        // Eyes at 1.8 m sit below the ridge crest → blocked.
        Assert.Equal(LosStatus.Blocked, Look(ridge, 180, 180).Status);
        // Eyes at 3 m clear it → visible.
        Assert.Equal(LosStatus.Visible, Look(ridge, 300, 300).Status);
    }

    [Fact]
    public void BeyondMaxRangeIsOutOfRange()
    {
        var r = Look(Flat, 180, 180, tgtX: 1000, maxRange: 500);
        Assert.Equal(LosStatus.OutOfRange, r.Status);
        Assert.Equal(1000, r.RangeCm, 0.1);
    }

    [Fact]
    public void NoTerrainUnderAnEndpointIsReported()
    {
        Func<double, double, double?> holeAtTarget = (x, _) => x >= 1000 ? (double?)null : 0.0;
        Assert.Equal(LosStatus.NoTerrain, Look(holeAtTarget, 180, 180).Status);
    }

    [Fact]
    public void TerrainHolesMidProfileAreSkipped()
    {
        // Endpoints have terrain; a gap in the middle just isn't tested (no false block).
        Func<double, double, double?> gap = (x, _) => x is > 400 and < 600 ? (double?)null : 0.0;
        Assert.Equal(LosStatus.Visible, Look(gap, 180, 180).Status);
    }

    [Fact]
    public void EarthCurvatureCanBlockALongFlatShot()
    {
        const double earthRadiusCm = 6_371_000d * 100; // 6371 km
        // 20 km over flat ground at 1.8 m eye height.
        var flatShot = LineOfSight.Compute(0, 0, 180, 2_000_000, 0, 180, Flat, 1000);
        Assert.Equal(LosStatus.Visible, flatShot.Status);

        var withCurve = LineOfSight.Compute(0, 0, 180, 2_000_000, 0, 180, Flat, 1000, earthRadiusCm: earthRadiusCm);
        Assert.Equal(LosStatus.Blocked, withCurve.Status);
    }
}
