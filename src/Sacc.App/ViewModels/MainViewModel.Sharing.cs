using System.Windows.Input;
using System.Windows.Threading;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>
/// PNUT location sharing: over a group's Discord channel, broadcast your own position (opt-in) and watch your friends'.
/// A timer edits your single position message and polls the channel; <see cref="SharedLocations"/> is what the map
/// draws. The transport is <see cref="DiscordLocationClient"/>; this just orchestrates it from the saved settings.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly DiscordLocationClient _share = new();
    private DispatcherTimer? _shareTimer;
    private bool _shareBusy;
    private SteamUser? _steam;
    private const int ShareIntervalSeconds = 20;
    private static readonly TimeSpan ShareStale = TimeSpan.FromMinutes(5);

    /// <summary>Your last known position (world cm), fed from the window's clipboard pipeline; broadcast when enabled.</summary>
    public Vec3? CurrentPosition { get; set; }

    /// <summary>Friends' latest shared positions (you excluded, stale ones dropped). The map renders these.</summary>
    public IReadOnlyList<SharedLocation> SharedLocations { get; private set; } = Array.Empty<SharedLocation>();
    /// <summary>Raised when <see cref="SharedLocations"/> changes, so the window can push them onto the map.</summary>
    public event Action? SharedLocationsChanged;

    public bool ShareEnabled
    {
        get => Settings.ShareEnabled;
        set { if (Settings.ShareEnabled == value) return; Settings.ShareEnabled = value; Raise(); Save(); ApplySharing(); }
    }

    public bool ShareBroadcast
    {
        get => Settings.ShareBroadcast;
        set { if (Settings.ShareBroadcast == value) return; Settings.ShareBroadcast = value; Raise(); Save(); }
    }

    public string ShareBotToken
    {
        get => Settings.ShareBotToken;
        set { if (Settings.ShareBotToken == value) return; Settings.ShareBotToken = value ?? ""; Raise(); Save(); ConfigureShare(); }
    }

    public string ShareChannelId
    {
        get => Settings.ShareChannelId;
        set { if (Settings.ShareChannelId == value) return; Settings.ShareChannelId = value ?? ""; Raise(); Save(); ConfigureShare(); }
    }

    public string ShareWebhookUrl
    {
        get => Settings.ShareWebhookUrl;
        set { if (Settings.ShareWebhookUrl == value) return; Settings.ShareWebhookUrl = value ?? ""; Raise(); Save(); ConfigureShare(); }
    }

    public string ShareName
    {
        get => Settings.ShareName;
        set { if (Settings.ShareName == value) return; Settings.ShareName = value ?? ""; Raise(); Save(); }
    }

    // --- Identity: who a shared marker belongs to ---------------------------------------------------------------

    /// <summary>Whether this build can offer Discord sign-in (a client id is baked in).</summary>
    public bool DiscordLoginAvailable => DiscordOAuth.IsConfigured;
    /// <summary>Whether the player has signed in to Discord (so we have a verified identity).</summary>
    public bool SignedIn => !string.IsNullOrEmpty(Settings.ShareDiscordId);
    /// <summary>The locally-detected SteamID64, or "" if Steam couldn't be read.</summary>
    public string ShareSteamId => _steam?.SteamId64 ?? "";

    /// <summary>A one-line read-out of the identity your shared marker carries, for the settings panel.</summary>
    public string ShareIdentityLabel
    {
        get
        {
            var steam = string.IsNullOrEmpty(ShareSteamId) ? "Steam not detected" : $"Steam {ShareSteamId}";
            return SignedIn
                ? $"Signed in as {Settings.ShareDiscordName} (Discord {Settings.ShareDiscordId}) • {steam}"
                : $"Not signed in — sharing as name only • {steam}";
        }
    }

    /// <summary>
    /// The identity stamped on every position you broadcast, strongest first: verified Discord id, else detected
    /// SteamID64, else a stable per-install guid. Kind-prefixed so the id spaces can never collide.
    /// </summary>
    private string ResolveShareId() =>
        SignedIn ? "d:" + Settings.ShareDiscordId
        : !string.IsNullOrEmpty(ShareSteamId) ? "s:" + ShareSteamId
        : "i:" + Settings.ShareId;

    private ICommand? _signIn;
    public ICommand SignInCommand => _signIn ??= new AsyncCommand(async () =>
    {
        if (!DiscordOAuth.IsConfigured) { ShareStatus = "This build has no Discord login configured."; return; }
        try
        {
            ShareStatus = "Opening Discord sign-in in your browser…";
            var id = await DiscordOAuth.SignInAsync(default);
            Settings.ShareDiscordId = id.Id;
            Settings.ShareDiscordName = id.Name;
            if (string.IsNullOrWhiteSpace(Settings.ShareName)) Settings.ShareName = id.Name;
            Save();
            Raise(nameof(SignedIn)); Raise(nameof(ShareIdentityLabel)); Raise(nameof(ShareName));
            ShareStatus = $"Signed in as {id.Name}.";
        }
        catch (Exception ex) { ShareStatus = $"Sign-in didn't complete: {ex.Message}"; }
    });

    private ICommand? _signOut;
    public ICommand SignOutCommand => _signOut ??= new RelayCommand(() =>
    {
        Settings.ShareDiscordId = "";
        Settings.ShareDiscordName = "";
        Save();
        Raise(nameof(SignedIn)); Raise(nameof(ShareIdentityLabel));
        ShareStatus = "Signed out of Discord.";
    });

    private string _shareStatus = "Location sharing is off.";
    public string ShareStatus { get => _shareStatus; private set => Set(ref _shareStatus, value); }

    private ICommand? _testShare;
    public ICommand TestShareCommand => _testShare ??= new AsyncCommand(async () =>
    {
        ConfigureShare();
        if (!_share.CanRead) { ShareStatus = "Enter the read bot token and channel id first."; return; }
        try
        {
            await _share.TestAsync(default);
            ShareStatus = _share.CanPost
                ? "Connected: reading the channel and the webhook looks good."
                : "Connected for reading. Add a webhook URL to broadcast your own position.";
        }
        catch (Exception ex) { ShareStatus = $"Couldn't reach Discord: {ex.Message}"; }
    });

    /// <summary>Called from the ctor once settings are loaded: ensure an id/name and start sharing if it was on.</summary>
    private void InitSharing()
    {
        if (string.IsNullOrEmpty(Settings.ShareId)) { Settings.ShareId = Guid.NewGuid().ToString("N"); Save(); }
        _steam = SteamIdentity.Detect();
        if (string.IsNullOrWhiteSpace(Settings.ShareName))
            Settings.ShareName = Settings.ShareDiscordName is { Length: > 0 } dn ? dn : _steam?.PersonaName ?? Environment.UserName;
        ConfigureShare();
        if (Settings.ShareEnabled) ApplySharing();
    }

    private void ConfigureShare() => _share.Configure(Settings.ShareBotToken, Settings.ShareChannelId, Settings.ShareWebhookUrl);

    private void ApplySharing()
    {
        if (Settings.ShareEnabled && _share.IsConfigured)
        {
            _shareTimer ??= CreateShareTimer();
            _shareTimer.Start();
            _ = ShareTickAsync();
        }
        else
        {
            _shareTimer?.Stop();
            SharedLocations = Array.Empty<SharedLocation>();
            SharedLocationsChanged?.Invoke();
            ShareStatus = Settings.ShareEnabled ? "Enter the bot token and channel id to share." : "Location sharing is off.";
        }
    }

    private DispatcherTimer CreateShareTimer()
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(ShareIntervalSeconds) };
        t.Tick += async (_, _) => await ShareTickAsync();
        return t;
    }

    private async Task ShareTickAsync()
    {
        if (_shareBusy || !_share.IsConfigured) return;
        _shareBusy = true;
        try
        {
            if (Settings.ShareBroadcast && CurrentPosition is { } p)
            {
                var me = new SharedLocation
                {
                    Id = ResolveShareId(),
                    Name = string.IsNullOrWhiteSpace(Settings.ShareName) ? "Player" : Settings.ShareName,
                    SteamId = ShareSteamId,
                    DiscordId = Settings.ShareDiscordId,
                    X = p.X, Y = p.Y, Z = p.Z,
                    Updated = DateTimeOffset.UtcNow,
                };
                await _share.UpsertAsync(me, default);
            }

            var all = await _share.FetchAsync(default);
            var now = DateTimeOffset.UtcNow;
            var mine = ResolveShareId();
            SharedLocations = all.Where(l => l.Id != mine && !l.IsStale(now, ShareStale)).ToList();
            SharedLocationsChanged?.Invoke();
            ShareStatus = $"Sharing: {SharedLocations.Count} friend(s) on the map • {(Settings.ShareBroadcast ? "broadcasting" : "watching only")}.";
        }
        catch (Exception ex)
        {
            ShareStatus = $"Sharing error: {ex.Message}";
        }
        finally
        {
            _shareBusy = false;
        }
    }
}
