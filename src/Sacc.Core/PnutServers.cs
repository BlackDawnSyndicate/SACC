using Sacc.Core.Model;

namespace Sacc.Core;

/// <summary>
/// A saved PNUT server, like a saved session in PuTTY: a nickname plus the channel to read, the webhook to post through,
/// and an optional read-only bot token. Blank fields fall back to the build's built-in server, so a saved entry can
/// carry only what it needs.
/// </summary>
public sealed class PnutServer
{
    /// <summary>The name you pick it by. Unique (case-insensitive) within the saved list.</summary>
    public string Nickname { get; set; } = "";
    /// <summary>The character or friendly name your broadcasts show on this server, the name players will expect. Blank =
    /// the name in your general sharing settings.</summary>
    public string DisplayName { get; set; } = "";
    /// <summary>The Discord channel id the server's locations live in. Blank = the built-in channel.</summary>
    public string ChannelId { get; set; } = "";
    /// <summary>The post-only webhook URL your position is posted through. Blank = the built-in webhook.</summary>
    public string WebhookUrl { get; set; } = "";
    /// <summary>The read-only bot token. Blank = the built-in bot. Stored in your profile file, as the existing own-bot token is.</summary>
    public string BotToken { get; set; } = "";
}

/// <summary>
/// Pure rules for the saved PNUT server list: validating an entry, saving it into the list, and migrating the connection
/// a user typed before saved servers existed. The UI and the Discord transport live in the app.
/// </summary>
public static class PnutServerList
{
    /// <summary>The name shown for the built-in server (the build's baked "built cert"). It is never stored as an entry.</summary>
    public const string BuiltInName = "Blood, Sweat, & Tears (default)";

    /// <summary>The longest nickname accepted.</summary>
    public const int MaxNicknameLength = 40;

    /// <summary>The longest character name accepted on a saved server.</summary>
    public const int MaxDisplayNameLength = 32;

    /// <summary>The name a broadcast carries: the selected saved server's character name when it has one, otherwise
    /// the general sharing name, otherwise "Player".</summary>
    public static string DisplayNameFor(PnutServer? active, string? generalName)
    {
        var fromServer = (active?.DisplayName ?? "").Trim();
        if (fromServer.Length > 0) return fromServer;
        var general = (generalName ?? "").Trim();
        return general.Length > 0 ? general : "Player";
    }

    private const string WebhookPrefixA = "https://discord.com/api/webhooks/";
    private const string WebhookPrefixB = "https://discordapp.com/api/webhooks/";

    /// <summary>Checks an entry before it is saved. Returns null when it is valid, or the reason it is not.</summary>
    /// <param name="entry">The entry as typed.</param>
    /// <param name="list">The saved list it would join.</param>
    /// <param name="replacing">The nickname of the entry being edited, or null when this is a new server.</param>
    public static string? Validate(PnutServer entry, IEnumerable<PnutServer> list, string? replacing)
    {
        var nick = (entry.Nickname ?? "").Trim();
        if (nick.Length == 0) return "Give the server a nickname.";
        if (nick.Length > MaxNicknameLength) return $"The nickname is longer than {MaxNicknameLength} characters.";
        if ((entry.DisplayName ?? "").Trim().Length > MaxDisplayNameLength)
            return $"The character name is longer than {MaxDisplayNameLength} characters.";
        if (nick.Equals(BuiltInName, StringComparison.OrdinalIgnoreCase))
            return $"\"{BuiltInName}\" is the name of the built-in server. Pick another nickname.";
        foreach (var other in list)
        {
            if (replacing is not null && other.Nickname.Equals(replacing, StringComparison.OrdinalIgnoreCase)) continue;
            if (other.Nickname.Equals(nick, StringComparison.OrdinalIgnoreCase))
                return $"You already have a server called \"{other.Nickname}\".";
        }

        var channel = (entry.ChannelId ?? "").Trim();
        if (channel.Length > 0 && (channel.Length < 5 || channel.Length > 25 || !channel.All(char.IsAsciiDigit)))
            return "The channel id is the number Discord shows for the channel (digits only). Leave it blank to use the built-in channel.";

        var hook = (entry.WebhookUrl ?? "").Trim();
        if (hook.Length > 0 && !(hook.StartsWith(WebhookPrefixA, StringComparison.Ordinal)
                                 || hook.StartsWith(WebhookPrefixB, StringComparison.Ordinal)))
            return "The webhook must be a Discord webhook URL starting with https://discord.com/api/webhooks/. Leave it blank to use the built-in webhook.";

        return null;
    }

    /// <summary>Adds the entry to the list, or replaces the entry whose nickname is <paramref name="replacing"/>. The
    /// nickname and fields are trimmed. Returns the list for chaining.</summary>
    public static List<PnutServer> Save(List<PnutServer> list, PnutServer entry, string? replacing)
    {
        var clean = new PnutServer
        {
            Nickname = (entry.Nickname ?? "").Trim(),
            DisplayName = (entry.DisplayName ?? "").Trim(),
            ChannelId = (entry.ChannelId ?? "").Trim(),
            WebhookUrl = (entry.WebhookUrl ?? "").Trim(),
            BotToken = (entry.BotToken ?? "").Trim(),
        };
        var at = replacing is null ? -1 : list.FindIndex(s => s.Nickname.Equals(replacing, StringComparison.OrdinalIgnoreCase));
        if (at >= 0) list[at] = clean;
        else list.Add(clean);
        return list;
    }

    /// <summary>The saved entry with this nickname (case-insensitive), or null.</summary>
    public static PnutServer? Find(IEnumerable<PnutServer> list, string? nickname) =>
        string.IsNullOrEmpty(nickname) ? null : list.FirstOrDefault(s => s.Nickname.Equals(nickname, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Before saved servers existed, the connection was typed into the three flat settings. If there are no saved servers
    /// yet and a connection was typed, keep it as one saved server and select it, so nothing changes for that user.
    /// Returns true when it migrated something.
    /// </summary>
    public static bool MigrateFromFlat(Settings p)
    {
        if (p.PnutServers.Count > 0) return false;
        if (string.IsNullOrWhiteSpace(p.ShareChannelId) && string.IsNullOrWhiteSpace(p.ShareWebhookUrl)
            && string.IsNullOrWhiteSpace(p.ShareBotToken)) return false;

        p.PnutServers.Add(new PnutServer
        {
            Nickname = "My server",
            ChannelId = p.ShareChannelId.Trim(),
            WebhookUrl = p.ShareWebhookUrl.Trim(),
            BotToken = p.ShareUseOwnBot ? p.ShareBotToken.Trim() : "",
        });
        p.PnutActiveServer = "My server";
        return true;
    }
}
