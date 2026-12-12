namespace Sacc.Core;

/// <summary>
/// The safe bounds on the location-sharing update interval, in seconds. The hard constraint is Discord's webhook
/// edit limit (~30 requests/minute, i.e. one every 2 s, <b>per webhook</b>). On your own webhook that bucket is yours
/// alone, so a short interval is fine; on the build's shared built-in webhook that bucket is split across everyone
/// broadcasting through it, so we floor it higher to leave headroom for a whole crew. Pure, so the policy is unit-tested.
/// </summary>
public static class ShareRate
{
    /// <summary>The default interval when nothing is configured (seconds).</summary>
    public const int DefaultSeconds = 20;
    /// <summary>Floor on your own webhook — each client owns its own ~30/min bucket.</summary>
    public const int OwnWebhookMinSeconds = 5;
    /// <summary>Floor on the shared built-in webhook — the ~30/min bucket is split across the whole crew.</summary>
    public const int SharedWebhookMinSeconds = 15;
    /// <summary>Ceiling, so a fat-fingered value can't silently park sharing for an hour.</summary>
    public const int MaxSeconds = 600;

    /// <summary>The floor that applies given which webhook is in use.</summary>
    public static int MinSeconds(bool sharedWebhook) => sharedWebhook ? SharedWebhookMinSeconds : OwnWebhookMinSeconds;

    /// <summary>Clamp a requested interval to the safe range for the webhook in use (≤0 means "use the default").</summary>
    public static int Clamp(int requestedSeconds, bool sharedWebhook)
    {
        var v = requestedSeconds <= 0 ? DefaultSeconds : requestedSeconds;
        return Math.Clamp(v, MinSeconds(sharedWebhook), MaxSeconds);
    }
}
