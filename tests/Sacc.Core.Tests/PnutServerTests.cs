using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.Core.Tests;

public class PnutServerTests
{
    private const string Hook = "https://discord.com/api/webhooks/123456789012345678/abcDEF_token";

    private static PnutServer Entry(string nick, string channel = "", string hook = "", string token = "") =>
        new() { Nickname = nick, ChannelId = channel, WebhookUrl = hook, BotToken = token };

    [Fact]
    public void AnEntryWithOnlyANicknameIsValid()
    {
        Assert.Null(PnutServerList.Validate(Entry("Night Crew"), new List<PnutServer>(), null));
    }

    [Fact]
    public void AFullEntryIsValid()
    {
        var e = Entry("Night Crew", "123456789012345678", Hook, "token");
        Assert.Null(PnutServerList.Validate(e, new List<PnutServer>(), null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ANicknameIsRequired(string nick)
    {
        Assert.NotNull(PnutServerList.Validate(Entry(nick), new List<PnutServer>(), null));
    }

    [Fact]
    public void NicknamesAreUniqueIgnoringCase()
    {
        var list = new List<PnutServer> { Entry("Night Crew") };
        Assert.NotNull(PnutServerList.Validate(Entry("night crew"), list, null));
    }

    [Fact]
    public void EditingAnEntryMayKeepItsOwnNickname()
    {
        var list = new List<PnutServer> { Entry("Night Crew") };
        Assert.Null(PnutServerList.Validate(Entry("Night Crew", "123456789012345678"), list, "Night Crew"));
    }

    [Fact]
    public void TheBuiltInNameIsReserved()
    {
        Assert.NotNull(PnutServerList.Validate(Entry(PnutServerList.BuiltInName), new List<PnutServer>(), null));
    }

    [Fact]
    public void ANicknameCannotBeLongerThanTheLimit()
    {
        var nick = new string('n', PnutServerList.MaxNicknameLength + 1);
        Assert.NotNull(PnutServerList.Validate(Entry(nick), new List<PnutServer>(), null));
    }

    [Theory]
    [InlineData("1234")]              // too short
    [InlineData("12345abc")]          // not digits
    [InlineData("1234567890123456789012345678")] // too long
    public void AChannelIdIsDigitsOnly(string channel)
    {
        Assert.NotNull(PnutServerList.Validate(Entry("S", channel), new List<PnutServer>(), null));
    }

    [Theory]
    [InlineData("https://example.com/api/webhooks/1/x")]
    [InlineData("http://discord.com/api/webhooks/1/x")]
    [InlineData("https://discord.com/channels/1/2")]
    public void AWebhookMustBeADiscordWebhookUrl(string hook)
    {
        Assert.NotNull(PnutServerList.Validate(Entry("S", "", hook), new List<PnutServer>(), null));
    }

    [Fact]
    public void SaveAddsOrReplacesByNickname()
    {
        var list = new List<PnutServer>();
        PnutServerList.Save(list, Entry("A", "111112222233333"), null);
        PnutServerList.Save(list, Entry("B"), null);
        Assert.Equal(2, list.Count);

        PnutServerList.Save(list, Entry("a", "999998888877777"), "A");   // edit A (case-insensitive key)
        Assert.Equal(2, list.Count);
        Assert.Equal("999998888877777", PnutServerList.Find(list, "A")!.ChannelId);
    }

    [Fact]
    public void SaveTrimsTheFields()
    {
        var list = new List<PnutServer>();
        PnutServerList.Save(list, new PnutServer { Nickname = "  X  ", ChannelId = " 123456 ", WebhookUrl = " " + Hook + " " }, null);
        var s = list.Single();
        Assert.Equal("X", s.Nickname);
        Assert.Equal("123456", s.ChannelId);
        Assert.Equal(Hook, s.WebhookUrl);
    }

    [Fact]
    public void FindIsCaseInsensitiveAndNullSafe()
    {
        var list = new List<PnutServer> { Entry("Night Crew") };
        Assert.NotNull(PnutServerList.Find(list, "night crew"));
        Assert.Null(PnutServerList.Find(list, ""));
        Assert.Null(PnutServerList.Find(list, null));
    }

    [Fact]
    public void AnExistingTypedConnectionMigratesToOneSavedServer()
    {
        var p = new Settings { ShareChannelId = "123456789012345678", ShareWebhookUrl = Hook, ShareUseOwnBot = true, ShareBotToken = "tok" };
        Assert.True(PnutServerList.MigrateFromFlat(p));
        var s = Assert.Single(p.PnutServers);
        Assert.Equal("123456789012345678", s.ChannelId);
        Assert.Equal(Hook, s.WebhookUrl);
        Assert.Equal("tok", s.BotToken);
        Assert.Equal(s.Nickname, p.PnutActiveServer);
    }

    [Fact]
    public void AnOwnBotTokenIsNotMigratedWhenTheOwnBotIsOff()
    {
        var p = new Settings { ShareChannelId = "123456789012345678", ShareBotToken = "stale", ShareUseOwnBot = false };
        PnutServerList.MigrateFromFlat(p);
        Assert.Equal("", p.PnutServers.Single().BotToken);
    }

    [Fact]
    public void MigrationDoesNothingWhenServersExistOrNoConnectionWasTyped()
    {
        var empty = new Settings();
        Assert.False(PnutServerList.MigrateFromFlat(empty));
        Assert.Empty(empty.PnutServers);
        Assert.Equal("", empty.PnutActiveServer);

        var already = new Settings { ShareChannelId = "123456789012345678" };
        already.PnutServers.Add(Entry("Kept"));
        Assert.False(PnutServerList.MigrateFromFlat(already));
        Assert.Equal("Kept", already.PnutServers.Single().Nickname);
    }
}
