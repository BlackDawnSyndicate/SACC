using Sacc.Core;

namespace Sacc.Core.Tests;

public class SteamIdTests
{
    [Fact]
    public void AccountIdBecomesSteamId64()
    {
        // The live example read from this machine's registry: ActiveUser 39734273.
        Assert.Equal("76561198000000001", SteamId.FromAccountId(39734273));
    }

    [Fact]
    public void NonPositiveAccountIdIsNull()
    {
        Assert.Null(SteamId.FromAccountId(0));   // Steam closed / no one logged in
        Assert.Null(SteamId.FromAccountId(-5));
    }

    [Theory]
    [InlineData("76561198000000001", true)]
    [InlineData("76561197960265728", true)]   // the base itself
    [InlineData("1234567890123456", false)]    // 16 digits
    [InlineData("12345678901234567", false)]   // 17 digits but below the individual range
    [InlineData("", false)]
    [InlineData(null, false)]
    public void RecognisesSteamId64Shape(string? value, bool expected) =>
        Assert.Equal(expected, SteamId.LooksLikeSteamId64(value));

    [Fact]
    public void ParsesTheMostRecentLoginUser()
    {
        const string vdf = """
            "users"
            {
            	"76561198000000001"
            	{
            		"AccountName"		"olduser"
            		"PersonaName"		"OldGuy"
            		"MostRecent"		"0"
            	}
            	"76561198000000001"
            	{
            		"AccountName"		"maddogmurphy8"
            		"PersonaName"		"xDeathBaitx"
            		"MostRecent"		"1"
            		"AutoLogin"		"1"
            	}
            }
            """;
        var u = SteamId.MostRecent(vdf);
        Assert.NotNull(u);
        Assert.Equal("76561198000000001", u!.Value.SteamId64);
        Assert.Equal("xDeathBaitx", u.Value.PersonaName);
    }

    [Fact]
    public void FallsBackToAutoLoginThenFirstWhenNoMostRecent()
    {
        const string vdf = """
            "users"
            {
            	"76561198000000001" { "PersonaName" "First" "MostRecent" "0" }
            	"76561198000000002" { "PersonaName" "Auto"  "AutoLogin" "1" }
            }
            """;
        Assert.Equal("76561198000000002", SteamId.MostRecent(vdf)!.Value.SteamId64);
    }

    [Fact]
    public void NullOnEmptyOrGarbage()
    {
        Assert.Null(SteamId.MostRecent(null));
        Assert.Null(SteamId.MostRecent(""));
        Assert.Null(SteamId.MostRecent("not a vdf at all"));
    }
}
