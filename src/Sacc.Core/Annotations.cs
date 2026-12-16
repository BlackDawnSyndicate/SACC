using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sacc.Core;

/// <summary>The geometry of a map shape: a filled area (a closed polygon) or a path (an open polyline).</summary>
public enum AnnotationGeometry
{
    /// <summary>A closed, filled polygon (GeoJSON <c>Polygon</c>, outer ring only).</summary>
    Area,

    /// <summary>An open polyline (GeoJSON <c>LineString</c>).</summary>
    Path,
}

/// <summary>
/// One editable map shape in world centimetres (the same X/Y the map uses): a polygon or a path you can trace, drag,
/// relabel and recolour. This is the single model behind both overlays that let you reshape geometry by hand — your own
/// <see cref="AnnotationLayer">annotations</see> (styled by <see cref="Color"/>) and the dev-only water overlay (styled by
/// <see cref="Water"/> salt/fresh, path width in <see cref="Width"/> world cm). Water shapes simply carry the extra
/// <see cref="Kind"/>/<see cref="Water"/>/<see cref="Width"/> fields; a plain annotation leaves them blank. Mutable on
/// purpose — the editor mutates points and fields in place.
/// </summary>
public sealed class Annotation
{
    public Annotation(string id, string label, string color, AnnotationGeometry geometry,
        List<(double X, double Y)> points, string kind = "", string water = "", double width = 0)
    {
        Id = string.IsNullOrWhiteSpace(id) ? NewId(kind) : id;
        Label = label ?? "";
        Color = color ?? "";
        Geometry = geometry;
        Points = points;
        Kind = kind ?? "";
        Water = water ?? "";
        Width = width;
    }

    /// <summary>A stable id, so an edit keeps pointing at the same shape across a redraw or reload.</summary>
    public string Id { get; }

    /// <summary>An optional label drawn at the shape (an annotation caption, or a lake's name); blank for an unnamed shape.</summary>
    public string Label { get; set; }

    /// <summary>Line/fill colour as a hex (#RRGGBB) or a named colour; blank keeps the default colour. Used by the
    /// annotation display; the water display tints off <see cref="Water"/> instead.</summary>
    public string Color { get; set; }

    public AnnotationGeometry Geometry { get; set; }

    /// <summary>The vertices in world cm, in order. An <see cref="AnnotationGeometry.Area"/> is implicitly closed (the
    /// last vertex joins the first); a <see cref="AnnotationGeometry.Path"/> is open.</summary>
    public List<(double X, double Y)> Points { get; }

    /// <summary>How a water shape reads: "sea", "lake", "river", "pond", "stream" or "custom". Blank for a plain
    /// annotation. Free-form; the water renderer styles salt vs fresh off <see cref="Water"/>, not this.</summary>
    public string Kind { get; set; }

    /// <summary>"salt" or "fresh" for a water shape — which fish live here and which blue the water renderer tints it;
    /// blank for a plain annotation.</summary>
    public string Water { get; set; }

    /// <summary>Stroke width in world cm for a water <see cref="AnnotationGeometry.Path"/> (a river); 0 = default.
    /// Ignored for an area and for annotation paths (which stroke at a fixed screen width).</summary>
    public double Width { get; set; }

    public bool IsArea => Geometry == AnnotationGeometry.Area;

    public bool IsSalt => Water.Equals("salt", StringComparison.OrdinalIgnoreCase);

    /// <summary>A short, unique-enough id for a new shape: its kind (or "ann") plus 8 random hex.</summary>
    public static string NewId(string? kind = null)
    {
        var prefix = string.IsNullOrWhiteSpace(kind) ? "ann" : kind.Trim().ToLowerInvariant();
        return $"{prefix}-{Guid.NewGuid().ToString("N")[..8]}";
    }

    /// <summary>When true the shape cannot be reshaped, moved or deleted on the map or from the list. It can still be
    /// selected, relabelled, recoloured and unlocked. Saved as <c>locked: true</c>; absent means unlocked.</summary>
    public bool Locked { get; set; }

    public Annotation Clone() => new(Id, Label, Color, Geometry, new List<(double, double)>(Points), Kind, Water, Width)
    {
        Locked = Locked,
    };
}

