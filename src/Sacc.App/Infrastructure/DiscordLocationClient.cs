using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Sacc.Core;

namespace Sacc.App.Infrastructure;

/// <summary>
/// The Discord transport for PNUT location sharing. No server of ours is involved: each client talks straight to
/// Discord's REST API with a bot token (shared within a trusted group) and one channel. We keep a single message of
/// our own that we edit with our latest position (so the channel isn't spammed), and read the channel to see others'.
/// Bot token only — never user-account automation (Discord ToS).
/// </summary>
public sealed class DiscordLocationClient
{
    private readonly HttpClient _http = new() { BaseAddress = new Uri("https://discord.com/api/v10/") };
    private string _channel = "";
    private string? _myMessageId;

    public DiscordLocationClient() =>
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PNUT-SACC (location-share, 1.0)");

    public bool IsConfigured => _http.DefaultRequestHeaders.Authorization != null && _channel.Length > 0;

    /// <summary>Set the bot token and channel id. Clears the cached message id so the next report posts a fresh message.</summary>
    public void Configure(string? token, string? channelId)
    {
        token = token?.Trim();
        _channel = channelId?.Trim() ?? "";
        _myMessageId = null;
        _http.DefaultRequestHeaders.Authorization =
            string.IsNullOrEmpty(token) ? null : new AuthenticationHeaderValue("Bot", token);
    }

    /// <summary>Post (first time) or edit our single position message with the given location.</summary>
    public async Task UpsertAsync(SharedLocation loc, CancellationToken ct)
    {
        if (!IsConfigured) return;
        var body = new { content = LocationShare.Encode(loc) };

        if (_myMessageId != null)
        {
            using var edit = await _http.PatchAsJsonAsync($"channels/{_channel}/messages/{_myMessageId}", body, ct);
            if (edit.StatusCode == HttpStatusCode.NotFound) _myMessageId = null; // our message was deleted; repost below
            else { edit.EnsureSuccessStatusCode(); return; }
        }

        using var post = await _http.PostAsJsonAsync($"channels/{_channel}/messages", body, ct);
        post.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await post.Content.ReadAsStringAsync(ct));
        if (doc.RootElement.TryGetProperty("id", out var id)) _myMessageId = id.GetString();
    }

    /// <summary>Read recent channel messages and return the latest position per player (ours included).</summary>
    public async Task<IReadOnlyList<SharedLocation>> FetchAsync(CancellationToken ct)
    {
        if (!IsConfigured) return Array.Empty<SharedLocation>();
        using var resp = await _http.GetAsync($"channels/{_channel}/messages?limit=100", ct);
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

    /// <summary>A quick token/channel check: can we read the channel? Throws on failure (surfaced to the user).</summary>
    public async Task<bool> TestAsync(CancellationToken ct)
    {
        if (!IsConfigured) return false;
        using var resp = await _http.GetAsync($"channels/{_channel}/messages?limit=1", ct);
        resp.EnsureSuccessStatusCode();
        return true;
    }
}
