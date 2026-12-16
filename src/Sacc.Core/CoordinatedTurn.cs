namespace Sacc.Core;

/// <summary>
/// Estimates aircraft bank (roll) from how fast the ground track is turning, using the standard coordinated-turn
/// relationship tan(bank) = V·ω / g. This is the bank you would need to be flying this ground track in a balanced
/// turn — an INFERENCE from motion, not a sensed roll — used by the flight HUD's "estimate from motion" mode so the
/// horizon banks even in a third-person view (where SCUM's copied camera rotator reads level). In a skid/slip it
/// will not match the real attitude. Positive result = right (clockwise) turn = right bank.
/// </summary>
public static class CoordinatedTurn
{
    /// <summary>Standard gravity, m/s².</summary>
    public const double G = 9.80665;

    /// <summary>
    /// Bank angle in degrees for a coordinated turn. <paramref name="groundSpeedKmh"/> is horizontal speed;
    /// <paramref name="turnRateDegPerSec"/> is the signed rate of heading change (positive = turning right).
    /// Returns 0 (wings level) below <paramref name="minSpeedKmh"/> — where course over ground is too ill-defined
    /// to trust — or when an input is not finite. The magnitude is clamped to <paramref name="maxBankDeg"/>.
    /// </summary>
    public static double BankDegrees(double groundSpeedKmh, double turnRateDegPerSec,
                                     double minSpeedKmh = 20.0, double maxBankDeg = 60.0)
    {
        if (!double.IsFinite(groundSpeedKmh) || !double.IsFinite(turnRateDegPerSec)) return 0.0;
        if (groundSpeedKmh < minSpeedKmh) return 0.0;

        var v = groundSpeedKmh / 3.6;                    // m/s
        var omega = turnRateDegPerSec * Math.PI / 180.0; // rad/s
        var bank = Math.Atan(v * omega / G) * 180.0 / Math.PI;
        return Math.Max(-maxBankDeg, Math.Min(maxBankDeg, bank));
    }
}
