using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sacc.Core;

/// <summary>The geometry of an editable water feature: a filled area (a closed polygon — the sea, a lake, a river's
/// water surface) or a path (an open polyline stroked at <see cref="WaterFeature.Width"/> — a river or creek drawn as
/// a centreline).</summary>
public enum WaterGeometry
{
    /// <summary>A closed, filled polygon (GeoJSON <c>Polygon</c>, outer ring only).</summary>
    Area,

    /// <summary>An open polyline stroked at a width (GeoJSON <c>LineString</c>).</summary>
    Path,
}

/// <summary>
/// One editable water feature in the overlay: a polygon or a path in UE world centimetres (the same X/Y the map uses),
/// plus how it reads (<see cref="Kind"/>) and whether its fish are fresh or salt (<see cref="Water"/>). Mutable on
/// purpose — the Map tab's editor drags its vertices, inserts and removes them, and retypes it in place.
/// </summary>
public sealed class WaterFeature
{
    public WaterFeature(string id, string kind, string water, string name, WaterGeometry geometry,
        List<(double X, double Y)> points, double width = 0)
    {
        Id = string.IsNullOrWhiteSpace(id) ? NewId(kind) : id;
        Kind = kind;
        Water = water;
        Name = name;
        Geometry = geometry;
        Points = points;
        Width = width;
    }

    /// <summary>A stable id, so an edit keeps pointing at the same feature across a redraw or reload.</summary>
    public string Id { get; }

    /// <summary>How the feature reads: "sea", "lake", "river", "pond", "stream" or "custom". Free-form; the renderer
    /// styles salt vs fresh off <see cref="Water"/>, not this.</summary>
    public string Kind { get; set; }

    /// <summary>"salt" or "fresh" — which fish live here, and which blue the renderer tints it.</summary>
    public string Water { get; set; }

    /// <summary>An optional label (a lake's name); blank for most.</summary>
    public string Name { get; set; }

    public WaterGeometry Geometry { get; set; }

    /// <summary>The vertices in world cm, in order. An <see cref="WaterGeometry.Area"/> is implicitly closed (the last
    /// vertex joins the first); a <see cref="WaterGeometry.Path"/> is open.</summary>
    public List<(double X, double Y)> Points { get; }

    /// <summary>Stroke width in world cm for a <see cref="WaterGeometry.Path"/>; ignored for an area.</summary>
    public double Width { get; set; }

    public bool IsSalt => Water.Equals("salt", StringComparison.OrdinalIgnoreCase);

    /// <summary>A short, unique-enough id for a new feature: its kind plus 8 random hex.</summary>
    public static string NewId(string kind)
    {
        var prefix = string.IsNullOrWhiteSpace(kind) ? "water" : kind.Trim().ToLowerInvariant();
        return $"{prefix}-{Guid.NewGuid().ToString("N")[..8]}";
    }

    public WaterFeature Clone() => new(Id, Kind, Water, Name, Geometry, new List<(double, double)>(Points), Width);
}

/// <summary>
/// The island's editable water, as a GeoJSON <c>FeatureCollection</c> in UE world centimetres: the sea, lakes and
/// rivers as polygons or paths that the Map tab draws and lets you hand-edit (drag, insert and delete vertices, draw
/// new shapes). Seeded from the traced base-game water (SCUM Modding Studio's <c>asset water-trace --geojson</c>), it
/// then supersedes the mined <see cref="MapFeatures.WaterBodies"/> so your hand corrections win. GeoJSON so the layer
/// is portable — the format a future "draw your own paths and polygons" add-on shares.
/// </summary>
public sealed class WaterOverlay
{
    /// <summary>The CRS tag written to the file: the coordinates are UE world centimetres (X east, Y south), not lon/lat.</summary>
    public const string Crs = "SCUM:worldcm";

    public WaterOverlay(List<WaterFeature> features) => Features = features;

    public List<WaterFeature> Features { get; }

    public static WaterOverlay Empty() => new(new List<WaterFeature>());

    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,   // standard GeoJSON keys: type, features, geometry, coordinates…
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    /// <summary>Reads a water-overlay GeoJSON file.</summary>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="InvalidDataException">The content is not valid water-overlay GeoJSON.</exception>
    public static WaterOverlay Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    /// <summary>Reads water-overlay GeoJSON from a stream.</summary>
    /// <exception cref="InvalidDataException">The content is not valid water-overlay GeoJSON.</exception>
    public static WaterOverlay Read(Stream stream)
    {
        FeatureCollectionDto file;
        try
        {
            file = JsonSerializer.Deserialize<FeatureCollectionDto>(stream, ReadOptions)
                   ?? throw new InvalidDataException("Empty water-overlay file.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Not valid water-overlay GeoJSON: " + ex.Message, ex);
        }

        var features = new List<WaterFeature>();
        foreach (var f in file.Features ?? [])
        {
            if (f?.Geometry is not { } g || g.Type is null) continue;
            var isArea = g.Type.Equals("Polygon", StringComparison.OrdinalIgnoreCase);
            var isPath = g.Type.Equals("LineString", StringComparison.OrdinalIgnoreCase);
            if (!isArea && !isPath) continue;

            var pts = isArea ? OuterRing(g.Coordinates) : LineCoords(g.Coordinates);
            if (isArea) pts = Unclose(pts);
            if (pts.Count < (isArea ? 3 : 2)) continue;

            var p = f.Properties ?? new PropertiesDto();
            features.Add(new WaterFeature(
                p.Id ?? "", p.Kind ?? (isArea ? "lake" : "river"), NormalizeWater(p.Water), p.Name ?? "",
                isArea ? WaterGeometry.Area : WaterGeometry.Path, pts, p.Width));
        }

        return new WaterOverlay(features);
    }

