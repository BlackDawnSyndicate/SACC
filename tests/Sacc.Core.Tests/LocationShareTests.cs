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
    public void DepartReasonRoundTripsAndIsOmittedWhenLive()
    {
        var live = Sample();
        Assert.Equal(DepartReason.None, live.Depart);
        Assert.DoesNotContain("\"g\"", LocationShare.Encode(live));
        Assert.Equal(DepartReason.None, LocationShare.TryParse(LocationShare.Encode(live))!.Depart);

        var bye = live with { Depart = DepartReason.Closed };
        var back = LocationShare.TryParse(LocationShare.Encode(bye));
        Assert.Equal(DepartReason.Closed, back!.Depart);
    }

    [Fact]
    public void StatusRoundTripsAndIsOmittedWhenEmpty()
    {
        var quiet = Sample();
        Assert.Equal("", quiet.Status);
        Assert.DoesNotContain("\"ms\"", LocationShare.Encode(quiet), StringComparison.OrdinalIgnoreCase);

        var chatty = Sample() with { Status = "heading to the bunker, bring ammo" };
        var back = LocationShare.TryParse(LocationShare.Encode(chatty));
        Assert.Equal("heading to the bunker, bring ammo", back!.Status);
    }

    [Fact]
    public void ClampStatusCapsAt144BytesWithoutSplittingAChar()
    {
        Assert.Equal("", LocationShare.ClampStatus(null));
        Assert.Equal("", LocationShare.ClampStatus(""));

        var longText = new string('a', 200);
        var clamped = LocationShare.ClampStatus(longText);
        Assert.Equal(144, System.Text.Encoding.UTF8.GetByteCount(clamped));

        // Emoji are 4 UTF-8 bytes each; 40 of them = 160 bytes must trim to whole emoji within 144.
        var emoji = string.Concat(System.Linq.Enumerable.Repeat("😀", 40));
        var e = LocationShare.ClampStatus(emoji);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(e) <= 144);
        Assert.DoesNotContain('�', e);          // no replacement char
        Assert.False(e.Length > 0 && char.IsHighSurrogate(e[^1]));   // no dangling surrogate
    }

    [Fact]
    public void EncodeClampsAnOverlongStatus()
    {
        var loc = Sample() with { Status = new string('x', 500) };
        var back = LocationShare.TryParse(LocationShare.Encode(loc));
        Assert.Equal(144, System.Text.Encoding.UTF8.GetByteCount(back!.Status));
    }

    [Fact]
    public void StatusTagRoundTripsAndIsOmittedWhenNone()
    {
        var plain = Sample();
        Assert.Equal(ShareStatusTag.None, plain.Tag);
        Assert.DoesNotContain("\"st\"", LocationShare.Encode(plain), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ShareStatusTag.None, LocationShare.TryParse(LocationShare.Encode(plain))!.Tag);

        var mayday = Sample() with { Tag = ShareStatusTag.Mayday };
        Assert.Equal(ShareStatusTag.Mayday, LocationShare.TryParse(LocationShare.Encode(mayday))!.Tag);

        var ride = Sample() with { Tag = ShareStatusTag.NeedRide };
        Assert.Equal(ShareStatusTag.NeedRide, LocationShare.TryParse(LocationShare.Encode(ride))!.Tag);
    }

    [Fact]
    public void PresetsMapTagsToLabelsAndMessages()
    {
        Assert.Equal(ShareStatusTag.Mayday, ShareStatusPresets.For(ShareStatusTag.Mayday).Tag);
        Assert.Equal("MAYDAY!", ShareStatusPresets.Mayday.Message);
        Assert.Equal("Need a Ride.", ShareStatusPresets.NeedRide.Message);
        Assert.Equal("", ShareStatusPresets.For(ShareStatusTag.None).Message);
        Assert.Equal(3, ShareStatusPresets.All.Count);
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

    [Fact]
    public void IsExpiredHonoursTheConfiguredSecondsWindow()
    {
        var loc = Sample();
        var now = loc.Updated + TimeSpan.FromSeconds(90);
        Assert.True(loc.IsExpired(now, 60));    // older than 60 s
        Assert.False(loc.IsExpired(now, 120));  // within 120 s
    }

    [Fact]
    public void IsExpiredWithZeroOrNegativeNeverExpires()
    {
        var loc = Sample();
        var ancient = loc.Updated + TimeSpan.FromDays(365);
        Assert.False(loc.IsExpired(ancient, 0));    // 0 = keep until replaced
        Assert.False(loc.IsExpired(ancient, -5));   // negative treated the same
    }
}
