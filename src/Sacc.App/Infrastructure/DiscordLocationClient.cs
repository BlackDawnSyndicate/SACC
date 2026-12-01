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

    public DiscordLocationClient()
    {
        _read.DefaultRequestHeaders.UserAgent.ParseAdd("PNUT-SACC (location-share, 1.0)");
        _hook.DefaultRequestHeaders.UserAgent.ParseAdd("PNUT-SACC (location-share, 1.0)");
    }

    /// <summary>We can read friends' positions (bot token + channel set).</summary>
    public bool CanRead => _read.DefaultRequestHeaders.Authorization != null && _channel.Length > 0;
    /// <summary>We can post our own position (a channel webhook URL is set).</summary>
    public bool CanPost => _webhook.Length > 0;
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
        if (!CanPost) return;
        var name = string.IsNullOrWhiteSpace(loc.Name) ? "PNUT" : loc.Name;
        var body = new { content = LocationShare.Encode(loc), username = name, allowed_mentions = new { parse = Array.Empty<string>() } };

        if (_myMessageId != null)
        {
            using var edit = await _hook.PatchAsJsonAsync($"{_webhook}/messages/{_myMessageId}", new { content = body.content }, ct);
            if (edit.StatusCode == HttpStatusCode.NotFound) _myMessageId = null; // our message was deleted; repost below
            else { edit.EnsureSuccessStatusCode(); return; }
        }

        // wait=true makes Discord return the created message so we can edit it next time instead of posting anew.
        using var post = await _hook.PostAsJsonAsync($"{_webhook}?wait=true", body, ct);
        post.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await post.Content.ReadAsStringAsync(ct));
        if (doc.RootElement.TryGetProperty("id", out var id)) _myMessageId = id.GetString();
    }

    /// <summary>Read recent channel messages and return the latest position per player (ours included).</summary>
    public async Task<IReadOnlyList<SharedLocation>> FetchAsync(CancellationToken ct)
    {
        if (!CanRead) return Array.Empty<SharedLocation>();
        using var resp = await _read.GetAsync($"channels/{_channel}/messages?limit=100", ct);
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
