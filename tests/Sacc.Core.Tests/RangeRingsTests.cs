using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class RangeRingsTests
{
    [Theory]
    [InlineData(100, 500, 5)]   // exact multiple: outer ring counts
    [InlineData(100, 550, 5)]   // partial last step doesn't add a ring
    [InlineData(100, 600, 6)]
    [InlineData(250, 1000, 4)]
    [InlineData(0, 500, 0)]      // non-positive step
    [InlineData(100, 0, 0)]      // non-positive range
    [InlineData(100, -200, 0)]
    public void CountForRange_counts_rings_up_to_and_including_the_outer(double step, double outer, int expected)
        => Assert.Equal(expected, RangeRings.CountForRange(step, outer));

    [Fact]
    public void Radii_are_step_multiples_innermost_first()
        => Assert.Equal(new double[] { 100, 200, 300, 400, 500 }, RangeRings.Radii(100, 5));

    [Fact]
    public void Radii_is_empty_for_non_positive_inputs()
    {
        Assert.Empty(RangeRings.Radii(0, 5));
        Assert.Empty(RangeRings.Radii(100, 0));
        Assert.Empty(RangeRings.Radii(-10, 5));
        Assert.Empty(RangeRings.Radii(100, -3));
    }

    [Fact]
    public void Radii_is_clamped_to_the_max()
    {
        var radii = RangeRings.Radii(10, 1000);
        Assert.Equal(RangeRings.MaxRings, radii.Count);
        Assert.Equal(10, radii[0]);
        Assert.Equal(10.0 * RangeRings.MaxRings, radii[^1]);
    }

    [Fact]
    public void A_count_based_plan_over_the_cap_is_detectable_by_the_caller()
    {
        // The caller decides the requested count (here, by count); it exceeds the cap, so it should warn and the
        // produced list is still clamped to a safe length.
        const int requested = 250;
        Assert.True(requested > RangeRings.MaxRings);
        Assert.Equal(RangeRings.MaxRings, RangeRings.Radii(50, requested).Count);
    }
}
