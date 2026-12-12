using System.Text.Json;
using System.Text.Json.Serialization;
using Sacc.Core.Model;

namespace Sacc.Core.Intel;

/// <summary>
/// Serializes observations as JSON Lines (one <see cref="Observation"/> per line) so the collection historian
/// can be appended to like <c>tracks.csv</c> and reloaded at startup. A blank or damaged line is skipped, never
/// fatal. A compact DTO (short keys, time as unix ms) keeps the wire format small and stable, decoupled from the
/// domain record — the same approach as <see cref="LocationShare"/>.
/// </summary>
public static class ObservationStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private sealed class Dto
    {
        public string Kind { get; set; } = "";
        public string Id { get; set; } = "";
        public long T { get; set; }            // Time as unix milliseconds (UTC)
        public double? X { get; set; }
        public double? Y { get; set; }
        public double? Z { get; set; }
        public string? Name { get; set; }
        public string? Src { get; set; }
        public Dictionary<string, string>? Attr { get; set; }
    }

    /// <summary>One compact JSON line for an observation (never contains a newline).</summary>
    public static string ToLine(Observation o)
    {
        var dto = new Dto
        {
            Kind = o.Kind.ToString(),
            Id = o.Id,
            T = new DateTimeOffset(DateTime.SpecifyKind(o.Time, DateTimeKind.Utc)).ToUnixTimeMilliseconds(),
            X = o.Position?.X,
            Y = o.Position?.Y,
            Z = o.Position?.Z,
            Name = string.IsNullOrEmpty(o.Name) ? null : o.Name,
            Src = string.IsNullOrEmpty(o.Source) ? null : o.Source,
            Attr = o.Attributes is { Count: > 0 } a ? new Dictionary<string, string>(a) : null,
        };
        return JsonSerializer.Serialize(dto, Options);
    }

    /// <summary>Parse one JSON line back into an observation, or null if it is blank or damaged.</summary>
    public static Observation? TryParseLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        try
        {
            var dto = JsonSerializer.Deserialize<Dto>(line, Options);
            if (dto is null || string.IsNullOrEmpty(dto.Id)) return null;
            if (!Enum.TryParse<EntityKind>(dto.Kind, ignoreCase: true, out var kind)) return null;
            Vec3? pos = dto.X is { } x && dto.Y is { } y && dto.Z is { } z ? new Vec3(x, y, z) : null;
            return new Observation(
                kind, dto.Id,
                DateTimeOffset.FromUnixTimeMilliseconds(dto.T).UtcDateTime,
                pos, dto.Name, dto.Src ?? "", dto.Attr);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Parse a sequence of lines, skipping blanks and damaged ones.</summary>
    public static IEnumerable<Observation> Load(IEnumerable<string> lines)
    {
        foreach (var line in lines)
            if (TryParseLine(line) is { } o) yield return o;
    }
}
