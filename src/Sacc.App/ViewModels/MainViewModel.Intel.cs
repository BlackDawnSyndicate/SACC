using System.IO;
using Sacc.App.Feeds;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Intel;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>
/// SACC as a sensor. Every entity the app reads — players, vehicles, flags from the in-game admin reads, and
/// every shared ping (including your own position) — is recorded into the <see cref="ObservationLog"/>: the
/// durable, edition-scoped collection historian the temporal model and the collection analytics (heat maps,
/// association graphs, pattern-of-life and its breaks) will run on. The bespoke read paths push through a
/// <see cref="FeedRegistry"/> via <see cref="PushFeed"/> so availability is uniform (S-002), and the log is
/// persisted as JSON Lines, appended like <c>tracks.csv</c>. Edition scopes what gets fed in, not this code:
/// admin SACC drives the game reads + sharing; PNUT drives only sharing (own position + readable broadcasts).
/// </summary>
public sealed partial class MainViewModel
{
    private readonly ObservationLog _observations = new();
    private FeedRegistry _feeds = null!;
    private PushFeed? _gameFeed;    // in-game admin reads (players / vehicles / flags) — admin edition only
    private PushFeed? _shareFeed;   // Discord location sharing, incl. your own position — both editions
    private Vec3? _lastSelfRecorded;

    /// <summary>The collection historian — everything SACC has observed this and prior sessions.</summary>
    public ObservationLog Observations => _observations;

    /// <summary>The feed registry, for a uniform present/absent/unreachable status surface.</summary>
    public FeedRegistry Feeds => _feeds;

    private void InitIntel()
    {
        // Load the existing historian BEFORE wiring persistence, so replaying it on load doesn't re-append it.
        try
        {
            if (File.Exists(AppPaths.Observations))
                _observations.AddRange(ObservationStore.Load(File.ReadLines(AppPaths.Observations)).ToList());
        }
        catch (IOException ex) { FileLog.Write("WARN", $"Observation log unreadable: {ex.Message}"); }

        _observations.Appended += PersistObservations;

        _feeds = new FeedRegistry(_observations);
        _gameFeed = new PushFeed("game", "In-game admin reads", () =>
            AppPaths.IsPlayerEdition ? FeedStatus.Absent("Admin reads are off in PNUT mode")
            : GameOk ? FeedStatus.Active(GameStatusText)
            : FeedStatus.Unreachable(GameStatusText));
        _shareFeed = new PushFeed("share", "Location sharing", () =>
            Settings.ShareEnabled
                ? FeedStatus.Active(string.IsNullOrEmpty(ShareStatus) ? "On" : ShareStatus)
                : FeedStatus.Unconfigured("Location sharing is off"));
        _feeds.Add(_gameFeed);
        _feeds.Add(_shareFeed);

        InitTimeline();     // the time-slider span tracks the historian from here on
        InitHeatmap();      // the presence heatmap tracks the historian too
        InitAssociations(); // the link graph tracks the historian too
    }

    private void PersistObservations(IReadOnlyList<Observation> batch)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Root);
            File.AppendAllLines(AppPaths.Observations, batch.Select(ObservationStore.ToLine));
        }
        catch (IOException ex) { FileLog.Write("WARN", $"Observation log unsaved: {ex.Message}"); }
    }

    // ---- recording hooks, called from the existing read / merge paths --------------------------------

    private void RecordPlayers(IReadOnlyList<PlayerRecord> players)
    {
        if (_gameFeed is null || players.Count == 0) return;
        var now = DateTime.UtcNow;
        var obs = new List<Observation>(players.Count);
        foreach (var p in players)
        {
            if (p.SteamId.Length == 0) continue;
            obs.Add(new Observation(EntityKind.Player, p.SteamId, now, p.Location,
                string.IsNullOrWhiteSpace(p.Nickname) ? p.PlatformName : p.Nickname, "game"));
        }
        _gameFeed.Report(obs);
    }

    private void RecordVehicles(IReadOnlyList<VehicleRecord> vehicles)
    {
        if (_gameFeed is null || vehicles.Count == 0) return;
        var now = DateTime.UtcNow;
        var obs = new List<Observation>(vehicles.Count);
        foreach (var v in vehicles)
        {
            if (v.Id.Length == 0) continue;
            obs.Add(new Observation(EntityKind.Vehicle, v.Id, now, v.Location, v.Display, "game",
                v.OwnerSteamId.Length > 0 ? new Dictionary<string, string> { ["owner"] = v.OwnerSteamId } : null));
        }
        _gameFeed.Report(obs);
    }

    private void RecordFlags(IReadOnlyList<FlagRecord> flags)
    {
        if (_gameFeed is null || flags.Count == 0) return;
        var now = DateTime.UtcNow;
        var obs = new List<Observation>(flags.Count);
        foreach (var f in flags)
        {
            if (f.Id.Length == 0) continue;
            obs.Add(new Observation(EntityKind.Flag, f.Id, now, f.Location, f.Label, "game",
                f.OwnerSteamId.Length > 0 ? new Dictionary<string, string> { ["owner"] = f.OwnerSteamId } : null));
        }
        _gameFeed.Report(obs);
    }

    private void RecordSharedPings(IReadOnlyList<SharedLocation> shared)
    {
        if (_shareFeed is null || shared.Count == 0) return;
        var obs = new List<Observation>(shared.Count);
        foreach (var s in shared)
            obs.Add(new Observation(EntityKind.SharedPing, s.Id, s.Updated.UtcDateTime,
                new Vec3(s.X, s.Y, s.Z), string.IsNullOrWhiteSpace(s.Name) ? s.Id : s.Name, "share",
                s.SteamId.Length > 0 ? new Dictionary<string, string> { ["steam"] = s.SteamId } : null));
        _shareFeed.Report(obs);
    }

    /// <summary>
    /// Record your own position — in PNUT mode you are a sensor too. Deduped against the last recorded fix so
    /// an unchanged position copied repeatedly doesn't pile up identical rows.
    /// </summary>
    private void RecordSelf(Vec3 pos)
    {
        if (_shareFeed is null) return;
        if (_lastSelfRecorded is { } last && last.X == pos.X && last.Y == pos.Y && last.Z == pos.Z) return;
        _lastSelfRecorded = pos;
        _shareFeed.Report(new[]
        {
            new Observation(EntityKind.SharedPing, "self", DateTime.UtcNow, pos, "(me)", "self"),
        });
    }
}
