using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sacc.Core;

/// <summary>
/// One player's shared position (PNUT location sharing). It travels as the content of a Discord channel message —
/// each sharer keeps a single message they edit with their latest position, and everyone reads the channel to see
/// where their subscribed friends are. World coordinates are centimetres, the same frame the map/minimap use.
/// </summary>
public sealed record SharedLocation
{
    /// <summary>Stable per-install id so a player's message is recognised and updated, not duplicated.</summary>
    public string Id { get; init; } = "";
    /// <summary>Display name shown on the map.</summary>
    public string Name { get; init; } = "";
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    /// <summary>When this position was last reported (UTC).</summary>
    public DateTimeOffset Updated { get; init; }

    /// <summary>Whether this fix is older than <paramref name="maxAge"/> as of <paramref name="now"/> (drop it off the map).</summary>
    public bool IsStale(DateTimeOffset now, TimeSpan maxAge) => now - Updated > maxAge;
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
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public long T { get; set; }   // Updated, unix milliseconds
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The message content to post/edit for this location.</summary>
    public static string Encode(SharedLocation loc)
    {
        var dto = new Dto { Id = loc.Id, Name = loc.Name, X = loc.X, Y = loc.Y, Z = loc.Z, T = loc.Updated.ToUnixTimeMilliseconds() };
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
                X = dto.X,
                Y = dto.Y,
                Z = dto.Z,
                Updated = DateTimeOffset.FromUnixTimeMilliseconds(dto.T),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
