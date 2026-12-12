using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.Core.Tests;

public class GeoTests
{
    // A 100×100 square with its corner at the origin.
    private static readonly (double X, double Y)[] Square =
    {
        (0, 0), (0, 100), (100, 100), (100, 0),
    };

    // An L-shape (concave): the full bottom strip plus a left column, leaving the top-right quadrant outside.
    private static readonly (double X, double Y)[] LShape =
    {
        (0, 0), (0, 100), (50, 100), (50, 50), (100, 50), (100, 0),
    };

    [Fact]
    public void PointInsideSquare()
    {
        Assert.True(Geo.PointInPolygon(Square, 50, 50));
        Assert.True(Geo.PointInPolygon(Square, 1, 99));
    }

    [Fact]
    public void PointOutsideSquare()
    {
        Assert.False(Geo.PointInPolygon(Square, 150, 50));
        Assert.False(Geo.PointInPolygon(Square, -5, 50));
        Assert.False(Geo.PointInPolygon(Square, 50, 150));
        Assert.False(Geo.PointInPolygon(Square, 50, -1));
    }

    [Fact]
    public void DegeneratePolygonIsNeverInside()
    {
        Assert.False(Geo.PointInPolygon(Array.Empty<(double, double)>(), 0, 0));
        Assert.False(Geo.PointInPolygon(new[] { (0.0, 0.0) }, 0, 0));
        Assert.False(Geo.PointInPolygon(new[] { (0.0, 0.0), (10.0, 10.0) }, 5, 5));
    }

    [Fact]
    public void ConcavePolygonExcludesTheNotch()
    {
        Assert.True(Geo.PointInPolygon(LShape, 25, 25));    // in the left column
        Assert.True(Geo.PointInPolygon(LShape, 75, 25));    // in the bottom strip
        Assert.False(Geo.PointInPolygon(LShape, 75, 75));   // the cut-out top-right quadrant
    }

    [Fact]
    public void Vec3OverloadUsesXy()
    {
        Assert.True(Geo.PointInPolygon(Square, new Vec3(50, 50, 9999)));   // Z ignored
        Assert.False(Geo.PointInPolygon(Square, new Vec3(200, 50, 0)));
    }

    [Fact]
    public void DistanceIsPlanar()
    {
        Assert.Equal(500.0, Geo.DistanceCm(new Vec3(0, 0, 0), new Vec3(300, 400, 0)), 6);
        Assert.Equal(0.0, Geo.DistanceCm(new Vec3(7, 7, 0), new Vec3(7, 7, 500)), 6);   // Z ignored
    }

    [Fact]
    public void WithinRangeComparesXyOnly()
    {
        var a = new Vec3(0, 0, 0);
        Assert.True(Geo.WithinRangeCm(a, new Vec3(300, 400, 0), 500));    // exactly 500 away, radius 500 → within
        Assert.True(Geo.WithinRangeCm(a, new Vec3(300, 400, 0), 501));
        Assert.False(Geo.WithinRangeCm(a, new Vec3(300, 400, 0), 499));
        Assert.True(Geo.WithinRangeCm(a, new Vec3(0, 0, 100000), 1));     // far in Z, same X/Y → within
        Assert.False(Geo.WithinRangeCm(a, new Vec3(1, 0, 0), 0));         // non-positive radius
    }
}
