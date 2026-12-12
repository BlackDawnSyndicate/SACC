using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sacc.Core;

/// <summary>
/// One fishable species, mined clean-room from the base game's <c>FishSpeciesData</c> and its time-of-day curve
/// (see <c>notes/fishing-data-2026-11-28.md</c>). <see cref="Water"/> is the game's gate — saltwater species live
/// in the sea, freshwater species in rivers and lakes. <see cref="Activity"/> is the per-hour bite activity (0..1)
/// sampled from the species' <c>Fish_&lt;name&gt;_TOD</c> curve, which the Fishing map's time slider reads.
/// </summary>
public sealed record FishSpecies
{
    public string Name { get; init; } = "";
    /// <summary>Friendly name for the legend (e.g. "Crucian carp").</summary>
    public string Display { get; init; } = "";
    /// <summary>Icon basename under data/icons (e.g. "Fish_Pike"), for <c>IconCache</c>/<c>CodeToIconConverter</c>.</summary>
    public string Icon { get; init; } = "";
    /// <summary>"salt" (sea) or "fresh" (rivers/lakes) — the water type that gates where the species spawns.</summary>
    public string Water { get; init; } = "fresh";
    public double MinMass { get; init; }
    public double MaxMass { get; init; }
    public double MaxLength { get; init; }
    /// <summary>Recommended baits for this species, best allure first. Sourced from the community wiki (the base game
    /// authors no bait↔fish map), so it's guidance, not a mined fact.</summary>
    public IReadOnlyList<FishBait> Bait { get; init; } = [];
    /// <summary>24 hourly activity values (0..1), index = hour of day. Empty if the curve was unavailable.</summary>
    public IReadOnlyList<double> Activity { get; init; } = [];

    public bool IsSalt => Water.Equals("salt", StringComparison.OrdinalIgnoreCase);

    /// <summary>A bait and how well it attracts this species (0..100), per the community wiki.</summary>
    public sealed record FishBait
    {
        public string Name { get; init; } = "";
        public int Allure { get; init; }
    }

    /// <summary>Bite activity (0..1) at the given hour (wrapped to 0..23); 0 when no curve was mined.</summary>
    public double ActivityAt(int hour) =>
        Activity.Count == 24 ? Activity[((hour % 24) + 24) % 24] : 0;

    /// <summary>Whether the species is biting at <paramref name="hour"/> (activity at or above <paramref name="threshold"/>).</summary>
    public bool ActiveAt(int hour, double threshold = 0.5) => ActivityAt(hour) >= threshold;
}

/// <summary>
/// The fishing map's species table, loaded from the bundled <c>data/fish/fish.json</c> (shape:
/// <c>{ "source": "...", "minedAt": "...", "species": [ { ...fields } ] }</c>). Missing, empty or unreadable files
/// yield <see cref="Empty"/> rather than throwing — the fishing map just has nothing to show, it never crashes.
/// </summary>
public sealed class FishData
{
    public static readonly FishData Empty = new(Array.Empty<FishSpecies>());

    public FishData(IReadOnlyList<FishSpecies> species) => Species = species;

    public IReadOnlyList<FishSpecies> Species { get; }
    public int Count => Species.Count;

    public IEnumerable<FishSpecies> OfWater(bool salt) => Species.Where(s => s.IsSalt == salt);

    public sealed class FileModel
    {
        public string? Source { get; set; }
        public string? MinedAt { get; set; }
        public List<FishSpecies> Species { get; set; } = new();
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static FishData Load(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return Empty;
        try
        {
            var model = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(path), Options);
            if (model?.Species is not { Count: > 0 } species) return Empty;
            return new FishData(species.Where(s => !string.IsNullOrWhiteSpace(s.Name)).ToList());
        }
        catch
        {
            return Empty; // a malformed fish file just means "no fishing data"
        }
    }
}
