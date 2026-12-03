using System.Globalization;
using Sacc.Core.Model;

namespace Sacc.Core;

/// <summary>
/// Formats heights and distances in the player's chosen units. Inputs are meters; output is a short display
/// string with its unit. Heights default to feet (aviation-style AGL/MSL); distances default to metric.
/// </summary>
public static class Units
{
    private const double FeetPerMetre = 3.280839895;
    private const double MetresPerMile = 1609.344;

    public static double ToFeet(double metres) => metres * FeetPerMetre;

    /// <summary>A height, e.g. "1,122 ft" or "342 m" (whole units).</summary>
    public static string FormatHeight(double metres, HeightUnit unit) => unit == HeightUnit.Feet
        ? $"{ToFeet(metres).ToString("#,##0", CultureInfo.InvariantCulture)} ft"
        : $"{metres.ToString("#,##0", CultureInfo.InvariantCulture)} m";

    /// <summary>
    /// A distance: meters then kilometers (metric), or feet then miles (imperial). It switches to the larger unit
    /// at 1 km / 1 mile.
    /// </summary>
    public static string FormatDistance(double metres, DistanceUnit unit)
    {
        if (unit == DistanceUnit.Imperial)
        {
            return metres < MetresPerMile
                ? $"{ToFeet(metres).ToString("#,##0", CultureInfo.InvariantCulture)} ft"
                : $"{(metres / MetresPerMile).ToString("0.0", CultureInfo.InvariantCulture)} mi";
        }

        return metres < 1000
            ? $"{metres.ToString("#,##0", CultureInfo.InvariantCulture)} m"
            : $"{(metres / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)} km";
    }

    /// <summary>A flight speed in km/h, e.g. "128 km/h" (whole units). Used by the minimap flight instruments.</summary>
    public static string FormatSpeedKmh(double kmh) =>
        $"{kmh.ToString("#,##0", CultureInfo.InvariantCulture)} km/h";

    private const double FpmPerMs = 196.8503937;   // feet per minute per metre/second

    /// <summary>A climb/descent rate in feet per minute, signed (aviation VSI convention), e.g. "+1,200", "-800", "0".</summary>
    public static string FormatFpm(double metresPerSecond) =>
        (metresPerSecond * FpmPerMs).ToString("+#,##0;-#,##0;0", CultureInfo.InvariantCulture);

    /// <summary>Convert a feet/minute rate to metres/second (sign preserved).</summary>
    public static double FpmToMs(double fpm) => fpm / FpmPerMs;

    /// <summary>Convert feet to metres.</summary>
    public static double FeetToMetres(double feet) => feet / FeetPerMetre;
}
