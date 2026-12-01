using System.Text.Json.Serialization;

namespace Sacc.Core;

/// <summary>
/// One unique (SteamID64, display name, Discord id) combination this client has seen over location sharing, with the
/// newest info kept. We don't keep a row per observation or any location — just the distinct identity combos, because
/// the same SteamID under different Discord ids (or one name across several SteamIDs) is the signal of multi-accounting
/// or impersonation. <see cref="Flagged"/>/<see cref="Flag"/> are recomputed over the whole set and not persisted.
/// </summary>
public sealed class IdentitySighting
{
    public string SteamId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string DiscordId { get; set; } = "";
    /// <summary>The verified Discord name carried on the wire, kept as meta (may differ from the chosen display name).</summary>
    public string DiscordName { get; set; } = "";
    public DateTimeOffset FirstSeen { get; set; }
    public DateTimeOffset LastSeen { get; set; }
    public int Count { get; set; }

    [JsonIgnore] public bool Flagged { get; set; }
    [JsonIgnore] public string? Flag { get; set; }
    [JsonIgnore] public string FirstSeenLocal => FirstSeen.LocalDateTime.ToString("yyyy-MM-dd HH:mm");
    [JsonIgnore] public string LastSeenLocal => LastSeen.LocalDateTime.ToString("yyyy-MM-dd HH:mm");
    [JsonIgnore] public string SteamDisplay => SteamId.Length == 0 ? "—" : SteamId;
    [JsonIgnore] public string DiscordDisplay =>
        DiscordId.Length == 0 ? "—" : DiscordName.Length == 0 ? DiscordId : $"{DiscordName} ({DiscordId})";
}

/// <summary>
/// A client-local ledger of identity combos seen over location sharing. Keyed by the exact (steam, name, discord)
/// triple; the most recent info per combo is retained. Pure and purgeable. Call <see cref="FlagConflicts"/> after a
/// batch of <see cref="Observe"/> calls to mark the combos that collide (the multi-accounting / impersonation signal).
/// </summary>
public sealed class IdentityLedger
{
    private readonly Dictionary<string, IdentitySighting> _byKey = new(StringComparer.Ordinal);

    public static string KeyOf(string? steamId, string? name, string? discordId) =>
        $"{steamId?.Trim()}\u0001{name?.Trim()}\u0001{discordId?.Trim()}";

    public void Load(IEnumerable<IdentitySighting> saved)
    {
        _byKey.Clear();
        foreach (var s in saved) _byKey[KeyOf(s.SteamId, s.DisplayName, s.DiscordId)] = s;
    }

    /// <summary>All combos, newest-seen first — the form the UI and persistence use.</summary>
    public List<IdentitySighting> Snapshot() => _byKey.Values.OrderByDescending(s => s.LastSeen).ToList();

    /// <summary>
    /// Record that this identity was seen now. Returns true when something worth persisting changed (a new combo,
    /// or newer meta on an existing one) — a repeat of a known combo only bumps its count and last-seen.
    /// </summary>
    public bool Observe(string? steamId, string? displayName, string? discordId, string? discordName, DateTimeOffset now)
    {
        steamId = steamId?.Trim() ?? "";
        displayName = displayName?.Trim() ?? "";
        discordId = discordId?.Trim() ?? "";
        discordName = discordName?.Trim() ?? "";
        if (steamId.Length == 0 && discordId.Length == 0 && displayName.Length == 0) return false;

        var key = KeyOf(steamId, displayName, discordId);
        if (_byKey.TryGetValue(key, out var s))
        {
            s.LastSeen = now;
            s.Count++;
            if (discordName.Length > 0 && s.DiscordName != discordName) { s.DiscordName = discordName; return true; }
            return false;
        }

        _byKey[key] = new IdentitySighting
        {
            SteamId = steamId, DisplayName = displayName, DiscordId = discordId, DiscordName = discordName,
            FirstSeen = now, LastSeen = now, Count = 1,
        };
        return true;
    }

    public void Clear() => _byKey.Clear();
    public bool Remove(IdentitySighting s) => _byKey.Remove(KeyOf(s.SteamId, s.DisplayName, s.DiscordId));

    /// <summary>Is the combo matching this identity currently flagged as conflicting? (Call <see cref="FlagConflicts"/> first.)</summary>
    public bool IsFlagged(string? steamId, string? name, string? discordId) =>
        _byKey.TryGetValue(KeyOf(steamId, name, discordId), out var s) && s.Flagged;

    /// <summary>
    /// Recompute <see cref="IdentitySighting.Flagged"/>/<see cref="IdentitySighting.Flag"/> across every combo: a combo
    /// is flagged when one of its identity fields maps to several distinct values of another — one SteamID on several
    /// Discord accounts, one Discord account on several SteamIDs, or one name across several SteamIDs.
    /// </summary>
    public void FlagConflicts()
    {
        var discordBySteam = Group(s => s.SteamId, s => s.DiscordId);
        var steamByDiscord = Group(s => s.DiscordId, s => s.SteamId);
        var steamByName = Group(s => s.DisplayName, s => s.SteamId);

        foreach (var s in _byKey.Values)
        {
            var reasons = new List<string>();
            if (s.SteamId.Length > 0 && discordBySteam.TryGetValue(s.SteamId, out var ds) && ds.Count > 1)
                reasons.Add($"SteamID on {ds.Count} Discord accounts");
            if (s.DiscordId.Length > 0 && steamByDiscord.TryGetValue(s.DiscordId, out var sd) && sd.Count > 1)
                reasons.Add($"Discord account on {sd.Count} SteamIDs");
            if (s.DisplayName.Length > 0 && steamByName.TryGetValue(s.DisplayName, out var sn) && sn.Count > 1)
                reasons.Add($"name on {sn.Count} SteamIDs");
            s.Flagged = reasons.Count > 0;
            s.Flag = s.Flagged ? string.Join("; ", reasons) : null;
        }
    }

    private Dictionary<string, HashSet<string>> Group(Func<IdentitySighting, string> key, Func<IdentitySighting, string> val)
    {
        var d = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var s in _byKey.Values)
        {
            var k = key(s);
            var v = val(s);
            if (k.Length == 0 || v.Length == 0) continue;
            if (!d.TryGetValue(k, out var set)) d[k] = set = new HashSet<string>(StringComparer.Ordinal);
            set.Add(v);
        }
        return d;
    }
}
