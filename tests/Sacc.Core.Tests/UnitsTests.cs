using Sacc.Core;
using Sacc.Core.Model;
using Xunit;

namespace Sacc.Core.Tests;

public class UnitsTests
{
    [Fact]
    public void HeightInFeetAndMetres()
    {
        Assert.Equal("1,122 ft", Units.FormatHeight(342, HeightUnit.Feet));
        Assert.Equal("342 m", Units.FormatHeight(342, HeightUnit.Metres));
        Assert.Equal("0 ft", Units.FormatHeight(0, HeightUnit.Feet));
    }

    [Fact]
    public void MetricDistanceSwitchesToKmAtAKilometre()
    {
        Assert.Equal("850 m", Units.FormatDistance(850, DistanceUnit.Metric));
        Assert.Equal("1.2 km", Units.FormatDistance(1200, DistanceUnit.Metric));
        Assert.Equal("1.0 km", Units.FormatDistance(1000, DistanceUnit.Metric));
    }

    [Fact]
    public void ImperialDistanceSwitchesToMilesAtAMile()
    {
        Assert.Equal("1,640 ft", Units.FormatDistance(500, DistanceUnit.Imperial));   // 500 m ≈ 1640 ft
        Assert.Equal("1.0 mi", Units.FormatDistance(1609.344, DistanceUnit.Imperial)); // exactly a mile
        Assert.Equal("2.0 mi", Units.FormatDistance(3218.688, DistanceUnit.Imperial));
    }
}
