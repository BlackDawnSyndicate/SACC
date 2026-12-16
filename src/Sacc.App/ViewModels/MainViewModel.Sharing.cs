using System.Windows.Input;
using System.Windows.Threading;
using Sacc.App.Infrastructure;
using Sacc.App.Map;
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
    private readonly IdentityLedger _ledger = new();
    private readonly DepartureTracker _departures = new();
    private readonly ShareAlertTracker _alerts = new();
    private DispatcherTimer? _shareTimer;
    private bool _shareBusy;
    private SteamUser? _steam;

    /// <summary>Friends' positions with a suspicion flag, for the map (red = looks like multi-accounting/impersonation).</summary>
    public IReadOnlyList<SharedMarker> SharedMarkers { get; private set; } = Array.Empty<SharedMarker>();

    /// <summary>The identity sightings ledger for the Watch tab (newest first); refreshed as sharing observes combos.</summary>
    public IReadOnlyList<IdentitySighting> Sightings { get; private set; } = Array.Empty<IdentitySighting>();
    /// <summary>Raised when <see cref="Sightings"/> changes, so the Watch grid refreshes.</summary>
    public event Action? SightingsChanged;

    public bool ShareHighlightSuspicious
    {
        get => Settings.ShareHighlightSuspicious;
        set { if (Settings.ShareHighlightSuspicious == value) return; Settings.ShareHighlightSuspicious = value; Raise(); Save(); _ = ShareTickAsync(); }
    }

    /// <summary>How long a friend's last ping lingers on the map, in seconds. 0 = never expire (keep until a newer ping replaces it).</summary>
    public int ShareStaleSeconds
    {
        get => Settings.ShareStaleSeconds;
        set
        {
            var v = value < 0 ? 0 : value;
            if (Settings.ShareStaleSeconds == v) return;
            Settings.ShareStaleSeconds = v;
            Raise(); Save(); _ = ShareTickAsync();
        }
    }

    private ICommand? _purgeSightings;
    public ICommand PurgeSightingsCommand => _purgeSightings ??= new RelayCommand(() =>
    {
        _ledger.Clear();
        _profile.IdentitySightings.Clear();
        Save();
        Sightings = Array.Empty<IdentitySighting>();
        Raise(nameof(Sightings));
        SightingsChanged?.Invoke();
    });

    /// <summary>Your last known position (world cm), fed from the window's clipboard pipeline; broadcast when enabled.</summary>
    private Vec3? _currentPosition;
    public Vec3? CurrentPosition
    {
        get => _currentPosition;
        set
        {
            _currentPosition = value;
            if (value is { } p) RecordSelf(p);   // SACC-as-sensor: your own track goes into the historian too
            if (SelectedCommand != null) UpdatePreview();   // a custom command's "Will send" follows your position
        }
    }

    /// <summary>Friends' latest shared positions (you excluded, stale ones dropped). The map renders these.</summary>
    public IReadOnlyList<SharedLocation> SharedLocations { get; private set; } = Array.Empty<SharedLocation>();
    /// <summary>Raised when <see cref="SharedLocations"/> changes, so the window can push them onto the map.</summary>
    public event Action? SharedLocationsChanged;

    /// <summary>Raised once per friend who stops broadcasting: a final "stopped"/"closed" broadcast, or an inferred timeout.</summary>
    public event Action<Departure>? FriendDeparted;

    /// <summary>Raised for each shared-locations event worth a chime (friend online/offline, imposter, Mayday, Need a Ride).</summary>
    public event Action<ShareAlert>? ShareAlerted;

    public bool ShareEnabled
    {
        get => Settings.ShareEnabled;
        set
        {
            if (Settings.ShareEnabled == value) return;
            var wasBroadcasting = Settings.ShareEnabled && Settings.ShareBroadcast;
            Settings.ShareEnabled = value; Raise(); Save();
            if (!value && wasBroadcasting) _ = BroadcastDepartureAsync(DepartReason.Stopped);
            ApplySharing();
        }
    }

    public bool ShareBroadcast
    {
        get => Settings.ShareBroadcast;
        set
        {
            if (Settings.ShareBroadcast == value) return;
            var wasBroadcasting = Settings.ShareEnabled && Settings.ShareBroadcast;
            Settings.ShareBroadcast = value; Raise(); Save();
            if (!value && wasBroadcasting) _ = BroadcastDepartureAsync(DepartReason.Stopped);
        }
    }

    /// <summary>Whether a built-in generic SACC bot is baked into this build (so the built-in-bot option can be offered).</summary>
    public bool BuiltInBotAvailable => DiscordDefaults.HasBakedToken;

    /// <summary>Use your own read bot token instead of the built-in SACC bot (recommended for PvP / shared servers).</summary>
    public bool ShareUseOwnBot
    {
        get => Settings.ShareUseOwnBot;
        set
        {
            if (Settings.ShareUseOwnBot == value) return;
            Settings.ShareUseOwnBot = value;
            Raise(); Raise(nameof(ShareUsingBuiltInTransport)); Raise(nameof(ShareTransportSummary));
            Save(); ConfigureShare();
        }
    }

    public string ShareBotToken
    {
        get => Settings.ShareBotToken;
        set { if (Settings.ShareBotToken == value) return; Settings.ShareBotToken = value ?? ""; Raise(); Save(); ConfigureShare(); }
    }

    /// <summary>One line on which read path is active, for the settings panel.</summary>
    public string ShareTransportSummary => ShareUseOwnBot
        ? "Reading with your own bot token."
        : BuiltInBotAvailable
            ? "Reading with the built-in SACC bot — your server owner must invite it to the one locations channel only."
            : "This build has no built-in bot. Turn on \"use my own bot\" and paste a read bot token below.";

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

    /// <summary>Your broadcast status message, clamped to <see cref="LocationShare.MaxStatusBytes"/> bytes.</summary>
    public string ShareStatusMessage
    {
        get => Settings.ShareStatusMessage;
        set
        {
            var v = LocationShare.ClampStatus(value);
            if (Settings.ShareStatusMessage == v) return;
            Settings.ShareStatusMessage = v; Raise(); Save();
        }
    }

    /// <summary>Show every friend's status as a map flag (12-char preview), not only on click.</summary>
    public bool ShareShowMessageFlags
    {
        get => Settings.ShareShowMessageFlags;
        set { if (Settings.ShareShowMessageFlags == value) return; Settings.ShareShowMessageFlags = value; Raise(); Save(); SharedLocationsChanged?.Invoke(); }
    }

    /// <summary>Settings: show sharers whose broadcast has no valid version and build hash. Off by default (they are hidden).</summary>
    public bool ShareAcceptUnverified
    {
        get => Settings.ShareAcceptUnverified;
        set { if (Settings.ShareAcceptUnverified == value) return; Settings.ShareAcceptUnverified = value; Raise(); Save(); }
    }

    /// <summary>The preset status choices shown in the dropdown (None / MAYDAY! / Need a Ride).</summary>
    public IReadOnlyList<ShareStatusPreset> StatusPresets => ShareStatusPresets.All;

    /// <summary>Your broadcast status tag. Picking a distress preset also fills the matching default message text.</summary>
    public ShareStatusTag ShareStatusTag
    {
        get => Settings.ShareStatusTag;
        set
        {
            if (Settings.ShareStatusTag == value) return;
            Settings.ShareStatusTag = value;
            // Picking Mayday / Need a Ride fills its canonical message so the flag reads right; None leaves custom text.
            if (value != ShareStatusTag.None) ShareStatusMessage = ShareStatusPresets.For(value).Message;
            Raise(); Save(); _ = ShareTickAsync();
        }
    }

    /// <summary>Whether broadcasting uses the build's shared built-in webhook (so the update interval is floored higher).</summary>
    public bool ShareUsingSharedWebhook =>
        string.IsNullOrWhiteSpace(Settings.ShareWebhookUrl) && DiscordDefaults.HasBakedWebhook;

    /// <summary>The actual interval the timer runs at: the saved value, clamped to the safe range for the webhook in use.</summary>
    public int EffectiveShareIntervalSeconds =>
        ShareRate.Clamp(Settings.ShareIntervalSeconds, ShareUsingSharedWebhook);

    /// <summary>Seconds between sharing updates (broadcast + poll). Stored as typed; the live timer uses the clamped value.</summary>
    public int ShareIntervalSeconds
    {
        get => Settings.ShareIntervalSeconds;
        set
        {
            if (Settings.ShareIntervalSeconds == value) return;
            Settings.ShareIntervalSeconds = value;
            Raise(); Raise(nameof(EffectiveShareIntervalSeconds)); Raise(nameof(ShareIntervalHint)); Save();
            if (_shareTimer != null) _shareTimer.Interval = TimeSpan.FromSeconds(EffectiveShareIntervalSeconds);
        }
    }

    /// <summary>A one-line explanation of the interval floor in effect, for the settings panel.</summary>
    public string ShareIntervalHint
    {
        get
        {
            var eff = EffectiveShareIntervalSeconds;
            var floored = eff != Math.Max(Settings.ShareIntervalSeconds, 1);
            return ShareUsingSharedWebhook
                ? $"Using the built-in shared webhook: updates no faster than every {ShareRate.SharedWebhookMinSeconds}s so a whole crew fits its rate limit"
                  + (floored ? $" (your {Settings.ShareIntervalSeconds}s raised to {eff}s)." : $" — running every {eff}s.")
                : $"Using your own webhook: can go as fast as every {ShareRate.OwnWebhookMinSeconds}s"
                  + (floored ? $" (your {Settings.ShareIntervalSeconds}s clamped to {eff}s)." : $" — running every {eff}s.");
        }
    }

    // --- Alert chimes (gentle sounds for shared-locations events) -----------------------------------------------
    public bool ShareSoundsEnabled
    {
        get => Settings.ShareSoundsEnabled;
        set { if (Settings.ShareSoundsEnabled == value) return; Settings.ShareSoundsEnabled = value; Raise(); Save(); }
    }
    public bool ShareSoundOnline
    {
        get => Settings.ShareSoundOnline;
        set { if (Settings.ShareSoundOnline == value) return; Settings.ShareSoundOnline = value; Raise(); Save(); }
    }
    public bool ShareSoundOffline
    {
        get => Settings.ShareSoundOffline;
        set { if (Settings.ShareSoundOffline == value) return; Settings.ShareSoundOffline = value; Raise(); Save(); }
    }
    public bool ShareSoundImposter
    {
        get => Settings.ShareSoundImposter;
        set { if (Settings.ShareSoundImposter == value) return; Settings.ShareSoundImposter = value; Raise(); Save(); }
    }
    public bool ShareSoundDistress
    {
        get => Settings.ShareSoundDistress;
        set { if (Settings.ShareSoundDistress == value) return; Settings.ShareSoundDistress = value; Raise(); Save(); }
    }

    /// <summary>Whether a given alert should chime now, honouring the master switch and the per-category mute.</summary>
    public bool ShouldChime(ShareAlert alert) => Settings.ShareSoundsEnabled && alert switch
    {
        ShareAlert.FriendOnline => Settings.ShareSoundOnline,
        ShareAlert.FriendOffline => Settings.ShareSoundOffline,
        ShareAlert.Imposter => Settings.ShareSoundImposter,
        ShareAlert.Mayday or ShareAlert.NeedRide => Settings.ShareSoundDistress,
        _ => false,
    };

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

    private ICommand? _diagShare;
    /// <summary>
    /// A hands-on diagnostic that proves each half of the pipe separately: if a webhook is set, it posts a visible
    /// "ping" so you can see posting reach Discord (and flags when the webhook's channel isn't your Channel id); if a
    /// bot token + channel are set, it reads the channel and reports how much location history the bot can see.
    /// </summary>
    public ICommand DiagnoseShareCommand => _diagShare ??= new AsyncCommand(async () =>
    {
        ConfigureShare();
        var lines = new List<string>();

        // POST half: send a real, visible ping through the webhook, and check where that webhook actually posts.
        if (_share.CanPost)
        {
            try
            {
                var hookChannel = await _share.WebhookChannelIdAsync();
                var who = PnutServerList.DisplayNameFor(ActivePnutServer, Settings.ShareName);
                await _share.PingAsync($"SACC diagnostic ping from {who} at {DateTime.Now:HH:mm:ss}");
                var want = _share.ChannelId;
                lines.Add(!string.IsNullOrEmpty(hookChannel) && !string.IsNullOrEmpty(want) && hookChannel != want
                    ? $"POST OK — ping sent, but this webhook posts to channel {hookChannel}, not your Channel id {want}. Your posts land in a different channel than you read, so no one here sees you."
                    : "POST OK — ping sent through the webhook. Check the Discord channel; you should see it.");
            }
            catch (Exception ex) { lines.Add($"POST FAILED — the webhook didn't accept a post: {ex.Message}"); }
        }
        else lines.Add("POST skipped — no webhook URL is set, so broadcasting is off.");

        // READ half: read the channel with the bot token and report whether any history is visible.
        if (_share.CanRead)
        {
            try
            {
                var (messages, locations, players) = await _share.ReadDiagnosticsAsync();
                lines.Add(messages == 0
                    ? "READ OK — connected, but the bot sees no messages in this channel yet."
                    : $"READ OK — the bot sees {messages} recent message(s): {locations} location ping(s) from {players} player(s).");
            }
            catch (Exception ex)
            {
                lines.Add($"READ FAILED — {ex.Message}  (401 = wrong bot token, 403 = bot not invited to the channel, 404 = wrong Channel id).");
            }
        }
        else lines.Add("READ skipped — no bot token or Channel id is set.");

        ShareStatus = string.Join("\n", lines);
    });

    /// <summary>Called from the ctor once settings are loaded: ensure an id/name and start sharing if it was on.</summary>
    private void InitSharing()
    {
        if (string.IsNullOrEmpty(Settings.ShareId)) { Settings.ShareId = Guid.NewGuid().ToString("N"); Save(); }
        // Migration: a saved bot token from before the built-in/own-bot split means the user was running their own bot.
        if (!Settings.ShareUseOwnBot && !string.IsNullOrWhiteSpace(Settings.ShareBotToken)) { Settings.ShareUseOwnBot = true; Save(); }
        _ledger.Load(_profile.IdentitySightings);
        _ledger.FlagConflicts();
        Sightings = _ledger.Snapshot();
        _steam = SteamIdentity.Detect();
        if (string.IsNullOrWhiteSpace(Settings.ShareName))
            Settings.ShareName = Settings.ShareDiscordName is { Length: > 0 } dn ? dn : _steam?.PersonaName ?? Environment.UserName;
        ConfigureShare();
        if (Settings.ShareEnabled) ApplySharing();
    }

    // The read bot token: your own when you've chosen "use my own bot", otherwise the build's baked generic SACC bot.
    // Channel id + webhook are per-server: the user's value wins, else fall back to a baked default (private-crew builds).
    private static string OrBaked(string setting, string baked) => string.IsNullOrWhiteSpace(setting) ? baked : setting;
    private void ConfigureShare() => _share.Configure(
        ShareUseOwnBot ? Settings.ShareBotToken : DiscordDefaults.BotToken,
        OrBaked(Settings.ShareChannelId, DiscordDefaults.ChannelId),
        OrBaked(Settings.ShareWebhookUrl, DiscordDefaults.WebhookUrl));

    /// <summary>True when the active read connection is the built-in SACC bot (the user hasn't switched to their own).</summary>
    public bool ShareUsingBuiltInTransport => !ShareUseOwnBot && BuiltInBotAvailable;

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
            SharedMarkers = Array.Empty<SharedMarker>();
            SharedLocationsChanged?.Invoke();
            ShareStatus = Settings.ShareEnabled ? "Enter the bot token and channel id to share." : "Location sharing is off.";
        }
    }

    private DispatcherTimer CreateShareTimer()
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(EffectiveShareIntervalSeconds) };
        t.Tick += async (_, _) => await ShareTickAsync();
        return t;
    }

    /// <summary>Wrap a friend's position with a suspicion verdict: ledger conflicts, plus (admin) display-name vs character name.</summary>
    private SharedMarker BuildMarker(SharedLocation loc)
    {
        if (!Settings.ShareHighlightSuspicious) return new SharedMarker(loc, false, null);
        var reasons = new List<string>();
        if (_ledger.IsFlagged(loc.SteamId, loc.Name, loc.DiscordId))
            reasons.Add("conflicting identity combos");
        if (IsAdminEdition && !string.IsNullOrEmpty(loc.SteamId) && RealNameFor(loc.SteamId) is { } real
            && !string.Equals(loc.Name?.Trim(), real.Trim(), StringComparison.OrdinalIgnoreCase))
            reasons.Add($"display name ≠ character '{real}'");
        return reasons.Count > 0 ? new SharedMarker(loc, true, string.Join("; ", reasons)) : new SharedMarker(loc, false, null);
    }

    /// <summary>The known in-game character name for a SteamID64, from the admin player database; null if unknown (we don't check against the Steam platform name).</summary>
    private string? RealNameFor(string steamId)
    {
        var p = _profile.Players.FirstOrDefault(x => x.SteamId == steamId);
        return string.IsNullOrWhiteSpace(p?.Nickname) ? null : p.Nickname;
    }

    /// <summary>
    /// Post a final "last broadcast" carrying why we're leaving (<see cref="DepartReason.Stopped"/> when sharing is
    /// turned off, <see cref="DepartReason.Closed"/> on app exit). Edits our single webhook message, so watchers read
    /// the reason and announce it; best-effort — a failure to reach Discord on the way out is swallowed.
    /// </summary>
    private async Task BroadcastDepartureAsync(DepartReason reason, CancellationToken ct = default)
    {
        if (!_share.CanPost) return;
        var p = CurrentPosition ?? default;
        var bye = new SharedLocation
        {
            Id = ResolveShareId(),
            Name = PnutServerList.DisplayNameFor(ActivePnutServer, Settings.ShareName),
            SteamId = ShareSteamId,
            DiscordId = Settings.ShareDiscordId,
            DiscordName = Settings.ShareDiscordName,
            X = p.X, Y = p.Y, Z = p.Z,
            Updated = DateTimeOffset.UtcNow,
            Depart = reason,
            Status = Settings.ShareStatusMessage,
            Tag = Settings.ShareStatusTag,
            Version = BuildIdentity.Version,
            Hash = BuildIdentity.ExeHash,
        };
        try { await _share.UpsertAsync(bye, ct); } catch { /* best effort on the way out */ }
    }

    /// <summary>Called on app exit: if we were broadcasting, post a final "closed the client" broadcast (blocking, briefly).</summary>
    public void BroadcastClosedOnExit()
    {
        if (!(Settings.ShareEnabled && Settings.ShareBroadcast && _share.CanPost)) return;
        try { BroadcastDepartureAsync(DepartReason.Closed).Wait(TimeSpan.FromMilliseconds(1500)); }
        catch { /* best effort on the way out */ }
    }

    private async Task ShareTickAsync()
    {
        if (_shareBusy || !_share.IsConfigured) return;
        _shareBusy = true;
        try
        {
            // Nothing is posted until the first-time sharing question has been answered.
            if (Settings.ShareBroadcast && Settings.ShareSetupDone && CurrentPosition is { } p)
            {
                var me = new SharedLocation
                {
                    Id = ResolveShareId(),
                    Name = PnutServerList.DisplayNameFor(ActivePnutServer, Settings.ShareName),
                    SteamId = ShareSteamId,
                    DiscordId = Settings.ShareDiscordId,
                    DiscordName = Settings.ShareDiscordName,
                    X = p.X, Y = p.Y, Z = p.Z,
                    Updated = DateTimeOffset.UtcNow,
                    Status = Settings.ShareStatusMessage,
                    Tag = Settings.ShareStatusTag,
                    Version = BuildIdentity.Version,
                    Hash = BuildIdentity.ExeHash,
                };
                await _share.UpsertAsync(me, default);
            }

            var fetched = await _share.FetchAsync(default);
            if (fetched is null)   // rate-limited this tick: keep the last positions on the map, say so, try again next tick
            {
                var until = _share.ThrottledUntil;
                ShareStatus = until is { } t
                    ? $"Discord rate-limited us — pausing updates for {Math.Max(1, (int)(t - DateTimeOffset.UtcNow).TotalSeconds)}s."
                    : "Discord rate-limited us — pausing briefly.";
                return;
            }
            var now = DateTimeOffset.UtcNow;
            var mine = ResolveShareId();

            // Verification: by default a sharer whose broadcast states no valid version and build hash is hidden, so
            // unverified claims never reach the map, the alerts or the ledger. Our own position always passes.
            var all = fetched;
            var unverified = 0;
            if (!Settings.ShareAcceptUnverified)
            {
                all = fetched.Where(l => l.Id == mine || l.IsVerified).ToList();
                unverified = fetched.Count - all.Count;
            }

            // Departures: announce once when a friend's broadcast ends — their final "stopped"/"closed" reason, or a
            // timeout inferred from a stale/absent fix. Fed the friends-only view (self excluded), expired kept in.
            var departed = _departures.Update(all.Where(l => l.Id != mine).ToList(), now);
            foreach (var d in departed) { FriendDeparted?.Invoke(d); ShareAlerted?.Invoke(ShareAlert.FriendOffline); }

            // Ledger: record every identity combo we see (ours included), keep the newest, flag collisions.
            var changed = false;
            foreach (var l in all)
                changed |= _ledger.Observe(l.SteamId, l.Name, l.DiscordId, l.DiscordName, now);
            _ledger.FlagConflicts();
            if (changed)
            {
                _profile.IdentitySightings = _ledger.Snapshot();
                Save();
            }
            Sightings = _ledger.Snapshot();
            Raise(nameof(Sightings));
            SightingsChanged?.Invoke();

            SharedLocations = all.Where(l => l.Id != mine && !l.IsExpired(now, Settings.ShareStaleSeconds)).ToList();
            SharedMarkers = SharedLocations.Select(BuildMarker).ToList();
            SharedLocationsChanged?.Invoke();

            // Gentle chimes on transitions: a friend coming online, a new imposter flag, a raised distress tag.
            // (Offline chimes ride with the departures above.) The tracker primes silently on the first tick.
            var suspectIds = SharedMarkers.Where(m => m.Suspect).Select(m => m.Loc.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var a in _alerts.Update(SharedLocations, suspectIds)) ShareAlerted?.Invoke(a);
            RecordSharedPings(SharedLocations);   // anyone whose broadcast we can see is a passive sighting
            var flagged = SharedMarkers.Count(m => m.Suspect);
            var summary = $"Sharing: {SharedLocations.Count} friend(s) on the map"
                + (flagged > 0 ? $" ({flagged} flagged)" : "")
                + (unverified > 0 ? $" ({unverified} unverified hidden)" : "")
                + $" • {(Settings.ShareBroadcast ? "broadcasting" : "watching only")}.";
            // Surface this tick's departures ahead of the summary so they're visible in the sharing panel.
            ShareStatus = departed.Count > 0
                ? string.Join(" • ", departed.Select(d => d.Message)) + " • " + summary
                : summary;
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
