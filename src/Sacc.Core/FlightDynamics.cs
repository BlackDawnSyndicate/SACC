using Sacc.Core.Model;

namespace Sacc.Core;

/// <summary>
/// Flight-instrument values derived from two successive timestamped world position fixes (SCUM's Ctrl+C copy).
/// SCUM has no wind, so <see cref="AirspeedKmh"/> (full 3-D speed) and <see cref="GroundSpeedKmh"/> (horizontal
/// only) are both honest readings off the fixes. A single fix pair yields only the flight-path angle (climb/dive);
/// the true pitch and bank come from the rotator in SCUM's copy (<see cref="Parsing.TryParseRotation"/>), not from
/// this motion math. Speeds are km/h; angles are degrees.
/// </summary>
public readonly record struct FlightDynamics(
    bool Valid,
    double GroundSpeedKmh,
    double AirspeedKmh,
    double VerticalSpeedMs,
    double CourseDeg,
    double FlightPathAngleDeg)
{
    /// <summary>No usable reading (too few fixes, or the gap between them is out of range).</summary>
    public static readonly FlightDynamics Invalid = new(false, 0, 0, 0, 0, 0);

    /// <summary>
    /// Derive instruments from a previous fix to a current one. Positions are world centimetres; <paramref name="prevT"/>
    /// and <paramref name="curT"/> are seconds on any monotonic clock. Returns <see cref="Invalid"/> when the gap is
    /// outside [<paramref name="minDt"/>, <paramref name="maxDt"/>] — a tiny gap is jitter, a large one is too stale
    /// to mean a current speed. <see cref="CourseDeg"/> is a raw world-space course (0° = +Y, clockwise); the minimap
    /// uses its own display heading for the compass, so this is for reference/tests, not the drawn heading.
    /// </summary>
    public static FlightDynamics From(Vec3 prev, double prevT, Vec3 cur, double curT,
                                      double minDt = 0.2, double maxDt = 10.0)
    {
        var dt = curT - prevT;
        if (double.IsNaN(dt) || dt < minDt || dt > maxDt) return Invalid;

        var dx = cur.X - prev.X;
        var dy = cur.Y - prev.Y;
        var dz = cur.Z - prev.Z;

        var horizCm = Math.Sqrt(dx * dx + dy * dy);
        var slantCm = Math.Sqrt(dx * dx + dy * dy + dz * dz);

        var groundMs = horizCm / 100.0 / dt;   // cm → m, per second
        var airMs = slantCm / 100.0 / dt;
        var vertMs = dz / 100.0 / dt;

        var course = Math.Atan2(dx, dy) * 180.0 / Math.PI;   // 0° = +Y, clockwise
        if (course < 0) course += 360.0;

        // Climb angle relative to horizontal travel; straight up/down when there is no horizontal motion.
        var fpa = Math.Atan2(vertMs, groundMs) * 180.0 / Math.PI;

        return new FlightDynamics(true, groundMs * 3.6, airMs * 3.6, vertMs, course, fpa);
    }
}
