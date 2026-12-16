using Sacc.Core.Model;

namespace Sacc.Core.Intel;

/// <summary>The kind of action an <see cref="Effect"/> models. Only teleport is verifiable today; more can follow.</summary>
public enum EffectKind { TeleportPlayer }

/// <summary>Battle-damage-assessment verdict for an <see cref="Effect"/>: did the action land?</summary>
public enum BdaVerdict
{
    /// <summary>No post-action read yet — still waiting to assess.</summary>
    Pending,
    /// <summary>A read taken after the action shows the expected outcome.</summary>
    Confirmed,
    /// <summary>A read taken after the action shows the outcome did <b>not</b> happen.</summary>
    Failed,
    /// <summary>No confirming read arrived before the timeout; outcome unknown.</summary>
    Expired,
}

/// <summary>A BDA verdict plus a one-line human explanation.</summary>
public sealed record BdaResult(BdaVerdict Verdict, string Message);

/// <summary>
/// An action issued with an expected, checkable outcome — the OODA loop's "act", awaiting "assess". Immutable;
/// the verdict is computed separately by <see cref="Bda"/> against a later state read, so the model stays pure.
/// Times are in the same base as the player reads (SACC stamps <c>LastSeen</c> in local time).
/// </summary>
/// <param name="Id">Stable id for the effect.</param>
/// <param name="Kind">What was done.</param>
/// <param name="TargetId">The affected entity (a player's SteamID64 for a teleport).</param>
/// <param name="TargetName">Display name at the time, for messages.</param>
/// <param name="Issued">When the command was sent.</param>
/// <param name="ExpectedPosition">Where the target should end up (teleport).</param>
/// <param name="ToleranceCm">How close (planar cm) counts as "there".</param>
/// <param name="Timeout">How long to wait for a confirming read before giving up.</param>
public sealed record Effect(
    string Id,
    EffectKind Kind,
    string TargetId,
    string TargetName,
    DateTime Issued,
    Vec3 ExpectedPosition,
    double ToleranceCm,
    TimeSpan Timeout)
{
    public static string NewId() => $"fx-{Guid.NewGuid():N}"[..11];
}

/// <summary>
/// Pure battle-damage assessment: given an <see cref="Effect"/> and a fresh snapshot of entity positions (each
/// tagged with when it was observed), decide whether the action landed. The crucial rule is that only a read
/// taken <b>at or after</b> the effect was issued can confirm or deny it — a stale pre-action position keeps the
/// verdict <see cref="BdaVerdict.Pending"/> until a newer read arrives or the timeout elapses. Clock-free (the
/// caller passes "now"), so it is fully unit-testable.
/// </summary>
public static class Bda
{
    /// <summary>
    /// Assess <paramref name="e"/> against <paramref name="snapshot"/> (target id → its last-known position and
    /// when that was observed) as of <paramref name="now"/>.
    /// </summary>
    public static BdaResult Evaluate(Effect e, IReadOnlyDictionary<string, (Vec3 Pos, DateTime Seen)> snapshot, DateTime now)
    {
        var name = string.IsNullOrWhiteSpace(e.TargetName) ? e.TargetId : e.TargetName;

        if (snapshot.TryGetValue(e.TargetId, out var fix) && fix.Seen >= e.Issued)
        {
            // A read taken after the action — this is the one that can confirm or deny.
            var d = Geo.DistanceCm(fix.Pos, e.ExpectedPosition);
            return d <= e.ToleranceCm
                ? new BdaResult(BdaVerdict.Confirmed, $"{name} is at the destination ({Meters(d)} off).")
                : new BdaResult(BdaVerdict.Failed, $"{name} is {Meters(d)} from the destination.");
        }

        // No confirming read yet (target absent, or only a pre-action fix).
        if (now - e.Issued >= e.Timeout)
            return new BdaResult(BdaVerdict.Expired, $"No confirming read for {name} within {(int)e.Timeout.TotalSeconds}s.");
        return new BdaResult(BdaVerdict.Pending, $"Waiting for {name}'s next position…");
    }

    private static string Meters(double cm) => $"{cm / 100.0:0.#} m";
}
