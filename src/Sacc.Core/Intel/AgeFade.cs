namespace Sacc.Core.Intel;

/// <summary>
/// A pure age → visual-emphasis mapping: how bright a marker should be, given how long ago it was last
/// observed. Full opacity while <see cref="Fresh"/>, a linear fade down to a <see cref="Floor"/> across the
/// stale window, then held at the floor. This is the temporal model's visual-decay primitive — the map uses
/// it to show fresh-vs-historic at a glance, and the time slider (a later slice) will feed it an as-of
/// "now". It carries no clock of its own (the caller supplies "now") and allocates nothing, so it is fully
/// deterministic and unit-testable.
/// </summary>
/// <param name="Fresh">Up to this age an observation is at full opacity.</param>
/// <param name="Stale">At and beyond this age an observation sits at the <see cref="Floor"/>.</param>
/// <param name="Floor">The minimum opacity (0..1) an old observation fades to, never below.</param>
public readonly record struct AgeFade(TimeSpan Fresh, TimeSpan Stale, double Floor)
{
    /// <summary>Bright for the first 5 minutes, fading to 25% opacity by one hour old.</summary>
    public static readonly AgeFade Default = new(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(60), 0.25);

    /// <summary>
    /// The opacity multiplier in [<see cref="Floor"/>, 1] for an observation of the given age. A negative age
    /// (a timestamp in the future) counts as fresh → 1. A non-positive fade span (<see cref="Stale"/> ≤
    /// <see cref="Fresh"/>) collapses to a hard step at <see cref="Fresh"/>.
    /// </summary>
    public double OpacityFor(TimeSpan age)
    {
        var floor = Math.Clamp(Floor, 0, 1);
        if (age <= Fresh) return 1.0;
        if (age >= Stale) return floor;
        var span = (Stale - Fresh).TotalSeconds;
        if (span <= 0) return floor;
        var t = (age - Fresh).TotalSeconds / span;   // 0 at Fresh, 1 at Stale
        return 1.0 - t * (1.0 - floor);
    }

    /// <summary>The opacity for an observation seen at <paramref name="seen"/> as of <paramref name="now"/>.</summary>
    public double OpacityAt(DateTime seen, DateTime now) => OpacityFor(now - seen);

    /// <summary>
    /// Quantize an age into one of <paramref name="steps"/> buckets — 0 is freshest (full opacity),
    /// <c>steps - 1</c> is oldest (at the floor) — so a renderer can index a prebuilt frozen brush palette
    /// and never allocate per frame (S-001). The bucket index never decreases as age grows.
    /// <paramref name="steps"/> below 2, or a floor of 1 (no fade), always yields bucket 0.
    /// </summary>
    public int Bucket(TimeSpan age, int steps)
    {
        if (steps <= 1) return 0;
        var floor = Math.Clamp(Floor, 0, 1);
        if (floor >= 1.0) return 0;
        var op = OpacityFor(age);
        if (op >= 1.0) return 0;
        if (op <= floor) return steps - 1;
        var frac = (1.0 - op) / (1.0 - floor);       // 0 at full opacity, 1 at the floor
        return Math.Clamp((int)Math.Round(frac * (steps - 1)), 0, steps - 1);
    }
}
