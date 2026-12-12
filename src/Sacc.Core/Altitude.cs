namespace Sacc.Core;

/// <summary>
/// Player altitude from a world position: MSL (height above sea level) and AGL (height above the ground).
/// SCUM's sea level is world Z = 0, so MSL is just the Z in meters; AGL needs the terrain height at the
/// player's X/Y (from the loaded <see cref="GroundGrid"/>), and is null where no grid height is known there.
/// All inputs are world centimeters; results are meters.
/// </summary>
public static class Altitude
{
    /// <summary>SCUM's sea level in world centimetres (the water plane is at Z = 0).</summary>
    public const double SeaLevelCm = 0.0;

    /// <summary>Meters above sea level for a player at world height <paramref name="zCm"/>.</summary>
    public static double MslMetres(double zCm) => (zCm - SeaLevelCm) / 100.0;

    /// <summary>
    /// Meters above the ground for a player at world height <paramref name="zCm"/> over terrain at
    /// <paramref name="groundCm"/>; null when the ground height is unknown (no grid, off-grid, or a sea/no-data cell).
    /// Can be negative when the player is below the sampled terrain (inside a cave or under an overhang).
    /// </summary>
    public static double? AglMetres(double zCm, double? groundCm) =>
        groundCm is { } g ? (zCm - g) / 100.0 : null;
}
