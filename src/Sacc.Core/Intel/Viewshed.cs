using Sacc.Core.Model;

namespace Sacc.Core.Intel;

/// <summary>A visible run along one viewshed ray, as a distance interval (world cm) out from the observer.</summary>
public readonly record struct ViewSpan(double FromCm, double ToCm);

/// <summary>One ray of a <see cref="ViewshedResult"/>: its compass bearing (radians) and the visible spans along it.</summary>
public readonly record struct ViewRay(double Bearing, IReadOnlyList<ViewSpan> Spans);

/// <summary>
/// The result of a viewshed sweep: the observer, the swept radius, the number of rays, and — per ray — the
/// distance intervals the observer can see across. Rays are evenly spaced over the full circle starting at
/// bearing 0 (world +X), stepping <c>2π / RayCount</c>. Render as filled wedges between adjacent rays.
/// </summary>
public sealed record ViewshedResult(double ObserverX, double ObserverY, double RadiusCm, int RayCount, IReadOnlyList<ViewRay> Rays)
{
    /// <summary>An empty viewshed (no terrain, or a degenerate request).</summary>
    public static ViewshedResult Empty { get; } = new(0, 0, 0, 0, Array.Empty<ViewRay>());

    /// <summary>True when there is nothing to draw.</summary>
    public bool IsEmpty => RayCount <= 0 || Rays.Count == 0;
}

/// <summary>
/// Pure viewshed over a ground-height field (Phase F). Sweeps a fan of rays out from an observer and, along each
/// ray, reports where the ground stays below the running sight line — the classic maximum-angle method: terrain is
/// visible while its elevation angle from the eye exceeds every angle the intervening ground has reached, so a far
/// hilltop past a near ridge shows up again as a second span. The height field is a delegate (feed it
/// <see cref="GroundGrid.AtBilinear"/>), so the sweep is independent of how heights are sourced and fully
/// unit-testable. Shares its geometry with <see cref="LineOfSight"/> (eye heights, optional earth curvature).
/// Clock-free and allocation-light per ray.
/// </summary>
public static class Viewshed
{
    /// <summary>
    /// Sweep a viewshed from an observer at (<paramref name="obsX"/>, <paramref name="obsY"/>) standing
    /// <paramref name="obsHeightCm"/> above the ground. <paramref name="groundAt"/> returns ground height (world cm)
    /// at a world point, or null where there is none. <paramref name="radiusCm"/> is how far to look;
    /// <paramref name="rayCount"/> is how many bearings to sweep (more = smoother); <paramref name="stepCm"/> is the
    /// sampling interval out along each ray (use roughly the grid cell size). <paramref name="targetHeightCm"/> is the
    /// height of a thing to spot (0 = bare ground); <paramref name="earthRadiusCm"/> of 0 means a flat datum.
    /// </summary>
    public static ViewshedResult Compute(
        double obsX, double obsY, double obsHeightCm,
        Func<double, double, double?> groundAt,
        double radiusCm, int rayCount, double stepCm,
        double targetHeightCm = 0,
        double earthRadiusCm = 0)
    {
        ArgumentNullException.ThrowIfNull(groundAt);
        if (radiusCm <= 0 || rayCount <= 0 || stepCm <= 0) return ViewshedResult.Empty;
        if (groundAt(obsX, obsY) is not { } groundObs) return ViewshedResult.Empty;

        var eye = groundObs + obsHeightCm;
        var steps = Math.Max(1, (int)Math.Ceiling(radiusCm / stepCm));
        var rays = new ViewRay[rayCount];

        for (var k = 0; k < rayCount; k++)
        {
            var bearing = 2 * Math.PI * k / rayCount;
            var dirX = Math.Cos(bearing);
            var dirY = Math.Sin(bearing);

            List<ViewSpan>? spans = null;
            var maxAngle = double.NegativeInfinity;   // steepest ground angle seen so far along this ray
            var spanOpen = false;
            var spanFrom = 0.0;
            var lastVisibleTo = 0.0;

            for (var i = 1; i <= steps; i++)
            {
                var along = Math.Min(i * stepCm, radiusCm);
                var sx = obsX + dirX * along;
                var sy = obsY + dirY * along;

                if (groundAt(sx, sy) is not { } ground)
                {
                    // Off the grid or a hole — the ray ends here.
                    if (spanOpen) { (spans ??= new()).Add(new ViewSpan(spanFrom, lastVisibleTo)); spanOpen = false; }
                    break;
                }

                // Earth curvature drops distant ground away from the straight eye line.
                var drop = earthRadiusCm > 0 ? along * along / (2 * earthRadiusCm) : 0.0;
                var groundAngle = (ground - drop - eye) / along;
                var targetAngle = (ground + targetHeightCm - drop - eye) / along;

                var visible = targetAngle >= maxAngle;
                if (visible)
                {
                    if (!spanOpen) { spanOpen = true; spanFrom = along - stepCm < 0 ? 0 : along - stepCm; }
                    lastVisibleTo = along;
                }
                else if (spanOpen)
                {
                    (spans ??= new()).Add(new ViewSpan(spanFrom, lastVisibleTo));
                    spanOpen = false;
                }

                if (groundAngle > maxAngle) maxAngle = groundAngle;
            }

            if (spanOpen) (spans ??= new()).Add(new ViewSpan(spanFrom, lastVisibleTo));
            rays[k] = new ViewRay(bearing, (IReadOnlyList<ViewSpan>?)spans ?? Array.Empty<ViewSpan>());
        }

        return new ViewshedResult(obsX, obsY, radiusCm, rayCount, rays);
    }
}
