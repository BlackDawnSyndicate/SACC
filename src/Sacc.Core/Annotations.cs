using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sacc.Core;

/// <summary>The geometry of a hand-drawn annotation: a filled area (a closed polygon) or a path (an open polyline).</summary>
public enum AnnotationGeometry
{
    /// <summary>A closed, filled polygon (GeoJSON <c>Polygon</c>, outer ring only).</summary>
    Area,

    /// <summary>An open polyline (GeoJSON <c>LineString</c>).</summary>
    Path,
}

/// <summary>
/// One hand-drawn annotation shape: a polygon or a path in UE world centimetres (the same X/Y the map uses), with a
/// label and a colour so a user can mark up the map — an area of interest, a route, a no-go zone. Mutable on purpose —
/// the Map tab's editor drags its vertices, inserts and removes them, moves it whole, and relabels/recolours it in
/// place. The generalised sibling of <see cref="WaterFeature"/>; water keeps its own model until it folds in (B3c).
/// </summary>
public sealed class Annotation
{
    public Annotation(string id, string label, string color, AnnotationGeometry geometry, List<(double X, double Y)> points)
    {
        Id = string.IsNullOrWhiteSpace(id) ? NewId() : id;
        Label = label ?? "";
        Color = color ?? "";
        Geometry = geometry;
        Points = points;
    }

    /// <summary>A stable id, so an edit keeps pointing at the same shape across a redraw or reload.</summary>
    public string Id { get; }

    /// <summary>An optional label drawn at the shape; blank for an unnamed shape.</summary>
    public string Label { get; set; }

    /// <summary>Line/fill colour as a hex (#RRGGBB) or a named colour; blank keeps the default annotation colour.</summary>
    public string Color { get; set; }

    public AnnotationGeometry Geometry { get; set; }

    /// <summary>The vertices in world cm, in order. An <see cref="AnnotationGeometry.Area"/> is implicitly closed (the
    /// last vertex joins the first); a <see cref="AnnotationGeometry.Path"/> is open.</summary>
    public List<(double X, double Y)> Points { get; }

    public bool IsArea => Geometry == AnnotationGeometry.Area;

    /// <summary>A short, unique-enough id for a new annotation.</summary>
    public static string NewId() => $"ann-{Guid.NewGuid().ToString("N")[..8]}";

    public Annotation Clone() => new(Id, Label, Color, Geometry, new List<(double, double)>(Points));
}

/// <summary>
/// Your own hand-drawn map annotations, as a GeoJSON <c>FeatureCollection</c> in UE world centimetres: areas and paths
/// you trace, drag and label. Saved per edition alongside the profile so your markup survives a restart. GeoJSON (the
/// same shape the water overlay uses) so the layer is portable.
/// </summary>
public sealed class AnnotationLayer
{
    /// <summary>The CRS tag written to the file: the coordinates are UE world centimetres (X east, Y south), not lon/lat.</summary>
    public const string Crs = "SCUM:worldcm";

    public AnnotationLayer(List<Annotation> shapes) => Shapes = shapes;

    public List<Annotation> Shapes { get; }

    public static AnnotationLayer Empty() => new(new List<Annotation>());

    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,   // standard GeoJSON keys: type, features, geometry, coordinates…
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    /// <summary>Reads an annotations GeoJSON file.</summary>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="InvalidDataException">The content is not valid annotations GeoJSON.</exception>
    public static AnnotationLayer Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    /// <summary>Reads annotations GeoJSON from a stream.</summary>
    /// <exception cref="InvalidDataException">The content is not valid annotations GeoJSON.</exception>
    public static AnnotationLayer Read(Stream stream)
    {
        FeatureCollectionDto file;
        try
        {
            file = JsonSerializer.Deserialize<FeatureCollectionDto>(stream, ReadOptions)
                   ?? throw new InvalidDataException("Empty annotations file.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Not valid annotations GeoJSON: " + ex.Message, ex);
        }

        var shapes = new List<Annotation>();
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
            shapes.Add(new Annotation(
                p.Id ?? "", p.Label ?? "", p.Color ?? "",
                isArea ? AnnotationGeometry.Area : AnnotationGeometry.Path, pts));
        }

        return new AnnotationLayer(shapes);
    }

    /// <summary>Writes the layer to a GeoJSON file (its directory is created if missing).</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var stream = File.Create(path);
        Write(stream);
    }

    /// <summary>Writes the layer as a GeoJSON <c>FeatureCollection</c> to a stream.</summary>
    public void Write(Stream stream)
    {
        var dto = new FeatureCollectionDto
        {
            Type = "FeatureCollection",
            Crs = Crs,
            Generator = "SACC annotations",
            Features = Shapes.Select(ToDto).ToList(),
        };
        JsonSerializer.Serialize(stream, dto, WriteOptions);
    }

    private static FeatureDto ToDto(Annotation a)
    {
        object coords = a.Geometry == AnnotationGeometry.Area
            ? new[] { Ring(Close(a.Points)) }   // Polygon: one outer linear ring (closed)
            : Ring(a.Points);                    // LineString: the points as-is
        return new FeatureDto
        {
            Type = "Feature",
            Geometry = new GeometryDto
            {
                Type = a.Geometry == AnnotationGeometry.Area ? "Polygon" : "LineString",
                Coordinates = JsonSerializer.SerializeToElement(coords),
            },
            Properties = new PropertiesDto { Id = a.Id, Label = a.Label, Color = a.Color },
        };
    }

    private static double[][] Ring(IReadOnlyList<(double X, double Y)> pts) =>
        pts.Select(p => new[] { p.X, p.Y }).ToArray();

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
        public string? Label { get; set; }
        public string? Color { get; set; }
    }
}
