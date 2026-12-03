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

    /// <summary>
    /// Evaluate the warnings. <paramref name="airborne"/> gates them all, so nothing fires while parked on the ground.
    /// Terrain fires when AGL is known and below <paramref name="terrainWarnAglM"/>. SinkRate fires when the aircraft
    /// is descending faster than <paramref name="sinkRateWarnMs"/> (metres/second, a positive rate). Stall fires when
    /// <paramref name="airspeedKmh"/> is below <paramref name="stallKmh"/>. The three are independent: any combination
    /// can be active at once. A non-positive <paramref name="sinkRateWarnMs"/> disables the sink-rate check.
    /// </summary>
    public static FlightAlarms Evaluate(double? aglM, double airspeedKmh, double verticalSpeedMs, bool airborne,
                                        double terrainWarnAglM, double stallKmh, double sinkRateWarnMs)
    {
        if (!airborne) return None;
        var terrain = aglM is { } agl && agl < terrainWarnAglM;
        // verticalSpeedMs is positive climbing, negative descending; a descent rate past the (positive) threshold trips it.
        var sink = sinkRateWarnMs > 0 && -verticalSpeedMs > sinkRateWarnMs;
        var stall = airspeedKmh < stallKmh;
        return new FlightAlarms(terrain, sink, stall);
    }
}
