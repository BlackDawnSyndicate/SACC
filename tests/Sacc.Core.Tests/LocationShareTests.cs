using Sacc.Core;

namespace Sacc.Core.Tests;

public class LocationShareTests
{
    private static SharedLocation Sample() => new()
    {
        Id = "d:1234567890", Name = "Bob", SteamId = "76561198000000001", DiscordId = "1234567890", DiscordName = "bob",
        X = -833094.5, Y = -473196.5, Z = 1234.5,
        Updated = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000),
    };

    [Fact]
    public void RoundTripsThroughAMessage()
    {
        var loc = Sample();
        var msg = LocationShare.Encode(loc);
        Assert.StartsWith(LocationShare.Prefix, msg);

        var back = LocationShare.TryParse(msg);
        Assert.NotNull(back);
        Assert.Equal(loc.Id, back!.Id);
        Assert.Equal(loc.Name, back.Name);
        Assert.Equal(loc.SteamId, back.SteamId);
        Assert.Equal(loc.DiscordId, back.DiscordId);
        Assert.Equal(loc.DiscordName, back.DiscordName);
        Assert.Equal(loc.X, back.X);
        Assert.Equal(loc.Y, back.Y);
        Assert.Equal(loc.Z, back.Z);
        Assert.Equal(loc.Updated, back.Updated);
    }

    [Fact]
    public void OmitsIdentityFieldsWhenAbsentAndStillParses()
    {
        var loc = new SharedLocation { Id = "i:guid", Name = "Anon", X = 1, Y = 2, Z = 3, Updated = DateTimeOffset.UtcNow };
        var msg = LocationShare.Encode(loc);
        Assert.DoesNotContain("\"s\"", msg);
        Assert.DoesNotContain("\"d\"", msg);

        var back = LocationShare.TryParse(msg);
        Assert.NotNull(back);
        Assert.Equal("", back!.SteamId);
        Assert.Equal("", back.DiscordId);
    }

    [Fact]
    public void IgnoresMessagesWithoutThePrefix()
    {
        Assert.Null(LocationShare.TryParse("just some chat"));
        Assert.Null(LocationShare.TryParse(""));
        Assert.Null(LocationShare.TryParse(null));
    }

    [Fact]
    public void IgnoresMalformedOrIdlessPayloads()
    {
        Assert.Null(LocationShare.TryParse(LocationShare.Prefix + "{ not json"));
        Assert.Null(LocationShare.TryParse(LocationShare.Prefix + "{\"name\":\"NoId\",\"x\":1}")); // missing id
    }

    [Fact]
    public void StalenessComparesAgainstNow()
    {
        var loc = Sample();
        var now = loc.Updated + TimeSpan.FromMinutes(10);
        Assert.True(loc.IsStale(now, TimeSpan.FromMinutes(5)));
        Assert.False(loc.IsStale(now, TimeSpan.FromMinutes(15)));
    }
}
