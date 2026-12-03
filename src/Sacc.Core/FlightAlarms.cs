namespace Sacc.Core;

/// <summary>
/// Which audible flight warnings are active, from the current flight state and the player's thresholds. Pure, so the
/// trigger logic is unit-tested without the audio subsystem. GPWS-style: a terrain pull-up matters more than a stall
/// tone, so Terrain suppresses Stall when both would fire.
/// </summary>
public readonly record struct FlightAlarms(bool Terrain, bool Stall)
{
    public static readonly FlightAlarms None = new(false, false);

    /// <summary>
    /// Evaluate the warnings. <paramref name="airborne"/> gates both, so nothing fires while parked on the ground.
    /// Terrain fires when AGL is known and below <paramref name="terrainWarnAglM"/>; Stall fires when
    /// <paramref name="airspeedKmh"/> is below <paramref name="stallKmh"/>. When Terrain is active, Stall is suppressed.
    /// </summary>
    public static FlightAlarms Evaluate(double? aglM, double airspeedKmh, bool airborne,
                                        double terrainWarnAglM, double stallKmh)
    {
        if (!airborne) return None;
        var terrain = aglM is { } agl && agl < terrainWarnAglM;
        var stall = !terrain && airspeedKmh < stallKmh;
        return new FlightAlarms(terrain, stall);
    }
}
