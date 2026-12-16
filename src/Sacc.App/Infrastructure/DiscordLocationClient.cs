using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Sacc.Core;

namespace Sacc.App.Infrastructure;

/// <summary>
/// The Discord transport for PNUT location sharing, split into two single-purpose, low-privilege credentials so no
/// one credential can both read and write (let alone manage the server):
/// <list type="bullet">
/// <item><b>Read</b> is a bot token invited with only View Channel + Read Message History (no Send, no Manage). It
/// polls the channel to see friends' positions. A leaked read token can only read locations in that one channel.</item>
/// <item><b>Post</b> is a channel webhook URL. It can only post to that one channel — it can't read, delete or manage
/// anything. We keep one webhook message of our own and edit it (no channel spam). A leaked webhook can only spam
/// that channel, and the group regenerates it in a click.</item>
/// </list>
/// No server of ours is involved. Who each message is from is carried in the payload (verified Discord id + SteamID64).
/// </summary>
public sealed class DiscordLocationClient
{
    private readonly HttpClient _read = new() { BaseAddress = new Uri("https://discord.com/api/v10/") };
    private readonly HttpClient _hook = new();
    private string _channel = "";
    private string _webhook = "";
    private string? _myMessageId;
    private DateTimeOffset _backoffUntil = DateTimeOffset.MinValue;

    /// <summary>When Discord has rate-limited us, the UTC time we may resume; null when not throttled. For the status line.</summary>
    public DateTimeOffset? ThrottledUntil =>
        _backoffUntil > DateTimeOffset.UtcNow ? _backoffUntil : null;

    // True while a 429 back-off is in effect — skip this tick's request entirely rather than hammering the limit.
    private bool BackedOff => _backoffUntil > DateTimeOffset.UtcNow;

    // On a 429, park requests until the Retry-After window passes (header is seconds; default to a conservative 5 s),
    // and report it handled so the caller skips this tick instead of surfacing an error. Any other failure is real.
    private bool HandleThrottle(HttpResponseMessage resp)
    {
        if (resp.StatusCode != HttpStatusCode.TooManyRequests) return false;
        var retry = resp.Headers.RetryAfter?.Delta
            ?? (double.TryParse(resp.Headers.RetryAfter?.ToString(), out var secs) ? TimeSpan.FromSeconds(secs) : (TimeSpan?)null)
            ?? TimeSpan.FromSeconds(5);
        _backoffUntil = DateTimeOffset.UtcNow + retry;
        return true;
    }

    public DiscordLocationClient()
    {
        _read.DefaultRequestHeaders.UserAgent.ParseAdd("PNUT-SACC (location-share, 1.0)");
        _hook.DefaultRequestHeaders.UserAgent.ParseAdd("PNUT-SACC (location-share, 1.0)");
    }

    /// <summary>We can read friends' positions (bot token + channel set).</summary>
    public bool CanRead => _read.DefaultRequestHeaders.Authorization != null && _channel.Length > 0;
    /// <summary>We can post our own position (a channel webhook URL is set).</summary>
    public bool CanPost => _webhook.Length > 0;
    /// <summary>The channel id currently configured for reading (after built-in fallback), for diagnostics.</summary>
    public string ChannelId => _channel;
    /// <summary>Reading is the baseline the share loop needs; broadcasting additionally needs <see cref="CanPost"/>.</summary>
    public bool IsConfigured => CanRead;

    /// <summary>Set the read-only bot token, the channel id to read, and the post-only webhook URL. Forgets our last message id.</summary>
    public void Configure(string? botToken, string? channelId, string? webhookUrl)
    {
        botToken = botToken?.Trim();
        _channel = channelId?.Trim() ?? "";
        _webhook = webhookUrl?.Trim() ?? "";
        _myMessageId = null;
        _read.DefaultRequestHeaders.Authorization =
            string.IsNullOrEmpty(botToken) ? null : new AuthenticationHeaderValue("Bot", botToken);
    }

