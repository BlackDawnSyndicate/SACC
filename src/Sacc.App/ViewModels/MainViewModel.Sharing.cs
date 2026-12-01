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

    public string ShareName
    {
        get => Settings.ShareName;
        set { if (Settings.ShareName == value) return; Settings.ShareName = value ?? ""; Raise(); Save(); }
    }

    private string _shareStatus = "Location sharing is off.";
    public string ShareStatus { get => _shareStatus; private set => Set(ref _shareStatus, value); }

    private ICommand? _testShare;
    public ICommand TestShareCommand => _testShare ??= new AsyncCommand(async () =>
    {
        ConfigureShare();
        if (!_share.IsConfigured) { ShareStatus = "Enter the bot token and channel id first."; return; }
        try { await _share.TestAsync(default); ShareStatus = "Connected to the Discord channel."; }
        catch (Exception ex) { ShareStatus = $"Couldn't reach the channel: {ex.Message}"; }
    });

    /// <summary>Called from the ctor once settings are loaded: ensure an id/name and start sharing if it was on.</summary>
    private void InitSharing()
    {
        if (string.IsNullOrEmpty(Settings.ShareId)) { Settings.ShareId = Guid.NewGuid().ToString("N"); Save(); }
        if (string.IsNullOrWhiteSpace(Settings.ShareName)) Settings.ShareName = Environment.UserName;
        ConfigureShare();
        if (Settings.ShareEnabled) ApplySharing();
    }

    private void ConfigureShare() => _share.Configure(Settings.ShareBotToken, Settings.ShareChannelId);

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
                    Id = Settings.ShareId,
                    Name = string.IsNullOrWhiteSpace(Settings.ShareName) ? "Player" : Settings.ShareName,
                    X = p.X, Y = p.Y, Z = p.Z,
                    Updated = DateTimeOffset.UtcNow,
                };
                await _share.UpsertAsync(me, default);
            }

            var all = await _share.FetchAsync(default);
            var now = DateTimeOffset.UtcNow;
            SharedLocations = all.Where(l => l.Id != Settings.ShareId && !l.IsStale(now, ShareStale)).ToList();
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
