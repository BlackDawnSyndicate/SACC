using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Sacc.App.Infrastructure;

/// <summary>A player's verified Discord identity, from signing in.</summary>
public readonly record struct DiscordIdentity(string Id, string Name);

/// <summary>
/// "Log in with Discord" for PNUT, using the OAuth2 Authorization Code grant with PKCE and token-endpoint auth
/// method <c>none</c> — so there is <b>no client secret</b> (Discord documents that any app may exchange a code with
/// an S256 PKCE verifier and <c>client_id</c> alone). The one SACC application's <see cref="ClientId"/> is public and
/// safe to ship. We request only the <c>identify</c> scope, read <c>GET /users/@me</c> once to learn the verified
/// user id + name, and discard the token — we never store it or act as the user.
///
/// The redirect is a loopback URI caught by a short-lived local <see cref="HttpListener"/>. Each candidate below must
/// be registered verbatim as a redirect in the SACC app's OAuth2 settings; we use the first free port.
/// </summary>
public static class DiscordOAuth
{
    /// <summary>
    /// Application ID of the one SACC Discord OAuth app. Public by design (PKCE needs no secret). Paste it from the
    /// developer portal (General Information → Application ID). Login stays disabled while this is empty.
    /// </summary>
    public const string ClientId = ""; // TODO: set to the SACC application's public client id, e.g. "123456789012345678"

    /// <summary>Loopback redirect URIs to try, in order. Register every one of these in the app's OAuth2 settings.</summary>
    public static readonly string[] RedirectCandidates =
    {
        "http://127.0.0.1:53417/pnut/",
        "http://127.0.0.1:53418/pnut/",
        "http://127.0.0.1:53419/pnut/",
    };

    public static bool IsConfigured => ClientId.Length > 0;

    private const string Authorize = "https://discord.com/oauth2/authorize";
    private const string TokenUrl = "https://discord.com/api/oauth2/token";
    private const string MeUrl = "https://discord.com/api/v10/users/@me";

    /// <summary>
    /// Run the full sign-in: open the browser, catch the loopback redirect, exchange the code with PKCE, and return
    /// the verified identity. Throws on failure (bad config, denied consent, timeout) so the caller can show it.
    /// </summary>
    public static async Task<DiscordIdentity> SignInAsync(CancellationToken ct)
    {
        if (!IsConfigured)
            throw new InvalidOperationException("Discord login isn't configured in this build (no client id).");

        var (listener, redirect) = StartListener();
        using var _ = listener;

        var verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url(RandomNumberGenerator.GetBytes(16));

        var authUrl =
            $"{Authorize}?client_id={ClientId}&response_type=code&redirect_uri={Uri.EscapeDataString(redirect)}" +
            $"&scope=identify&state={state}&code_challenge={challenge}&code_challenge_method=S256&prompt=consent";

        Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });

        var code = await WaitForCodeAsync(listener, state, ct);

        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PNUT-SACC (login, 1.0)");

        using var tokenResp = await http.PostAsync(TokenUrl, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = ClientId,
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirect,
            ["code_verifier"] = verifier,
        }), ct);
        if (!tokenResp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Discord token exchange failed: {(int)tokenResp.StatusCode} {tokenResp.ReasonPhrase}");

        using var tokenDoc = JsonDocument.Parse(await tokenResp.Content.ReadAsStringAsync(ct));
        var accessToken = tokenDoc.RootElement.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("No access token returned.");

        using var meReq = new HttpRequestMessage(HttpMethod.Get, MeUrl);
        meReq.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        using var meResp = await http.SendAsync(meReq, ct);
        meResp.EnsureSuccessStatusCode();
        using var me = JsonDocument.Parse(await meResp.Content.ReadAsStringAsync(ct));
        var root = me.RootElement;

        var id = root.GetProperty("id").GetString() ?? "";
        var name = (root.TryGetProperty("global_name", out var g) ? g.GetString() : null)
                   ?? (root.TryGetProperty("username", out var u) ? u.GetString() : null)
                   ?? "Discord user";
        return new DiscordIdentity(id, name);
    }

    private static (HttpListener Listener, string Redirect) StartListener()
    {
        foreach (var redirect in RedirectCandidates)
        {
            var listener = new HttpListener();
            listener.Prefixes.Add(redirect);
            try { listener.Start(); return (listener, redirect); }
            catch (HttpListenerException) { listener.Close(); } // port busy / in use; try the next
        }
        throw new InvalidOperationException("Couldn't open a local port for the Discord sign-in redirect.");
    }

    private static async Task<string> WaitForCodeAsync(HttpListener listener, string state, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        using var reg = timeout.Token.Register(listener.Stop);

        HttpListenerContext ctx;
        try { ctx = await listener.GetContextAsync(); }
        catch (Exception) when (timeout.IsCancellationRequested)
        {
            throw new OperationCanceledException("Discord sign-in timed out or was cancelled.");
        }

        var query = ctx.Request.QueryString;
        var code = query["code"];
        var gotState = query["state"];
        var error = query["error"];

        var ok = error is null && code is not null && string.Equals(gotState, state, StringComparison.Ordinal);
        WriteClosePage(ctx.Response, ok, error);

        if (error is not null) throw new InvalidOperationException($"Discord sign-in was denied: {error}");
        if (code is null) throw new InvalidOperationException("Discord sign-in returned no code.");
        if (!string.Equals(gotState, state, StringComparison.Ordinal))
            throw new InvalidOperationException("Discord sign-in state mismatch (possible interference); try again.");
        return code;
    }

    private static void WriteClosePage(HttpListenerResponse resp, bool ok, string? error)
    {
        var msg = ok ? "Signed in to PNUT. You can close this tab." : $"Sign-in failed ({error}). You can close this tab.";
        var html = $"<!doctype html><meta charset=utf-8><title>PNUT</title><body style=\"font-family:sans-serif;padding:3em;text-align:center\"><h2>{msg}</h2></body>";
        var bytes = Encoding.UTF8.GetBytes(html);
        resp.ContentType = "text/html; charset=utf-8";
        resp.ContentLength64 = bytes.Length;
        try { resp.OutputStream.Write(bytes); resp.OutputStream.Close(); } catch { /* best effort */ }
    }

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