    /// <summary>Writes the overlay to a GeoJSON file (its directory is created if missing).</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var stream = File.Create(path);
        Write(stream);
    }

    /// <summary>Writes the overlay as a GeoJSON <c>FeatureCollection</c> to a stream.</summary>
    public void Write(Stream stream)
    {
        var dto = new FeatureCollectionDto
        {
            Type = "FeatureCollection",
            Crs = Crs,
            Generator = "SACC water overlay",
            Features = Features.Select(ToDto).ToList(),
        };
        JsonSerializer.Serialize(stream, dto, WriteOptions);
    }

    private static FeatureDto ToDto(WaterFeature f)
    {
        object coords = f.Geometry == WaterGeometry.Area
            ? new[] { Ring(Close(f.Points)) }   // Polygon: one outer linear ring (closed)
            : Ring(f.Points);                    // LineString: the points as-is
        return new FeatureDto
        {
            Type = "Feature",
            Geometry = new GeometryDto
            {
                Type = f.Geometry == WaterGeometry.Area ? "Polygon" : "LineString",
                Coordinates = JsonSerializer.SerializeToElement(coords),
            },
            Properties = new PropertiesDto
            {
                Id = f.Id, Kind = f.Kind, Water = f.Water, Name = f.Name,
                Width = f.Geometry == WaterGeometry.Path ? f.Width : 0,
            },
        };
    }

    private static double[][] Ring(IReadOnlyList<(double X, double Y)> pts) =>
        pts.Select(p => new[] { p.X, p.Y }).ToArray();

    /// <summary>Seeds an editable overlay from the mined water bodies, so the editor always has something to start from
    /// even before a traced GeoJSON seed is dropped in. Rivers mined as a centreline become a path; everything else an area.</summary>
    public static WaterOverlay FromWaterBodies(IEnumerable<WaterBody> bodies)
    {
        var features = new List<WaterFeature>();
        foreach (var w in bodies)
        {
            if (w.IsLand) continue;   // islands are cut-outs, not water to edit
            var pts = w.Points.Select(p => (p.X, p.Y)).ToList();
            var water = w.IsSaltwater ? "salt" : "fresh";
            if (!w.IsClosed && !w.Filled)
            {
                if (pts.Count < 2) continue;
                features.Add(new WaterFeature(WaterFeature.NewId(w.Kind), w.Kind, water, w.Name, WaterGeometry.Path, pts,
                    w.Width > 0 ? w.Width : 730));
            }
            else
            {
                if (pts.Count < 3) continue;
                features.Add(new WaterFeature(WaterFeature.NewId(w.Kind), w.Kind, water, w.Name, WaterGeometry.Area, Unclose(pts)));
            }
        }

        return new WaterOverlay(features);
    }

    // ---- coordinate helpers

    /// <summary>The outer ring of a GeoJSON Polygon's coordinates (<c>[ring][point][x,y]</c>); empty if malformed.</summary>
    private static List<(double X, double Y)> OuterRing(JsonElement coords)
    {
        if (coords.ValueKind != JsonValueKind.Array || coords.GetArrayLength() == 0) return new();
        return LineCoords(coords[0]);
    }

    /// <summary>A GeoJSON LineString's coordinates (<c>[point][x,y]</c>) as (X, Y) pairs; ignores points with fewer than two numbers.</summary>
    private static List<(double X, double Y)> LineCoords(JsonElement coords)
    {
        var o = new List<(double X, double Y)>();
        if (coords.ValueKind != JsonValueKind.Array) return o;
        foreach (var pt in coords.EnumerateArray())
        {
            if (pt.ValueKind != JsonValueKind.Array || pt.GetArrayLength() < 2) continue;
            o.Add((pt[0].GetDouble(), pt[1].GetDouble()));
        }

        return o;
    }

    /// <summary>Drops a closing duplicate vertex (first == last) so the in-memory ring is open-ended.</summary>
    private static List<(double X, double Y)> Unclose(List<(double X, double Y)> pts)
    {
        if (pts.Count >= 2 && Same(pts[0], pts[^1])) pts.RemoveAt(pts.Count - 1);
        return pts;
    }

    /// <summary>Appends a closing duplicate vertex (first == last) as GeoJSON polygon rings require.</summary>
    private static List<(double X, double Y)> Close(IReadOnlyList<(double X, double Y)> pts)
    {
        var o = new List<(double X, double Y)>(pts);
        if (o.Count >= 1 && !Same(o[0], o[^1])) o.Add(o[0]);
        return o;
    }

    private static bool Same((double X, double Y) a, (double X, double Y) b) =>
        Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6;

    private static string NormalizeWater(string? water) =>
        string.Equals(water, "salt", StringComparison.OrdinalIgnoreCase) ? "salt" : "fresh";

    // ---- the on-disk GeoJSON shape

    private sealed class FeatureCollectionDto
    {
        public string? Type { get; set; }
        public string? Crs { get; set; }
        public string? Generator { get; set; }
        public List<FeatureDto>? Features { get; set; }
    }

    private sealed class FeatureDto
    {
        public string? Type { get; set; }
        public GeometryDto? Geometry { get; set; }
        public PropertiesDto? Properties { get; set; }
    }

    private sealed class GeometryDto
    {
        public string? Type { get; set; }
        public JsonElement Coordinates { get; set; }
    }

    private sealed class PropertiesDto
    {
        public string? Id { get; set; }
        public string? Kind { get; set; }
        public string? Water { get; set; }
        public string? Name { get; set; }
        public double Width { get; set; }
    }
}
