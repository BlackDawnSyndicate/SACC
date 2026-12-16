using System.Text;
using Sacc.Core;

namespace Sacc.Core.Tests;

public class AnnotationLayerTests
{
    private static AnnotationLayer ReadJson(string json) =>
        AnnotationLayer.Read(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    private static string WriteJson(AnnotationLayer layer)
    {
        using var ms = new MemoryStream();
        layer.Write(ms);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    [Fact]
    public void ReadsAnAreaAndAPath()
    {
        const string json = """
            {"type":"FeatureCollection","features":[
              {"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[0,0],[100,0],[100,100],[0,100],[0,0]]]},
               "properties":{"id":"a-1","label":"Zone","color":"Red"}},
              {"type":"Feature","geometry":{"type":"LineString","coordinates":[[0,0],[500,500],[900,200]]},
               "properties":{"id":"p-1","label":"Route","color":""}}
            ]}
            """;
        var layer = ReadJson(json);

        Assert.Equal(2, layer.Shapes.Count);

        var area = layer.Shapes[0];
        Assert.Equal(AnnotationGeometry.Area, area.Geometry);
        Assert.Equal("Zone", area.Label);
        Assert.Equal("Red", area.Color);
        // The closing duplicate vertex is dropped: a square is four points in memory, not five.
        Assert.Equal(4, area.Points.Count);

        var path = layer.Shapes[1];
        Assert.Equal(AnnotationGeometry.Path, path.Geometry);
        Assert.Equal(3, path.Points.Count);
        Assert.Equal("Route", path.Label);
        Assert.Equal("", path.Color);
    }

    [Fact]
    public void RoundTripsAreaAndPathThroughGeoJson()
    {
        var layer = new AnnotationLayer(new List<Annotation>
        {
            new("a-1", "Keep out", "Magenta", AnnotationGeometry.Area,
                new List<(double, double)> { (0, 0), (10, 0), (10, 10), (0, 10) }),
            new("p-1", "", "Cyan", AnnotationGeometry.Path,
                new List<(double, double)> { (1, 1), (2, 2), (3, 1) }),
        });

        var reloaded = ReadJson(WriteJson(layer));

        Assert.Equal(2, reloaded.Shapes.Count);
        var area = reloaded.Shapes[0];
        Assert.Equal(AnnotationGeometry.Area, area.Geometry);
        Assert.Equal("Keep out", area.Label);
        Assert.Equal("Magenta", area.Color);
        Assert.Equal(4, area.Points.Count);                 // still unclosed in memory after the round trip
        Assert.Equal((10.0, 10.0), area.Points[2]);

        var path = reloaded.Shapes[1];
        Assert.Equal(AnnotationGeometry.Path, path.Geometry);
        Assert.Equal("", path.Label);
        Assert.Equal(3, path.Points.Count);
    }

    [Fact]
    public void WrittenPolygonRingIsClosed()
    {
        var layer = new AnnotationLayer(new List<Annotation>
        {
            new("a", "", "", AnnotationGeometry.Area,
                new List<(double, double)> { (0, 0), (10, 0), (10, 10), (0, 10) }),
        });

        var json = WriteJson(layer);
        Assert.Contains("\"Polygon\"", json);
        Assert.Contains(AnnotationLayer.Crs, json);

        // A GeoJSON ring repeats its first vertex at the end: 4 vertices in memory → 5 on disk, first == last.
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var ring = doc.RootElement.GetProperty("features")[0].GetProperty("geometry").GetProperty("coordinates")[0];
        var last = ring.GetArrayLength() - 1;
        Assert.Equal(5, ring.GetArrayLength());
        Assert.Equal(ring[0][0].GetDouble(), ring[last][0].GetDouble());
        Assert.Equal(ring[0][1].GetDouble(), ring[last][1].GetDouble());
    }

    [Fact]
    public void SkipsMalformedAndUnsupportedGeometry()
    {
        const string json = """
            {"type":"FeatureCollection","features":[
              {"type":"Feature","geometry":{"type":"Point","coordinates":[0,0]},"properties":{}},
              {"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[0,0],[1,1]]]},"properties":{}},
              {"type":"Feature","geometry":{"type":"LineString","coordinates":[[5,5],[6,6]]},"properties":{}}
            ]}
            """;
        var layer = ReadJson(json);

        // The Point is unsupported; the 2-vertex polygon is too small to be an area; only the line survives.
        Assert.Single(layer.Shapes);
        Assert.Equal(AnnotationGeometry.Path, layer.Shapes[0].Geometry);
    }

    [Fact]
    public void MissingPropertiesDefaultToBlankLabelAndColour()
    {
        const string json = """
            {"type":"FeatureCollection","features":[
              {"type":"Feature","geometry":{"type":"LineString","coordinates":[[5,5],[6,6]]}}
            ]}
            """;
        var shape = Assert.Single(ReadJson(json).Shapes);
        Assert.Equal("", shape.Label);
        Assert.Equal("", shape.Color);
        Assert.False(string.IsNullOrWhiteSpace(shape.Id));   // a stable id is minted when the file omits one
    }

    [Fact]
    public void BadJsonThrowsInvalidData()
    {
        Assert.Throws<InvalidDataException>(() => ReadJson("{ not json"));
    }

    [Fact]
    public void ReadsWaterKindSaltAndWidth()
    {
        // The water overlay folded into this model: a shape can carry kind/water/width, and the legacy "name" key is
        // read as a label fallback (the bundled water seed used "name").
        const string json = """
            {"type":"FeatureCollection","features":[
              {"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[0,0],[100,0],[100,100],[0,100],[0,0]]]},
               "properties":{"id":"sea-1","kind":"sea","water":"salt","name":"The Sea"}},
              {"type":"Feature","geometry":{"type":"LineString","coordinates":[[0,0],[500,500],[900,200]]},
               "properties":{"id":"river-1","kind":"river","water":"fresh","width":730}}
            ]}
            """;
        var layer = ReadJson(json);

        var sea = layer.Shapes[0];
        Assert.True(sea.IsSalt);
        Assert.Equal("sea", sea.Kind);
        Assert.Equal("The Sea", sea.Label);   // read from the legacy "name" key

        var river = layer.Shapes[1];
        Assert.False(river.IsSalt);
        Assert.Equal(730, river.Width);
    }

    [Fact]
    public void RoundTripsWaterFields()
    {
        var layer = new AnnotationLayer(new List<Annotation>
        {
            new("sea-1", "", "", AnnotationGeometry.Area,
                new List<(double, double)> { (0, 0), (10, 0), (10, 10), (0, 10) }, kind: "sea", water: "salt"),
            new("creek-1", "Creek", "", AnnotationGeometry.Path,
                new List<(double, double)> { (1, 1), (2, 2), (3, 1) }, kind: "stream", water: "fresh", width: 300),
        });

        var reloaded = ReadJson(WriteJson(layer));

        var sea = reloaded.Shapes[0];
        Assert.True(sea.IsSalt);
        Assert.Equal("sea", sea.Kind);

        var creek = reloaded.Shapes[1];
        Assert.Equal(AnnotationGeometry.Path, creek.Geometry);
        Assert.Equal("fresh", creek.Water);
        Assert.Equal(300, creek.Width);
        Assert.Equal("Creek", creek.Label);
    }

    [Fact]
    public void PlainAnnotationOmitsWaterFields()
    {
        var layer = new AnnotationLayer(new List<Annotation>
        {
            new("a", "Zone", "Red", AnnotationGeometry.Area,
                new List<(double, double)> { (0, 0), (10, 0), (10, 10) }),
        });
        var json = WriteJson(layer);

        // A plain annotation leaves kind/water/width out of the file (null-omitted / 0 for an area).
        Assert.DoesNotContain("\"kind\"", json);
        Assert.DoesNotContain("\"water\"", json);
        var shape = Assert.Single(ReadJson(json).Shapes);
        Assert.Equal("", shape.Kind);
        Assert.False(shape.IsSalt);
    }

    [Fact]
    public void SeedsFromMinedWaterBodies()
    {
        var bodies = new List<WaterBody>
        {
            new("ocean", "The Sea", new List<(double, double, double)> { (0, 0, 0), (100, 0, 0), (100, 100, 0), (0, 100, 0) }),
            new("lake", "Pond", new List<(double, double, double)> { (10, 10, 0), (20, 10, 0), (15, 20, 0) }),
            new("river", "Brook", new List<(double, double, double)> { (0, 0, 0), (50, 50, 0) }, Width: 500),
            new("island", "Islet", new List<(double, double, double)> { (1, 1, 0), (2, 1, 0), (2, 2, 0) }),
        };

        var layer = AnnotationLayer.FromWaterBodies(bodies);

        // The island (a cut-out, not water) is dropped; sea + lake become areas, the river a path.
        Assert.Equal(3, layer.Shapes.Count);
        Assert.True(layer.Shapes[0].IsSalt);
        Assert.Equal(AnnotationGeometry.Area, layer.Shapes[1].Geometry);
        var river = layer.Shapes[2];
        Assert.Equal(AnnotationGeometry.Path, river.Geometry);
        Assert.Equal(500, river.Width);
    }

    [Fact]
    public void CloneIsIndependent()
    {
        var original = new Annotation("a", "L", "Red", AnnotationGeometry.Path,
            new List<(double, double)> { (0, 0), (1, 1) });
        var clone = original.Clone();
        clone.Points[0] = (9, 9);
        clone.Label = "changed";

        Assert.Equal((0.0, 0.0), original.Points[0]);
        Assert.Equal("L", original.Label);
        Assert.Equal("a", clone.Id);
    }

    [Fact]
    public void LockedFlagRoundTripsAndOlderFilesReadUnlocked()
    {
        const string json = """
            {"type":"FeatureCollection","features":[
              {"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[0,0],[100,0],[100,100],[0,0]]]},
               "properties":{"id":"a-1","label":"Locked","locked":true}},
              {"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[0,0],[100,0],[100,100],[0,0]]]},
               "properties":{"id":"a-2","label":"Old"}}
            ]}
            """;
        var layer = ReadJson(json);
        Assert.True(layer.Shapes[0].Locked);
        Assert.False(layer.Shapes[1].Locked);

        var written = WriteJson(layer);
        Assert.Contains("\"locked\": true", written);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(written, "\"locked\"").Count);
        Assert.True(ReadJson(written).Shapes[0].Locked);
        Assert.False(ReadJson(written).Shapes[1].Locked);
    }
}
