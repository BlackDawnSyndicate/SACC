namespace Sacc.Core;

/// <summary>
/// The predictive "terrain / pull up" warning: project the current flight path forward and check whether the aircraft
/// would come within a clearance margin of the ground before the look-ahead ends. Pure, so it is unit-tested without the
/// height grid or the audio subsystem. Ground heights come in through a sampler so any source (the bundled grid, a test
/// fixture) can be used. Units are metres and metres/second throughout.
/// </summary>
public static class TerrainPrediction
{
    /// <summary>How far ahead the flight path is projected (seconds).</summary>
    public const double LookaheadS = 10;
    /// <summary>Sampling step along the projected path (seconds).</summary>
    public const double StepS = 0.5;
    /// <summary>Minimum clearance above the ground the projected path must keep (metres).</summary>
    public const double ClearanceM = 30;

    /// <summary>Result of one evaluation. <see cref="TimeToImpactS"/> is when the path first breaches the clearance
    /// (infinity when it doesn't, or when no ground height was known along it).</summary>
    public readonly record struct Result(bool Warn, double TimeToImpactS)
    {
        public static readonly Result Clear = new(false, double.PositiveInfinity);
    }

    /// <summary>
    /// Project the path from position (<paramref name="xM"/>, <paramref name="yM"/>, <paramref name="altM"/>) with the
    /// given velocity (metres/second; <paramref name="vzMs"/> positive climbing). <paramref name="groundM"/> returns the
    /// ground height (metres above sea level) at a world point, or null where none is known. Points with no ground
    /// height are skipped rather than assumed clear or blocked, so unknown terrain never triggers a warning.
    /// </summary>
    public static Result Evaluate(Func<double, double, double?> groundM, double xM, double yM, double altM,
                                  double vxMs, double vyMs, double vzMs,
                                  double lookaheadS = LookaheadS, double stepS = StepS, double clearanceM = ClearanceM)
    {
        if (groundM is null || stepS <= 0 || lookaheadS < 0) return Result.Clear;
        for (var t = 0.0; t <= lookaheadS + 1e-9; t += stepS)
        {
            var g = groundM(xM + vxMs * t, yM + vyMs * t);
            if (g is not { } ground) continue;
            var projectedAlt = altM + vzMs * t;
            if (projectedAlt < ground + clearanceM) return new Result(true, t);
        }
        return Result.Clear;
    }
}
