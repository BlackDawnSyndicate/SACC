using System;
using System.Collections.Generic;
using System.Linq;
using Sacc.Core.Intel;
using Sacc.Core.Model;
using Xunit;

namespace Sacc.Core.Tests;

public class HeatMapTests
{
    private static readonly DateTime T0 = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);

    private static Observation At(double x, double y, DateTime? t = null) =>
        new(EntityKind.Player, "7656119", t ?? T0, new Vec3(x, y, 0));

    [Fact]
    public void EmptyInputIsEmpty() => Assert.True(HeatMap.Build(Array.Empty<Observation>(), 1000).IsEmpty);

    [Fact]
    public void NonPositiveCellSizeIsEmpty() =>
        Assert.True(HeatMap.Build(new[] { At(0, 0) }, 0).IsEmpty);

    [Fact]
    public void ObservationsWithoutPositionAreSkipped()
    {
        var obs = new[] { new Observation(EntityKind.Player, "x", T0, null), At(10, 10) };
        var r = HeatMap.Build(obs, 1000);
        Assert.Single(r.Cells);
        Assert.Equal(1, r.Max);
    }

    [Fact]
    public void SameCellAccumulates()
    {
        var r = HeatMap.Build(new[] { At(100, 100), At(200, 200), At(900, 50) }, 1000);
        Assert.Single(r.Cells);              // all three fall in cell (0,0) for a 1000-cm grid
        Assert.Equal(3, r.Cells[0].Count);
        Assert.Equal(3, r.Max);
    }

    [Fact]
    public void DistinctCellsAreSeparate()
    {
        var r = HeatMap.Build(new[] { At(100, 100), At(1500, 100) }, 1000);
        Assert.Equal(2, r.Cells.Count);
        Assert.Equal(1, r.Max);
        Assert.Contains(r.Cells, c => c is { Col: 0, Row: 0 });
        Assert.Contains(r.Cells, c => c is { Col: 1, Row: 0 });
    }

    [Fact]
    public void NegativeCoordinatesFloorToNegativeCells()
    {
        var r = HeatMap.Build(new[] { At(-50, -50) }, 1000);
        Assert.Equal(-1, r.Cells[0].Col);
        Assert.Equal(-1, r.Cells[0].Row);
    }

    [Fact]
    public void WindowBoundsAreInclusiveAndFilter()
    {
        var obs = new[]
        {
            At(100, 100, T0.AddMinutes(-10)),   // before window
            At(100, 100, T0),                   // on lower bound (kept)
            At(100, 100, T0.AddMinutes(10)),    // on upper bound (kept)
            At(100, 100, T0.AddMinutes(20)),    // after window
        };
        var r = HeatMap.Build(obs, 1000, from: T0, to: T0.AddMinutes(10));
        Assert.Equal(2, r.Cells.Single().Count);
    }

    [Fact]
    public void IntensityNormalisesToBusiestCell()
    {
        // cell A gets 3, cell B gets 1.
        var obs = new[] { At(100, 100), At(150, 150), At(200, 200), At(1500, 100) };
        var r = HeatMap.Build(obs, 1000);
        var a = r.Cells.Single(c => c.Col == 0);
        var b = r.Cells.Single(c => c.Col == 1);
        Assert.Equal(1.0, r.Intensity(a), 3);
        Assert.Equal(1.0 / 3.0, r.Intensity(b), 3);
    }

    [Fact]
    public void CellGeometryHelpers()
    {
        var c = new HeatCell(2, -3, 5);
        Assert.Equal(2000, c.MinX(1000), 3);      // 2 * 1000
        Assert.Equal(-3000, c.MinY(1000), 3);     // -3 * 1000
        Assert.Equal(2500, c.CenterX(1000), 3);   // (2 + 0.5) * 1000
        Assert.Equal(-2500, c.CenterY(1000), 3);  // (-3 + 0.5) * 1000
    }
}
