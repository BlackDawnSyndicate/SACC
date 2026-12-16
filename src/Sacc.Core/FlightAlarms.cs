namespace Sacc.Core;

/// <summary>
/// Which audible flight warnings are active, from the current flight state and the player's thresholds. Pure, so the
/// trigger logic is unit-tested without the audio subsystem. The conditions are independent: several can be true at
/// once (e.g. low, slow and descending fast), and the audio layer announces each active one rather than letting one
/// mask the others. <see cref="PullUp"/> is derived from the others (terrain alone, or any two of altitude/terrain/sink rate), not set on its own.
/// </summary>
public readonly record struct FlightAlarms(bool Altitude, bool Terrain, bool SinkRate, bool Stall, bool PullUp)
{
    public static readonly FlightAlarms None = new(false, false, false, false, false);

    /// <summary>True when any warning is active.</summary>
    public bool Any => Altitude || Terrain || SinkRate || Stall || PullUp;

    /// <summary>A vertical speed above this (metres/second) counts as "climbing" and inhibits the altitude alert.</summary>
    public const double ClimbInhibitMs = 0.5;   // ~98 ft/min

    /// <summary>At or below this ground speed (km/h) the aircraft is treated as stopped (hover/parked), so the landing
    /// inhibit silences all warnings.</summary>
    public const double StoppedKmh = 5;

    /// <summary>
    /// The pull-up warning. Sounds when you are not stalled AND either the terrain (predictive) warning is active on its
    /// own, or any two of the three hazards — altitude (too low), terrain, and sink rate (descending too fast) — are
    /// active together. Since a lone terrain warning already triggers it, this reduces to: terrain, or altitude+sink rate.
    /// A stall suppresses it: pulling up is the wrong answer to a stall.
    /// </summary>
    public static bool PullUpActive(bool altitude, bool terrain, bool sinkRate, bool stall) =>
        !stall && (terrain || (altitude && sinkRate));

    /// <summary>Build the alarm set and derive <see cref="PullUp"/> from its other flags.</summary>
    public static FlightAlarms Make(bool altitude, bool terrain, bool sinkRate, bool stall) =>
        new(altitude, terrain, sinkRate, stall, PullUpActive(altitude, terrain, sinkRate, stall));

    /// <summary>Merge in the predictive terrain warning (<see cref="TerrainPrediction"/>), which is evaluated on its own.</summary>
    public FlightAlarms WithTerrain(bool terrain) => Make(Altitude, terrain, SinkRate, Stall);

    /// <summary>
    /// Evaluate the warnings. <paramref name="airborne"/> gates them all, so nothing fires while parked on the ground.
    /// A landing inhibit also silences everything when the aircraft is effectively stopped (ground speed at or below
    /// <see cref="StoppedKmh"/>) or AGL is known and below <paramref name="landingInhibitAglM"/> — you're touching down,
    /// not in danger. Otherwise: Altitude fires when AGL is known and below <paramref name="terrainWarnAglM"/>, but not
    /// while climbing (vertical speed above <see cref="ClimbInhibitMs"/>) — an unknown vertical speed (0) counts as not
    /// climbing, so it stays on with stale fixes. SinkRate fires when descending faster than <paramref name="sinkRateWarnMs"/>
    /// (metres/second, a positive rate). Stall fires when <paramref name="airspeedKmh"/> is below <paramref name="stallKmh"/>.
    /// Terrain (the predictive warning) is not set here; merge it with <see cref="WithTerrain"/>. A non-positive
    /// <paramref name="sinkRateWarnMs"/> disables the sink-rate check.
    /// </summary>
    public static FlightAlarms Evaluate(double? aglM, double airspeedKmh, double groundSpeedKmh, double verticalSpeedMs,
                                        bool airborne, double terrainWarnAglM, double stallKmh, double sinkRateWarnMs,
                                        double landingInhibitAglM)
    {
        if (!airborne) return None;
        // Landing: stopped (hovering/parked) or below the landing floor → probably touching down, so stay quiet.
        var landing = groundSpeedKmh <= StoppedKmh || (aglM is { } la && la < landingInhibitAglM);
        if (landing) return None;
        // verticalSpeedMs is positive climbing, negative descending.
        var climbing = verticalSpeedMs > ClimbInhibitMs;
        var altitude = !climbing && aglM is { } agl && agl < terrainWarnAglM;
        var sink = sinkRateWarnMs > 0 && -verticalSpeedMs > sinkRateWarnMs;
        var stall = airspeedKmh < stallKmh;
        return Make(altitude, false, sink, stall);
    }
}
