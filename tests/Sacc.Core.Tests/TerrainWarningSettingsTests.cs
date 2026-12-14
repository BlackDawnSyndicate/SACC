using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class TerrainWarningSettingsTests
{
    // Flat ground at 0 m. Aircraft at 100 m, descending 10 m/s: the path reaches 30 m (default clearance) at t = 7 s.
    private static readonly Func<double, double, double?> Flat = (_, _) => 0.0;

    [Fact]
    public void Default_lookahead_and_clearance_warn_on_a_steep_descent()
    {
        var r = TerrainPrediction.Evaluate(Flat, 0, 0, 100, 0, 0, -10, lookaheadS: 10, clearanceM: 30);
        Assert.True(r.Warn);
    }

    [Fact]
    public void A_shorter_lookahead_stops_the_warning_before_the_path_reaches_the_ground()
    {
        var r = TerrainPrediction.Evaluate(Flat, 0, 0, 100, 0, 0, -10, lookaheadS: 5, clearanceM: 30);
        Assert.False(r.Warn);
    }

    [Fact]
    public void Zero_clearance_only_warns_on_contact()
    {
        Assert.False(TerrainPrediction.Evaluate(Flat, 0, 0, 100, 0, 0, -10, lookaheadS: 10, clearanceM: 0).Warn);
        Assert.True(TerrainPrediction.Evaluate(Flat, 0, 0, 100, 0, 0, -10, lookaheadS: 10, clearanceM: 5).Warn);
    }
}
