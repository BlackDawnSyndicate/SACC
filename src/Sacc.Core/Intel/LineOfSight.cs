using Sacc.Core.Model;

namespace Sacc.Core.Intel;

/// <summary>The verdict of a line-of-sight check.</summary>
public enum LosStatus
{
    /// <summary>The target is in direct view.</summary>
    Visible,
    /// <summary>Terrain rises across the sight line.</summary>
    Blocked,
    /// <summary>The target is beyond the requested maximum range.</summary>
    OutOfRange,
    /// <summary>No terrain under the observer or the target — nothing to test against.</summary>
    NoTerrain,
}

/// <summary>
/// The outcome of a line-of-sight check: the verdict, the planar observer→target distance, and — when blocked —
/// the first ground point that broke the view.
/// </summary>
public readonly record struct LosOutcome(LosStatus Status, double RangeCm, Vec3? Obstruction)
{
    public bool IsVisible => Status == LosStatus.Visible;
}

/// <summary>
/// Pure line-of-sight over a ground-height field (Phase F). Walks the observer→target profile sampling the ground
/// under the sight line and reports whether terrain rises across it, with the first obstruction when it does.
/// Observer and target each sit at an eye height above the ground; an optional max range and an optional
/// earth-curvature radius refine it. The height field is supplied as a delegate (feed it
/// <see cref="GroundGrid.AtBilinear"/>), so the geometry is independent of how heights are sourced and fully
/// unit-testable. Clock-free and allocation-light.
/// </summary>
public static class LineOfSight
{
    /// <summary>
    /// Test whether an observer at (<paramref name="obsX"/>, <paramref name="obsY"/>) with eye height
    /// <paramref name="obsHeightCm"/> above the ground can see a target at (<paramref name="tgtX"/>,
    /// <paramref name="tgtY"/>) with eye height <paramref name="tgtHeightCm"/>. <paramref name="groundAt"/> returns
    /// ground height (world cm) at a world point, or null where there is none. <paramref name="stepCm"/> is the
    /// sampling interval along the line (use roughly the grid cell size). <paramref name="maxRangeCm"/> of 0 means
    /// no limit; <paramref name="earthRadiusCm"/> of 0 means a flat datum (no curvature).
    /// </summary>
    public static LosOutcome Compute(
        double obsX, double obsY, double obsHeightCm,
        double tgtX, double tgtY, double tgtHeightCm,
        Func<double, double, double?> groundAt,
        double stepCm,
        double maxRangeCm = 0,
        double earthRadiusCm = 0)
    {
        ArgumentNullException.ThrowIfNull(groundAt);

        var dx = tgtX - obsX;
        var dy = tgtY - obsY;
        var range = Math.Sqrt(dx * dx + dy * dy);

        if (groundAt(obsX, obsY) is not { } groundObs || groundAt(tgtX, tgtY) is not { } groundTgt)
            return new LosOutcome(LosStatus.NoTerrain, range, null);

        if (maxRangeCm > 0 && range > maxRangeCm)
            return new LosOutcome(LosStatus.OutOfRange, range, null);

        if (range <= 0)
            return new LosOutcome(LosStatus.Visible, 0, null);   // same spot

        var eyeObs = groundObs + obsHeightCm;
        var eyeTgt = groundTgt + tgtHeightCm;

        var step = stepCm > 0 ? stepCm : range;
        var steps = Math.Max(1, (int)Math.Ceiling(range / step));
        const double epsilonCm = 1.0;   // ignore sub-cm grazing from float noise

        // Walk the interior samples only; the endpoints are the observer and target themselves.
        for (var i = 1; i < steps; i++)
        {
            var t = (double)i / steps;
            var sx = obsX + dx * t;
            var sy = obsY + dy * t;
            if (groundAt(sx, sy) is not { } ground) continue;   // a hole in the terrain — nothing to test here

            var sightZ = eyeObs + (eyeTgt - eyeObs) * t;

            // Earth curvature lifts the intervening ground relative to the straight sight line.
            if (earthRadiusCm > 0)
            {
                var along = range * t;
                ground += along * (range - along) / (2 * earthRadiusCm);
            }

            if (ground > sightZ + epsilonCm)
                return new LosOutcome(LosStatus.Blocked, range, new Vec3(sx, sy, ground));
        }

        return new LosOutcome(LosStatus.Visible, range, null);
    }
}
