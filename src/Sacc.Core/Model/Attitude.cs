namespace Sacc.Core.Model;

/// <summary>
/// Orientation read straight from the rotator SCUM appends to its Ctrl+C position copy
/// (e.g. "…|P=352.08 Y=352.61 R=0.0"), with each angle normalized to [-180, 180] degrees.
/// This is the real attitude of the player/vehicle, not derived from motion.
/// Sign conventions follow Unreal's FRotator: <see cref="PitchDeg"/> positive = nose up;
/// <see cref="RollDeg"/> positive = right wing down (right bank); <see cref="YawDeg"/> is a
/// compass-like heading, positive = clockwise (turning right).
/// </summary>
public readonly record struct Attitude(double PitchDeg, double RollDeg, double YawDeg);
