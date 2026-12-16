using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sacc.Core.Updates;

namespace Sacc.Core;

/// <summary>Why a sharer stopped broadcasting, carried in their final position message (their "last broadcast").
/// <see cref="None"/> is an ordinary live position. A silent disappearance (no final message) is read by watchers
/// as a timeout, which has no wire value since the departing client never sent it.</summary>
public enum DepartReason
{
    None = 0,
    Stopped = 1,   // the player turned location sharing / broadcasting off
    Closed = 2,    // the player closed SACC
}

/// <summary>A preset status a sharer can fly, chosen from a dropdown. It travels with their position and changes how
/// their marker is drawn on friends' maps (an alert icon), independent of the free-text <see cref="SharedLocation.Status"/>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ShareStatusTag
{
    /// <summary>No preset — an ordinary marker. The free-text status (if any) still shows.</summary>
    None = 0,
    /// <summary>Distress: drawn as a red alert marker.</summary>
    Mayday = 1,
    /// <summary>Asking for a pickup: drawn as an amber marker.</summary>
    NeedRide = 2,
}

/// <summary>One dropdown choice: the tag, its menu label, and the default free-text message it fills in.</summary>
public sealed record ShareStatusPreset(ShareStatusTag Tag, string Label, string Message);

/// <summary>The status presets offered in the sharing settings dropdown (and the two canonical distress tags).</summary>
public static class ShareStatusPresets
{
    public static readonly ShareStatusPreset None = new(ShareStatusTag.None, "None (custom message)", "");
    public static readonly ShareStatusPreset Mayday = new(ShareStatusTag.Mayday, "MAYDAY!", "MAYDAY!");
    public static readonly ShareStatusPreset NeedRide = new(ShareStatusTag.NeedRide, "Need a Ride", "Need a Ride.");

    /// <summary>All presets, in dropdown order.</summary>
    public static readonly IReadOnlyList<ShareStatusPreset> All = new[] { None, Mayday, NeedRide };

    /// <summary>The preset for a tag (falls back to <see cref="None"/> for an unknown value).</summary>
    public static ShareStatusPreset For(ShareStatusTag tag) =>
        All.FirstOrDefault(p => p.Tag == tag) ?? None;
}

/// <summary>
/// One player's shared position (PNUT location sharing). It travels as the content of a Discord channel message —
/// each sharer keeps a single message they edit with their latest position, and everyone reads the channel to see
/// where their subscribed friends are. World coordinates are centimetres, the same frame the map/minimap use.
/// </summary>
public sealed record SharedLocation
{
    /// <summary>
    /// Stable identity key so a player's message is recognised and updated, not duplicated. It is the player's
    /// verified Discord id when they've signed in, else their detected SteamID64, else a per-install guid —
    /// see <c>MainViewModel.ResolveShareIdentity</c>. Prefixed by kind ("d:"/"s:"/"i:") so the id spaces never collide.
    /// </summary>
    public string Id { get; init; } = "";
    /// <summary>Display name shown on the map (the verified Discord name by default).</summary>
    public string Name { get; init; } = "";
    /// <summary>The player's SteamID64 if SACC could detect it locally; "" otherwise. Ties the marker to an in-game account.</summary>
    public string SteamId { get; init; } = "";
    /// <summary>The player's Discord user id, verified by sign-in; "" if they haven't signed in.</summary>
    public string DiscordId { get; init; } = "";
    /// <summary>The player's verified Discord name (meta); may differ from the chosen display <see cref="Name"/>.</summary>
    public string DiscordName { get; init; } = "";
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    /// <summary>When this position was last reported (UTC).</summary>
    public DateTimeOffset Updated { get; init; }
    /// <summary>Set on a final "last broadcast" to say the player has stopped; <see cref="DepartReason.None"/> on a live fix.</summary>
    public DepartReason Depart { get; init; } = DepartReason.None;
    /// <summary>A short free-text status the sharer broadcasts (≤144 UTF-8 bytes). Watchers read it on a click, or on
    /// every marker when "message flags" is on (where the map shows a 12-character preview).</summary>
    public string Status { get; init; } = "";
    /// <summary>A preset status tag (Mayday / Need a Ride / none). Drives the marker's alert icon on friends' maps.</summary>
    public ShareStatusTag Tag { get; init; } = ShareStatusTag.None;

    /// <summary>The SACC version the sharer is running (e.g. "0.8.92"). Blank when the sender did not say.</summary>
    public string Version { get; init; } = "";
    /// <summary>The SHA-256 of the SACC.exe the sharer is running, as 64 hex characters. Blank when the sender did not say.</summary>
    public string Hash { get; init; } = "";

    /// <summary>True when the sender states a valid version and a well-formed build hash. This checks the form of the
    /// claim only: anyone can write a hash, so a verified sender is not thereby authentic. Compare the hash with the
    /// one published for that version.</summary>
    public bool IsVerified => UpdateCheck.TryParseVersion(Version, out _) && UpdateCheck.IsValidSha256Hex(Hash);

