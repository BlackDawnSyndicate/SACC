namespace Sacc.Core;

/// <summary>
/// Works out the radii for the minimap's range rings. A ring plan is a <b>step</b> (the gap between rings) plus one
/// of two ways to say how far they go: an <b>outer range</b> (rings every step out to that range) or a fixed
/// <b>ring count</b>. Distances are in metres. We never plot more than <see cref="MaxRings"/> rings — past that the
/// caller is expected to warn the player (the count would bury the map).
/// </summary>
public static class RangeRings
{
    /// <summary>The most rings we'll ever plot; past this, tell the player to widen the step or shrink the range/count.</summary>
    public const int MaxRings = 100;

    /// <summary>How many rings a (step, outer range) pair produces: the rings at step, 2·step, … up to and including
    /// <paramref name="outerMetres"/>. Zero if either input is not positive. Not capped — compare to <see cref="MaxRings"/>.</summary>
    public static int CountForRange(double stepMetres, double outerMetres)
    {
        if (stepMetres <= 0 || outerMetres <= 0) return 0;
        // A small epsilon so a range that is an exact multiple of the step (500 / 100) counts the outer ring.
        return (int)Math.Floor((outerMetres / stepMetres) + 1e-9);
    }

    /// <summary>
    /// The ring radii in metres (step, 2·step, … innermost first), for a given step and ring count. Empty when the
    /// step is not positive or the count is not positive; never longer than <see cref="MaxRings"/> (a larger count is
    /// clamped, so a caller that forgot to check still gets a safe list).
    /// </summary>
    public static IReadOnlyList<double> Radii(double stepMetres, int count)
    {
        if (stepMetres <= 0 || count <= 0) return Array.Empty<double>();
        count = Math.Min(count, MaxRings);
        var radii = new double[count];
        for (var i = 0; i < count; i++) radii[i] = stepMetres * (i + 1);
        return radii;
    }
}
