using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class CoordinatedTurnTests
{
    [Fact]
    public void StraightFlight_IsWingsLevel()
    {
        Assert.Equal(0, CoordinatedTurn.BankDegrees(360, 0), 6);
    }

    [Fact]
    public void BelowMinSpeed_IsWingsLevel()
    {
        // Even a hard apparent turn is ignored when nearly stopped (course is meaningless there).
        Assert.Equal(0, CoordinatedTurn.BankDegrees(5, 30), 6);
    }

    [Fact]
    public void StandardRateTurn_MatchesCoordinatedTurnFormula()
    {
        // 100 m/s (360 km/h), 3°/s: tan(bank) = V·ω/g = 100·0.05236/9.80665 → ~28.1°.
        var bank = CoordinatedTurn.BankDegrees(360, 3.0);
        Assert.Equal(28.11, bank, 1);
    }

    [Theory]
    [InlineData(3.0)]    // right turn → right (positive) bank
    [InlineData(-3.0)]   // left turn → left (negative) bank
    public void TurnDirectionSetsBankSign(double turnRate)
    {
        var bank = CoordinatedTurn.BankDegrees(360, turnRate);
        Assert.Equal(Math.Sign(turnRate), Math.Sign(bank));
    }

    [Fact]
    public void ExtremeTurnRate_IsClampedToMax()
    {
        Assert.Equal(60, CoordinatedTurn.BankDegrees(360, 1000), 6);
        Assert.Equal(-60, CoordinatedTurn.BankDegrees(360, -1000), 6);
    }

    [Theory]
    [InlineData(double.NaN, 3.0)]
    [InlineData(360, double.PositiveInfinity)]
    public void NonFiniteInputs_AreWingsLevel(double gs, double rate)
    {
        Assert.Equal(0, CoordinatedTurn.BankDegrees(gs, rate), 6);
    }
}
