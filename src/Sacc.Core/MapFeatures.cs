using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sacc.Core;

/// <summary>SCUM's threat tier for a zone, read from its settings prefix (HTZ/MTZ/LTZ).</summary>
public enum ThreatTier
{
    /// <summary>No threat settings (a bare zone), or an unrecognised prefix.</summary>
    None,
    Low,
    Medium,
    High,
}

/// <summary>A hunting area: a circle (world cm) where animals of a biome live.</summary>
public sealed record HuntingArea(double X, double Y, double R, string Biome)
{
    /// <summary>True for a mutant den (BD_MutantDen_*), which is dangerous rather than game to hunt.</summary>
    public bool IsMutantDen => Biome.Contains("MutantDen", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A threat zone: an ellipse (world cm, semi-axes) that spawns zombies/NPCs; its tier comes from the settings name.</summary>
public sealed record ThreatZone(double X, double Y, double Rx, double Ry, double Yaw, string Settings)
{
    /// <summary>The zone's threat tier from its settings prefix (HTZ_ = High, MTZ_ = Medium, LTZ_ = Low).</summary>
    public ThreatTier Tier => Settings switch
    {
        _ when Settings.StartsWith("HTZ", StringComparison.OrdinalIgnoreCase) => ThreatTier.High,
        _ when Settings.StartsWith("MTZ", StringComparison.OrdinalIgnoreCase) => ThreatTier.Medium,
        _ when Settings.StartsWith("LTZ", StringComparison.OrdinalIgnoreCase) => ThreatTier.Low,
        _ => ThreatTier.None,
    };
}

/// <summary>A named location (a POI) at a world point (cm).</summary>
public sealed record Location(double X, double Y, string Name);

/// <summary>
/// A water body mined from the island's water splines: a river (open polyline), or a lake, the ocean or an island
/// within the water (closed loops), as world-space points (cm, the same X/Y the map uses). <see cref="Kind"/> is
/// "river", "lake", "ocean", "island" (or "water").
/// </summary>
public sealed record WaterBody(string Kind, string Name, IReadOnlyList<(double X, double Y, double Z)> Points, double Width = 0, bool Filled = false)
{
    /// <summary>Rivers are open lines; lakes, the ocean and islands are closed loops (draw the outline closed).</summary>
    public bool IsClosed => !Kind.Equals("river", StringComparison.OrdinalIgnoreCase);

    /// <summary>The ocean is saltwater; rivers and lakes are freshwater. Islands are land within the water.</summary>
    public bool IsSaltwater => Kind.Equals("ocean", StringComparison.OrdinalIgnoreCase);

    /// <summary>Land within the water (an island in a lake or the sea), drawn as a cut-out rather than water.</summary>
    public bool IsLand => Kind.Equals("island", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A mech/sentry patrol path: the points it walks between, in world cm.</summary>
public sealed record PatrolPath(IReadOnlyList<(double X, double Y)> Points);

/// <summary>
/// The island's map overlays, produced by SCUM Modding Studio's <c>asset map-features</c> (see the tool in
/// <c>tools/scumstudio-mapfeatures/</c>): the threat zones and hunting areas, in UE world centimetres (the same X/Y the
/// map uses), read from a small JSON file. SACC draws them over the Map tab; it holds no game data itself.
/// </summary>
public sealed class MapFeatures
{
    public MapFeatures(IReadOnlyList<HuntingArea> huntingAreas, IReadOnlyList<ThreatZone> threatZones,
        IReadOnlyList<Location> locations, IReadOnlyList<PatrolPath> patrolPaths, IReadOnlyList<WaterBody> waterBodies)
    {
        HuntingAreas = huntingAreas;
        ThreatZones = threatZones;
        Locations = locations;
        PatrolPaths = patrolPaths;
        WaterBodies = waterBodies;
    }

    public IReadOnlyList<HuntingArea> HuntingAreas { get; }
    public IReadOnlyList<ThreatZone> ThreatZones { get; }
    public IReadOnlyList<Location> Locations { get; }
    public IReadOnlyList<PatrolPath> PatrolPaths { get; }
    public IReadOnlyList<WaterBody> WaterBodies { get; }

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Reads a map-features JSON file.</summary>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="InvalidDataException">The file is not valid map-features JSON.</exception>
    public static MapFeatures Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    /// <summary>Reads map-features JSON from a stream.</summary>
    /// <exception cref="InvalidDataException">The content is not valid map-features JSON.</exception>
    public static MapFeatures Read(Stream stream)
    {
        FileDto file;
        try
        {
            file = JsonSerializer.Deserialize<FileDto>(stream, Options)
                   ?? throw new InvalidDataException("Empty map-features file.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Not valid map-features JSON: " + ex.Message, ex);
        }

        var hunting = (file.HuntingAreas ?? [])
            .Select(h => new HuntingArea(h.X, h.Y, h.R, h.Biome ?? ""))
            .ToList();
        var zones = (file.ThreatZones ?? [])
            .Select(z => new ThreatZone(z.X, z.Y, z.Rx, z.Ry, z.Yaw, z.Settings ?? ""))
            .ToList();
        var locations = (file.Locations ?? [])
            .Select(l => new Location(l.X, l.Y, l.Name ?? ""))
            .ToList();
        var paths = (file.PatrolPaths ?? [])
            .Select(p => new PatrolPath((p.Points ?? [])
                .Where(pt => pt.Length >= 2)
                .Select(pt => (pt[0], pt[1]))
                .ToList()))
            .Where(p => p.Points.Count >= 2)
            .ToList();
        var water = (file.WaterBodies ?? [])
            .Select(w => new WaterBody(w.Kind ?? "water", w.Name ?? "", (w.Points ?? [])
                .Where(pt => pt.Length >= 2)
                .Select(pt => (pt[0], pt[1], pt.Length > 2 ? pt[2] : 0.0))
                .ToList(), w.Width, w.Filled))
            .Where(w => w.Points.Count >= 2)
            .ToList();
        return new MapFeatures(hunting, zones, locations, paths, water);
    }

    // The on-disk shape (camelCase; case-insensitive matching handles either casing).
    private sealed class FileDto
    {
        public int Version { get; set; }
        public List<HuntingDto>? HuntingAreas { get; set; }
        public List<ZoneDto>? ThreatZones { get; set; }
        public List<LocationDto>? Locations { get; set; }
        public List<PatrolDto>? PatrolPaths { get; set; }
        public List<WaterDto>? WaterBodies { get; set; }
    }

    private sealed class WaterDto
    {
        public string? Kind { get; set; }
        public string? Name { get; set; }
        public double[][]? Points { get; set; }

        /// <summary>River ribbon width in world cm (0 for lakes/ocean/islands, which carry a closed outline instead).</summary>
        public double Width { get; set; }

        /// <summary>True when a river's points are a closed, valley-filled water outline to fill (not a centreline to stroke).</summary>
        public bool Filled { get; set; }
    }

    private sealed class LocationDto
    {
        public double X { get; set; }
        public double Y { get; set; }
        public string? Name { get; set; }
    }

    private sealed class PatrolDto
    {
        public double[][]? Points { get; set; }
    }

    private sealed class HuntingDto
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double R { get; set; }
        public string? Biome { get; set; }
    }

    private sealed class ZoneDto
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Rx { get; set; }
        public double Ry { get; set; }
        public double Yaw { get; set; }
        public string? Settings { get; set; }
    }
}
