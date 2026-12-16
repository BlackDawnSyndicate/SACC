using Sacc.Core;
using Sacc.Core.Updates;

namespace Sacc.Core.Tests;

public class BuildVerificationTests
{
    private const string GoodHash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static SharedLocation Sample(string version, string hash) => new()
    {
        Id = "d:1", Name = "Bob", X = 1, Y = 2, Z = 3,
        Updated = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000),
        Version = version, Hash = hash,
    };

    [Fact]
    public void VersionAndHashRoundTripThroughAMessage()
    {
        var msg = LocationShare.Encode(Sample("0.8.93", GoodHash.ToUpperInvariant()));
        var back = LocationShare.TryParse(msg);
        Assert.NotNull(back);
        Assert.Equal("0.8.93", back!.Version);
        Assert.Equal(GoodHash, back.Hash);   // stored lowercase on the wire
        Assert.True(back.IsVerified);
    }

    [Fact]
    public void AMessageWithoutVersionOrHashParsesButIsNotVerified()
    {
        // Messages from older builds carry no V or H fields.
        var msg = LocationShare.Encode(Sample("", ""));
        Assert.DoesNotContain("\"V\"", msg);
        Assert.DoesNotContain("\"H\"", msg);

        var back = LocationShare.TryParse(msg);
        Assert.NotNull(back);
        Assert.Equal("", back!.Version);
        Assert.False(back.IsVerified);
    }

    [Theory]
    [InlineData("0.8.93", "")]                         // no hash
    [InlineData("", GoodHash)]                          // no version
    [InlineData("0.8.x", GoodHash)]                     // version does not parse
    [InlineData("0.8.93", "abc123")]                    // hash too short
    [InlineData("0.8.93", "zz23456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")] // not hex
    public void AnInvalidVersionOrHashIsNotVerified(string version, string hash)
    {
        Assert.False(Sample(version, hash).IsVerified);
    }

    [Fact]
    public void AMalformedHashInAMessageIsNotVerified()
    {
        var msg = LocationShare.Encode(Sample("0.8.93", "not-a-hash"));
        var back = LocationShare.TryParse(msg);
        Assert.NotNull(back);
        Assert.False(back!.IsVerified);
    }

    [Theory]
    [InlineData(GoodHash, true)]
    [InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF", true)]
    [InlineData("0123456789abcdef", false)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdeg", false)]
    [InlineData(null, false)]
    public void Sha256HexIsSixtyFourHexDigits(string? hash, bool expected)
    {
        Assert.Equal(expected, UpdateCheck.IsValidSha256Hex(hash));
    }
}