    /// <summary>Post (first time) or edit our single webhook message with the given location. No webhook = no-op.</summary>
    public async Task UpsertAsync(SharedLocation loc, CancellationToken ct)
    {
        if (!CanPost || BackedOff) return;
        var name = string.IsNullOrWhiteSpace(loc.Name) ? "PNUT" : loc.Name;
        var body = new { content = LocationShare.Encode(loc), username = name, allowed_mentions = new { parse = Array.Empty<string>() } };

        if (_myMessageId != null)
        {
            using var edit = await _hook.PatchAsJsonAsync($"{_webhook}/messages/{_myMessageId}", new { content = body.content }, ct);
            if (HandleThrottle(edit)) return;
            if (edit.StatusCode == HttpStatusCode.NotFound) _myMessageId = null; // our message was deleted; repost below
            else { edit.EnsureSuccessStatusCode(); return; }
        }

        // wait=true makes Discord return the created message so we can edit it next time instead of posting anew.
        using var post = await _hook.PostAsJsonAsync($"{_webhook}?wait=true", body, ct);
        if (HandleThrottle(post)) return;
        post.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await post.Content.ReadAsStringAsync(ct));
        if (doc.RootElement.TryGetProperty("id", out var id)) _myMessageId = id.GetString();
    }

    /// <summary>Read recent channel messages and return the latest position per player (ours included). Returns null
    /// when we're skipping this tick under a rate-limit back-off, so the caller keeps the last positions on the map
    /// rather than clearing them.</summary>
    public async Task<IReadOnlyList<SharedLocation>?> FetchAsync(CancellationToken ct)
    {
        if (!CanRead) return Array.Empty<SharedLocation>();
        if (BackedOff) return null;
        using var resp = await _read.GetAsync($"channels/{_channel}/messages?limit=100", ct);
        if (HandleThrottle(resp)) return null;
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var latest = new Dictionary<string, SharedLocation>(StringComparer.Ordinal);
        foreach (var m in doc.RootElement.EnumerateArray())
        {
            if (!m.TryGetProperty("content", out var c) || c.GetString() is not { } content) continue;
            if (LocationShare.TryParse(content) is not { } loc) continue;
            if (!latest.TryGetValue(loc.Id, out var prev) || loc.Updated > prev.Updated) latest[loc.Id] = loc;
        }

        return latest.Values.ToList();
    }

    /// <summary>
    /// Diagnostic: post a one-off, visible plain message through the webhook — not our tracked location message — so
    /// the user can confirm in Discord that posting reaches the channel. Throws on failure (no webhook, or HTTP error).
    /// </summary>
    public async Task PingAsync(string content, CancellationToken ct = default)
    {
        if (!CanPost) throw new InvalidOperationException("No webhook URL is set.");
        var body = new { content, allowed_mentions = new { parse = Array.Empty<string>() } };
        using var post = await _hook.PostAsJsonAsync(_webhook, body, ct);
        post.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Diagnostic: the channel id this webhook actually posts to (from GET on the webhook), or null when no webhook is
    /// set. Lets us catch the common mistake of a webhook that posts to a different channel than the bot reads.
    /// </summary>
    public async Task<string?> WebhookChannelIdAsync(CancellationToken ct = default)
    {
        if (!CanPost) return null;
        using var resp = await _hook.GetAsync(_webhook, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.TryGetProperty("channel_id", out var c) ? c.GetString() : null;
    }

    /// <summary>
    /// Diagnostic: how many recent messages the bot can see in the channel, how many are PNUT location pings, and from
    /// how many distinct players — i.e. whether any historic data is visible. Throws on failure.
    /// </summary>
    public async Task<(int messages, int locations, int players)> ReadDiagnosticsAsync(CancellationToken ct = default)
    {
        if (!CanRead) throw new InvalidOperationException("No read bot token or channel id is set.");
        using var resp = await _read.GetAsync($"channels/{_channel}/messages?limit=100", ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var messages = 0;
        var locations = 0;
        var players = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in doc.RootElement.EnumerateArray())
        {
            messages++;
            if (m.TryGetProperty("content", out var c) && c.GetString() is { } content
                && LocationShare.TryParse(content) is { } loc) { locations++; players.Add(loc.Id); }
        }
        return (messages, locations, players.Count);
    }

    /// <summary>Check both halves: can the bot read the channel, and (if set) is the webhook URL valid? Throws on failure.</summary>
    public async Task TestAsync(CancellationToken ct)
    {
        if (CanRead)
        {
            using var resp = await _read.GetAsync($"channels/{_channel}/messages?limit=1", ct);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"read bot: {(int)resp.StatusCode} {resp.ReasonPhrase}");
        }
        if (CanPost)
        {
            // GET on a webhook URL validates it without posting anything.
            using var resp = await _hook.GetAsync(_webhook, ct);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"webhook: {(int)resp.StatusCode} {resp.ReasonPhrase}");
        }
    }
}
