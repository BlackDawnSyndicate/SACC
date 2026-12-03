namespace Sacc.Core;

/// <summary>
/// Which audible flight warnings are active, from the current flight state and the player's thresholds. Pure, so the
/// trigger logic is unit-tested without the audio subsystem. The three conditions are independent — several can be
/// true at once (e.g. low, slow and descending fast), and the audio layer announces each active one rather than
/// letting one mask the others.
/// </summary>
public readonly record struct FlightAlarms(bool Terrain, bool SinkRate, bool Stall)
{
    public static readonly FlightAlarms None = new(false, false, false);

    /// <summary>True when any warning is active.</summary>
    public bool Any => Terrain || SinkRate || Stall;

    /// <summary>A vertical speed above this (metres/second) counts as "climbing" and inhibits the terrain warning.</summary>
    public const double ClimbInhibitMs = 0.5;   // ~98 ft/min

    /// <summary>At or below this ground speed (km/h) the aircraft is treated as stopped (hover/parked), so the landing
    /// inhibit silences all warnings.</summary>
    public const double StoppedKmh = 5;

    /// <summary>
    /// Evaluate the warnings. <paramref name="airborne"/> gates them all, so nothing fires while parked on the ground.
    /// A landing inhibit also silences everything when the aircraft is effectively stopped (ground speed at or below
    /// <see cref="StoppedKmh"/>) or AGL is known and below <paramref name="landingInhibitAglM"/> — you're touching down,
    /// not in danger. Otherwise: Terrain fires when AGL is known and below <paramref name="terrainWarnAglM"/>, but not
    /// while climbing (vertical speed above <see cref="ClimbInhibitMs"/>) — an unknown vertical speed (0) counts as not
    /// climbing, so it stays on with stale fixes. SinkRate fires when descending faster than <paramref name="sinkRateWarnMs"/>
    /// (metres/second, a positive rate). Stall fires when <paramref name="airspeedKmh"/> is below <paramref name="stallKmh"/>.
    /// The three are independent: any combination can be active at once. A non-positive <paramref name="sinkRateWarnMs"/>
    /// disables the sink-rate check.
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
        var terrain = !climbing && aglM is { } agl && agl < terrainWarnAglM;
        var sink = sinkRateWarnMs > 0 && -verticalSpeedMs > sinkRateWarnMs;
        var stall = airspeedKmh < stallKmh;
        return new FlightAlarms(terrain, sink, stall);
    }
}
