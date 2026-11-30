using System.Text;
using Sacc.Core;

namespace Sacc.Core.Tests;

public class WaterOverlayTests
{
    private static WaterOverlay ReadJson(string json) =>
        WaterOverlay.Read(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    private static string WriteJson(WaterOverlay overlay)
    {
        using var ms = new MemoryStream();
        overlay.Write(ms);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    [Fact]
    public void ReadsAPolygonAndALineString()
    {
        const string json = """
            {"type":"FeatureCollection","features":[
              {"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[0,0],[100,0],[100,100],[0,100],[0,0]]]},
               "properties":{"id":"lake-1","kind":"lake","water":"fresh","name":"Big Lake"}},
              {"type":"Feature","geometry":{"type":"LineString","coordinates":[[0,0],[500,500],[900,200]]},
               "properties":{"id":"river-1","kind":"river","water":"fresh","width":730}}
            ]}
            """;
        var overlay = ReadJson(json);

        Assert.Equal(2, overlay.Features.Count);

        var lake = overlay.Features[0];
        Assert.Equal(WaterGeometry.Area, lake.Geometry);
        Assert.Equal("Big Lake", lake.Name);
        Assert.False(lake.IsSalt);
        // The closing duplicate vertex is dropped: a square is four points in memory, not five.
        Assert.Equal(4, lake.Points.Count);

        var river = overlay.Features[1];
        Assert.Equal(WaterGeometry.Path, river.Geometry);
        Assert.Equal(3, river.Points.Count);
        Assert.Equal(730, river.Width);
    }

    [Fact]
    public void RoundTripsAreaAndPathThroughGeoJson()
    {
        var overlay = new WaterOverlay(new List<WaterFeature>
        {
            new("sea-1", "sea", "salt", "", WaterGeometry.Area,
                new List<(double, double)> { (0, 0), (10, 0), (10, 10), (0, 10) }),
            new("creek-1", "stream", "fresh", "Creek", WaterGeometry.Path,
                new List<(double, double)> { (1, 1), (2, 2), (3, 1) }, 300),
        });

        var reloaded = ReadJson(WriteJson(overlay));

        Assert.Equal(2, reloaded.Features.Count);
        var sea = reloaded.Features[0];
        Assert.Equal(WaterGeometry.Area, sea.Geometry);
        Assert.True(sea.IsSalt);
        Assert.Equal(4, sea.Points.Count);                 // still unclosed in memory after the round trip
        Assert.Equal((10.0, 10.0), sea.Points[2]);

        var creek = reloaded.Features[1];
        Assert.Equal(WaterGeometry.Path, creek.Geometry);
        Assert.Equal(300, creek.Width);
        Assert.Equal(3, creek.Points.Count);
    }

    [Fact]
    public void WrittenPolygonRingIsClosed()
    {
        var overlay = new WaterOverlay(new List<WaterFeature>
        {
            new("p", "lake", "fresh", "", WaterGeometry.Area,
                new List<(double, double)> { (0, 0), (10, 0), (10, 10), (0, 10) }),
        });

        var json = WriteJson(overlay);
        Assert.Contains("\"Polygon\"", json);
        Assert.Contains(WaterOverlay.Crs, json);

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
        var overlay = ReadJson(json);

        // The Point is unsupported; the 2-vertex polygon is too small to be an area; only the line survives.
        Assert.Single(overlay.Features);
        Assert.Equal(WaterGeometry.Path, overlay.Features[0].Geometry);
    }

    [Fact]
    public void BadJsonThrowsInvalidData()
    {
        Assert.Throws<InvalidDataException>(() => ReadJson("{ not json"));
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

        var overlay = WaterOverlay.FromWaterBodies(bodies);

        // The island (a cut-out, not water) is dropped; sea + lake become areas, the river a path.
        Assert.Equal(3, overlay.Features.Count);
        Assert.True(overlay.Features[0].IsSalt);
        Assert.Equal(WaterGeometry.Area, overlay.Features[1].Geometry);
        var river = overlay.Features[2];
        Assert.Equal(WaterGeometry.Path, river.Geometry);
        Assert.Equal(500, river.Width);
    }
}
