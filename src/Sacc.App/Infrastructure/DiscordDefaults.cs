namespace Sacc.App.Infrastructure;

/// <summary>
/// The group's PNUT transport (read-only bot token, channel id, post-only webhook) baked into the build so players
/// don't have to paste anything. The real values live only in a gitignored <c>DiscordDefaults.local.cs</c> that
/// implements <see cref="Configure"/> — without that file these stay empty and the connection must be entered by hand,
/// so nothing secret is ever committed to the repo.
///
/// These are used only as a <b>fallback</b> when the matching setting is blank; they are never written into a profile.
/// That means rotating the baked values in a new build takes effect immediately, without touching anyone's saved
/// settings, and a player who types their own values still overrides them.
///
/// Security: a read-only token embedded in the shipped binary is extractable by anyone who has the build, so keep it
/// least-privilege — invited with View Channel + Read Message History only, scoped to the one PNUT channel. The worst
/// case if it leaks is reading locations already shared in that channel.
/// </summary>
public static partial class DiscordDefaults
{
    public static string BotToken { get; private set; } = "";
    public static string ChannelId { get; private set; } = "";
    public static string WebhookUrl { get; private set; } = "";

    static DiscordDefaults() => Configure();

    /// <summary>Implemented by the gitignored DiscordDefaults.local.cs to set the baked values; absent ⇒ all empty.</summary>
    static partial void Configure();

    /// <summary>A baked generic SACC bot token is present, so the built-in-bot option is available (the player need not paste a token).</summary>
    public static bool HasBakedToken => BotToken.Length > 0;
    /// <summary>A baked post-only webhook is present (shared by everyone on this build who hasn't set their own) — the update interval is floored higher to protect its shared rate bucket.</summary>
    public static bool HasBakedWebhook => WebhookUrl.Length > 0;
    /// <summary>A baked read path (token + channel) is available, so a player can watch without entering anything.</summary>
    public static bool HasReadTransport => BotToken.Length > 0 && ChannelId.Length > 0;
    public static bool HasAny => BotToken.Length > 0 || ChannelId.Length > 0 || WebhookUrl.Length > 0;
}
