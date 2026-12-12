using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class AltitudeTests
{
    [Fact]
    public void MslIsHeightAboveSeaLevelInMetres()
    {
        Assert.Equal(0.0, Altitude.MslMetres(0));           // at the water plane
        Assert.Equal(342.0, Altitude.MslMetres(34200));     // 342 m up
        Assert.Equal(-5.0, Altitude.MslMetres(-500));       // below sea level
    }

    [Fact]
    public void AglIsHeightAboveTheGroundInMetres()
    {
        // Player at 345 m over ground at 340 m → 5 m AGL.
        Assert.Equal(5.0, Altitude.AglMetres(34500, 34000)!.Value, 6);
        // Standing on the ground → ~0.
        Assert.Equal(0.0, Altitude.AglMetres(34000, 34000)!.Value, 6);
    }

    [Fact]
    public void AglIsNegativeBelowTheSampledTerrain()
    {
        Assert.Equal(-3.0, Altitude.AglMetres(33700, 34000)!.Value, 6);
    }

    [Fact]
    public void AglIsNullWhenGroundUnknown()
    {
        Assert.Null(Altitude.AglMetres(34500, null));
    }
}