/// <summary>
/// A layer of editable map shapes, as a GeoJSON <c>FeatureCollection</c> in UE world centimetres. Backs two overlays that
/// share one model and one editor: your own hand-drawn annotations (saved per edition), and the dev-only water overlay
/// (areas and paths traced from the base-game map, which supersedes the mined water once loaded). GeoJSON so the layers
/// are portable.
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
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,   // omit the water-only props on a plain annotation
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    /// <summary>Reads a shapes GeoJSON file (annotations or water overlay).</summary>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="InvalidDataException">The content is not valid shapes GeoJSON.</exception>
    public static AnnotationLayer Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    /// <summary>Reads shapes GeoJSON from a stream.</summary>
    /// <exception cref="InvalidDataException">The content is not valid shapes GeoJSON.</exception>
    public static AnnotationLayer Read(Stream stream)
    {
        FeatureCollectionDto file;
        try
        {
            file = JsonSerializer.Deserialize<FeatureCollectionDto>(stream, ReadOptions)
                   ?? throw new InvalidDataException("Empty shapes file.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Not valid shapes GeoJSON: " + ex.Message, ex);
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
            // "label" is the current key; "name" is read as a fallback so the bundled water-overlay seed (which used
            // "name") still loads after the water model folded into this one.
            var label = !string.IsNullOrEmpty(p.Label) ? p.Label : (p.Name ?? "");
            shapes.Add(new Annotation(
                p.Id ?? "", label, p.Color ?? "",
                isArea ? AnnotationGeometry.Area : AnnotationGeometry.Path, pts,
                p.Kind ?? "", NormalizeWater(p.Water), p.Width) { Locked = p.Locked == true });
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
            Generator = "SACC shapes",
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
            Properties = new PropertiesDto
            {
                Id = a.Id, Label = a.Label, Color = a.Color,
                Kind = string.IsNullOrEmpty(a.Kind) ? null : a.Kind,
                Water = string.IsNullOrEmpty(a.Water) ? null : a.Water,
                Width = a.Geometry == AnnotationGeometry.Path ? a.Width : 0,
                Locked = a.Locked ? true : null,
            },
        };
    }

    private static double[][] Ring(IReadOnlyList<(double X, double Y)> pts) =>
        pts.Select(p => new[] { p.X, p.Y }).ToArray();

    /// <summary>Seeds a water overlay from the mined water bodies, so the editor always has something to start from even
    /// before a traced GeoJSON seed is dropped in. Rivers mined as a centreline become a path; everything else an area.</summary>
    public static AnnotationLayer FromWaterBodies(IEnumerable<WaterBody> bodies)
    {
        var shapes = new List<Annotation>();
        foreach (var w in bodies)
        {
            if (w.IsLand) continue;   // islands are cut-outs, not water to edit
            var pts = w.Points.Select(p => (p.X, p.Y)).ToList();
            var water = w.IsSaltwater ? "salt" : "fresh";
            if (!w.IsClosed && !w.Filled)
            {
                if (pts.Count < 2) continue;
                shapes.Add(new Annotation(Annotation.NewId(w.Kind), w.Name, "", AnnotationGeometry.Path, pts,
                    w.Kind, water, w.Width > 0 ? w.Width : 730));
            }
            else
            {
                if (pts.Count < 3) continue;
                shapes.Add(new Annotation(Annotation.NewId(w.Kind), w.Name, "", AnnotationGeometry.Area, Unclose(pts),
                    w.Kind, water));
            }
        }

        return new AnnotationLayer(shapes);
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
        string.Equals(water, "salt", StringComparison.OrdinalIgnoreCase) ? "salt"
        : string.Equals(water, "fresh", StringComparison.OrdinalIgnoreCase) ? "fresh"
        : "";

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
        public string? Name { get; set; }    // legacy water-overlay key, read as a label fallback
        public string? Color { get; set; }
        public string? Kind { get; set; }
        public string? Water { get; set; }
        public double Width { get; set; }
        public bool? Locked { get; set; }    // written only when true; absent on older files (reads as unlocked)
    }
}