    /// <summary>Whether this fix is older than <paramref name="maxAge"/> as of <paramref name="now"/> (drop it off the map).</summary>
    public bool IsStale(DateTimeOffset now, TimeSpan maxAge) => now - Updated > maxAge;

    /// <summary>
    /// Whether this fix should drop off the map under a configurable stale window given in seconds, where
    /// <paramref name="staleSeconds"/> of 0 (or negative) means "never expire" — keep it until a newer ping replaces it.
    /// </summary>
    public bool IsExpired(DateTimeOffset now, int staleSeconds) =>
        staleSeconds > 0 && IsStale(now, TimeSpan.FromSeconds(staleSeconds));
}

/// <summary>
/// Encodes/decodes a <see cref="SharedLocation"/> as a Discord message. Our messages carry a sentinel prefix so they
/// are told apart from ordinary channel chatter — anything without it (or malformed) parses to null and is ignored.
/// This is the on-the-wire contract; the Discord transport itself lives in the app layer.
/// </summary>
public static class LocationShare
{
    public const string Prefix = "PNUT-LOC ";

    private sealed class Dto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string? S { get; set; }   // SteamID64, omitted when absent
        public string? D { get; set; }   // Discord user id, omitted when absent
        public string? Dn { get; set; }  // verified Discord name, omitted when absent
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public long T { get; set; }   // Updated, unix milliseconds
        public byte? G { get; set; }  // depart reason (1=stopped, 2=closed), omitted on a live fix
        public string? Ms { get; set; }  // status message (≤144 bytes), omitted when empty
        public byte? St { get; set; }  // status tag (1=mayday, 2=need-a-ride), omitted when none
        public string? V { get; set; }  // SACC version the sender runs, omitted when blank
        public string? H { get; set; }  // SHA-256 of the sender's SACC.exe (hex), omitted when blank
    }

    /// <summary>The cap on a sharer's status message, in UTF-8 bytes.</summary>
    public const int MaxStatusBytes = 144;

    /// <summary>Trim a status message to <see cref="MaxStatusBytes"/> UTF-8 bytes without splitting a character.</summary>
    public static string ClampStatus(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        while (Encoding.UTF8.GetByteCount(s) > MaxStatusBytes && s.Length > 0) s = s[..^1];
        if (s.Length > 0 && char.IsHighSurrogate(s[^1])) s = s[..^1];   // never leave a dangling surrogate
        return s;
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The message content to post/edit for this location.</summary>
    public static string Encode(SharedLocation loc)
    {
        var dto = new Dto
        {
            Id = loc.Id, Name = loc.Name,
            S = string.IsNullOrEmpty(loc.SteamId) ? null : loc.SteamId,
            D = string.IsNullOrEmpty(loc.DiscordId) ? null : loc.DiscordId,
            Dn = string.IsNullOrEmpty(loc.DiscordName) ? null : loc.DiscordName,
            X = loc.X, Y = loc.Y, Z = loc.Z, T = loc.Updated.ToUnixTimeMilliseconds(),
            G = loc.Depart == DepartReason.None ? null : (byte)loc.Depart,
            Ms = string.IsNullOrEmpty(loc.Status) ? null : ClampStatus(loc.Status),
            St = loc.Tag == ShareStatusTag.None ? null : (byte)loc.Tag,
            V = string.IsNullOrEmpty(loc.Version) ? null : loc.Version,
            H = string.IsNullOrEmpty(loc.Hash) ? null : loc.Hash.ToLowerInvariant(),
        };
        return Prefix + JsonSerializer.Serialize(dto, Options);
    }

    /// <summary>Parse a channel message back into a location, or null if it isn't one of ours.</summary>
    public static SharedLocation? TryParse(string? messageContent)
    {
        if (messageContent is null || !messageContent.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        try
        {
            var dto = JsonSerializer.Deserialize<Dto>(messageContent.AsSpan(Prefix.Length), Options);
            if (dto is null || string.IsNullOrWhiteSpace(dto.Id)) return null;
            return new SharedLocation
            {
                Id = dto.Id,
                Name = dto.Name ?? "",
                SteamId = dto.S ?? "",
                DiscordId = dto.D ?? "",
                DiscordName = dto.Dn ?? "",
                X = dto.X,
                Y = dto.Y,
                Z = dto.Z,
                Updated = DateTimeOffset.FromUnixTimeMilliseconds(dto.T),
                Depart = dto.G is 1 ? DepartReason.Stopped : dto.G is 2 ? DepartReason.Closed : DepartReason.None,
                Status = ClampStatus(dto.Ms),
                Tag = dto.St is 1 ? ShareStatusTag.Mayday : dto.St is 2 ? ShareStatusTag.NeedRide : ShareStatusTag.None,
                Version = (dto.V ?? "").Trim(),
                Hash = (dto.H ?? "").Trim().ToLowerInvariant(),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
