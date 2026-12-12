namespace Sacc.Core.Intel;

/// <summary>
/// The time span an <see cref="ObservationLog"/> covers — its earliest and latest observation — together with
/// the pure fraction ↔ time mapping a scrubbing time slider needs. It carries no clock and no reference to the
/// log, so it is deterministic and unit-testable; the view model rebuilds one whenever the log grows. An empty
/// span (no observations) or a single-instant span degrades safely: the fraction pins at the end and every time
/// maps to <see cref="First"/>. Times are whatever base the log stores (SACC records observations in UTC).
/// </summary>
/// <param name="First">The earliest observation time in the span.</param>
/// <param name="Last">The latest observation time in the span.</param>
public readonly record struct Timeline(DateTime First, DateTime Last)
{
    /// <summary>True when there is no real span to scrub: no observations, or all at a single instant.</summary>
    public bool IsEmpty => Last <= First;

    /// <summary>The length of the span; zero when <see cref="IsEmpty"/>.</summary>
    public TimeSpan Span => IsEmpty ? TimeSpan.Zero : Last - First;

    /// <summary>Clamp a time into [<see cref="First"/>, <see cref="Last"/>].</summary>
    public DateTime Clamp(DateTime t) => t < First ? First : t > Last ? Last : t;

    /// <summary>
    /// Where a time sits across the span: 0 at <see cref="First"/> … 1 at <see cref="Last"/>. An empty span, or
    /// a time at/after <see cref="Last"/>, gives 1; a time at/before <see cref="First"/> gives 0.
    /// </summary>
    public double FractionOf(DateTime t)
    {
        if (IsEmpty) return 1.0;
        if (t <= First) return 0.0;
        if (t >= Last) return 1.0;
        return (t - First).TotalSeconds / (Last - First).TotalSeconds;
    }

    /// <summary>
    /// The time at a fraction of the span: 0 → <see cref="First"/> … 1 → <see cref="Last"/>. The fraction is
    /// clamped to [0, 1]; an empty span always returns <see cref="First"/>.
    /// </summary>
    public DateTime AtFraction(double fraction)
    {
        if (IsEmpty) return First;
        var f = Math.Clamp(fraction, 0.0, 1.0);
        return First + TimeSpan.FromTicks((long)Math.Round(Span.Ticks * f));
    }

    /// <summary>Build the timeline spanning a set of observations; an empty set yields an empty timeline.</summary>
    public static Timeline Of(IEnumerable<Observation> observations)
    {
        var first = DateTime.MaxValue;
        var last = DateTime.MinValue;
        var any = false;
        foreach (var o in observations)
        {
            any = true;
            if (o.Time < first) first = o.Time;
            if (o.Time > last) last = o.Time;
        }
        return any ? new Timeline(first, last) : default;
    }
}
