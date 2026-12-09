using Sacc.Core.Model;

namespace Sacc.Core;

/// <summary>
/// Pure planar geometry over world-centimetre coordinates — the spatial predicates that targeting, filters and
/// watchboxes (Phase D) are built on. Every method is allocation-free and deterministic. Point-in-polygon uses
/// the even-odd ray-cast rule and works for convex or concave rings; the first and last vertices are joined
/// automatically, so a ring need not repeat its start point. Distances use the world's X/Y plane (centimetres)
/// and ignore Z — SCUM's map is read top-down.
/// </summary>
public static class Geo
{
    /// <summary>
    /// Whether the point (<paramref name="x"/>, <paramref name="y"/>) lies inside the polygon given by its
    /// vertices in world cm. Fewer than three vertices is never inside. Points exactly on an edge or vertex are
    /// not guaranteed either way (standard ray-cast), which is immaterial at centimetre scale.
    /// </summary>
    public static bool PointInPolygon(IReadOnlyList<(double X, double Y)> polygon, double x, double y)
    {
        var n = polygon.Count;
        if (n < 3) return false;
        var inside = false;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var (ax, ay) = polygon[i];
            var (bx, by) = polygon[j];
            if (((ay > y) != (by > y)) && (x < (bx - ax) * (y - ay) / (by - ay) + ax))
                inside = !inside;
        }
        return inside;
    }

    /// <summary>Whether a world position lies inside the polygon (its X/Y; Z ignored).</summary>
    public static bool PointInPolygon(IReadOnlyList<(double X, double Y)> polygon, Vec3 p) =>
        PointInPolygon(polygon, p.X, p.Y);

    /// <summary>Planar (X/Y) distance between two world positions, in centimetres.</summary>
    public static double DistanceCm(Vec3 a, Vec3 b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>
    /// Whether two world positions are within <paramref name="cm"/> of each other on the X/Y plane. Compared
    /// squared, so no square root. A non-positive radius is never within range.
    /// </summary>
    public static bool WithinRangeCm(Vec3 a, Vec3 b, double cm)
    {
        if (cm <= 0) return false;
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return dx * dx + dy * dy <= cm * cm;
    }
}
