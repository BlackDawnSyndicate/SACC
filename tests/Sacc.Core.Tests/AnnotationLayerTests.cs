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
}
