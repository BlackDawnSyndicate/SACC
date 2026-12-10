namespace Sacc.Core;

/// <summary>
/// Glideslope state relative to the approach path. <see cref="None"/> means no approach is active, or the aircraft is
/// past the touchdown point, so no glideslope callout applies.
/// </summary>
public enum GlideState { None, OnSlope, High, Low }

/// <summary>
/// The glideslope: a straight descent path from the touchdown point back along the approach course, at a set angle.
/// Pure geometry on world metres (X/Y horizontal, altitude as metres above sea level). Headings use the minimap's
/// convention: 0° = +Y, increasing clockwise.
/// </summary>
public static class Glideslope
{
    /// <summary>Standard approach glideslope angle (degrees).</summary>
    public const double DefaultAngleDeg = 3.0;
    /// <summary>Half-width of the "on slope" band (metres of height above or below the path).</summary>
    public const double ToleranceM = 15;

    /// <summary>Height of the glideslope above sea level at <paramref name="alongM"/> metres back from touchdown.</summary>
    public static double TargetAltM(double touchdownElevM, double alongM, double angleDeg = DefaultAngleDeg) =>
        touchdownElevM + alongM * Math.Tan(angleDeg * Math.PI / 180.0);

    /// <summary>
    /// Evaluate the aircraft against the glideslope. <paramref name="approachCourseDeg"/> is the direction flown toward
    /// touchdown. The aircraft is "upstream" (on the approach side) when it is behind touchdown along that course.
    /// Returns <see cref="GlideState.None"/> when the aircraft is past touchdown, with the deviation (metres, positive
    /// = above the path) and along-track distance (metres, positive = upstream).
    /// </summary>
    public static (GlideState State, double DeviationM, double AlongM) Evaluate(
        double xM, double yM, double altM,
        double touchdownXM, double touchdownYM, double touchdownElevM,
        double approachCourseDeg, double angleDeg = DefaultAngleDeg, double toleranceM = ToleranceM)
    {
        var (hx, hy) = Heading(approachCourseDeg);
        var dx = xM - touchdownXM;
        var dy = yM - touchdownYM;
        var along = -(dx * hx + dy * hy);
        if (along < 0) return (GlideState.None, 0, along);

        var dev = altM - TargetAltM(touchdownElevM, along, angleDeg);
        var state = Math.Abs(dev) <= toleranceM ? GlideState.OnSlope
                  : dev > 0 ? GlideState.High : GlideState.Low;
        return (state, dev, along);
    }

    /// <summary>Unit vector for a heading (0° = +Y, clockwise).</summary>
    internal static (double X, double Y) Heading(double deg)
    {
        var r = deg * Math.PI / 180.0;
        return (Math.Sin(r), Math.Cos(r));
    }
}

/// <summary>
/// Guidance onto the extended centreline: how far the aircraft is off it (and on which side), the course that intercepts
/// it, and when a standard-rate turn onto that course has to start.
/// </summary>
public static class Centreline
{
    /// <summary>Standard-rate turn (degrees per second).</summary>
    public const double StandardRateDegPerS = 3.0;
    /// <summary>Largest intercept angle used (degrees). Far from the line the aircraft is pointed at this angle.</summary>
    public const double MaxInterceptDeg = 45;
    /// <summary>Cross-track distance at which the full <see cref="MaxInterceptDeg"/> is used (metres). Closer, the
    /// intercept angle scales down linearly.</summary>
    public const double FullInterceptAtM = 500;

    /// <summary>Signed cross-track offset (metres; positive = right of the centreline, looking toward touchdown).</summary>
    public static double CrossTrackM(double xM, double yM, double touchdownXM, double touchdownYM, double approachCourseDeg)
    {
        var (hx, hy) = Glideslope.Heading(approachCourseDeg);
        // Right-hand normal of the heading: rotate clockwise by 90°.
        var rx = hy;
        var ry = -hx;
        return (xM - touchdownXM) * rx + (yM - touchdownYM) * ry;
    }

    /// <summary>The course to fly to reach the centreline from the current offset: turn back toward it, the angle
    /// growing with the offset up to <see cref="MaxInterceptDeg"/>. Aligned on the line, it is the approach course.</summary>
    public static double InterceptCourseDeg(double crossTrackM, double approachCourseDeg)
    {
        var angle = MaxInterceptDeg * Math.Min(1.0, Math.Abs(crossTrackM) / FullInterceptAtM);
        // Right of the line (positive) → turn left toward it, so subtract.
        var course = crossTrackM > 0 ? approachCourseDeg - angle : approachCourseDeg + angle;
        return Normalise(course);
    }

    /// <summary>
    /// When a standard-rate turn from <paramref name="currentCourseDeg"/> to <paramref name="targetCourseDeg"/> must start:
    /// the turn angle (0–180°), the time to turn it (seconds) and the distance covered meanwhile at
    /// <paramref name="groundSpeedMs"/> (metres). A stationary aircraft has no turn distance.
    /// </summary>
    public static (double TurnDeg, double TimeS, double DistanceM) TurnCue(double currentCourseDeg, double targetCourseDeg,
                                                                          double groundSpeedMs)
    {
        var turn = Math.Abs(Normalise(targetCourseDeg - currentCourseDeg));
        if (turn > 180) turn = 360 - turn;
        var time = turn / StandardRateDegPerS;
        var distance = groundSpeedMs > 0 ? groundSpeedMs * time : 0;
        return (turn, time, distance);
    }

    /// <summary>Normalise an angle to [0, 360).</summary>
    public static double Normalise(double deg)
    {
        var d = deg % 360.0;
        return d < 0 ? d + 360.0 : d;
    }
}
