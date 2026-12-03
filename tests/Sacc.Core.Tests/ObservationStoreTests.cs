using Sacc.Core.Intel;
using Sacc.Core.Model;
using Xunit;

namespace Sacc.Core.Tests;

public class ObservationStoreTests
{
    private static readonly DateTime When = new(2026, 5, 1, 8, 30, 15, DateTimeKind.Utc);

    [Fact]
    public void RoundTrips_FullObservation()
    {
        var o = new Observation(EntityKind.Vehicle, "V42", When, new Vec3(100, 200, 300), "Kinglet", "game",
            new Dictionary<string, string> { ["owner"] = "76561190000" });

        var back = ObservationStore.TryParseLine(ObservationStore.ToLine(o));

        Assert.NotNull(back);
        Assert.Equal(EntityKind.Vehicle, back!.Kind);
        Assert.Equal("V42", back.Id);
        Assert.Equal(When, back.Time);
        Assert.Equal(DateTimeKind.Utc, back.Time.Kind);
        Assert.Equal(new Vec3(100, 200, 300), back.Position);
        Assert.Equal("Kinglet", back.Name);
        Assert.Equal("game", back.Source);
        Assert.Equal("76561190000", back.Attributes!["owner"]);
    }

    [Fact]
    public void RoundTrips_WithoutPositionOrAttributes()
    {
        var o = new Observation(EntityKind.Player, "76561", When, null, "Phoenix", "game");

        var back = ObservationStore.TryParseLine(ObservationStore.ToLine(o));

        Assert.NotNull(back);
        Assert.Null(back!.Position);
        Assert.Null(back.Attributes);
        Assert.Equal("Phoenix", back.Name);
    }

    [Fact]
    public void ToLine_IsASingleLine()
    {
        var line = ObservationStore.ToLine(new Observation(EntityKind.Flag, "F1", When, new Vec3(1, 2, 3)));

        Assert.DoesNotContain('\n', line);
        Assert.DoesNotContain('\r', line);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json at all")]
    [InlineData("{\"kind\":\"Player\"}")]          // no id
    [InlineData("{\"id\":\"A\",\"kind\":\"Wat\"}")] // unknown kind
    public void BadLine_ParsesToNull(string line)
    {
        Assert.Null(ObservationStore.TryParseLine(line));
    }

    [Fact]
    public void Load_SkipsBlankAndDamagedLines()
    {
        var good = ObservationStore.ToLine(new Observation(EntityKind.Player, "A", When, new Vec3(1, 1, 1)));

        var loaded = ObservationStore.Load(new[] { good, "garbage", "", good }).ToList();

        Assert.Equal(2, loaded.Count);
        Assert.All(loaded, o => Assert.Equal("A", o.Id));
    }
}
