using Sacc.Core;

namespace Sacc.Core.Tests;

public class PnutDisplayNameTests
{
    [Fact]
    public void TheServersCharacterNameWinsWhenItIsSet()
    {
        var server = new PnutServer { Nickname = "Night Crew", DisplayName = "  Vasquez  " };
        Assert.Equal("Vasquez", PnutServerList.DisplayNameFor(server, "Bob"));
    }

    [Fact]
    public void ABlankServerNameFallsBackToTheGeneralName()
    {
        var server = new PnutServer { Nickname = "Night Crew", DisplayName = "  " };
        Assert.Equal("Bob", PnutServerList.DisplayNameFor(server, "Bob"));
        Assert.Equal("Bob", PnutServerList.DisplayNameFor(null, "Bob"));
    }

    [Fact]
    public void WithNoNameAtAllTheBroadcastSaysPlayer()
    {
        Assert.Equal("Player", PnutServerList.DisplayNameFor(null, ""));
        Assert.Equal("Player", PnutServerList.DisplayNameFor(null, null));
    }

    [Fact]
    public void ACharacterNameCanNotBeLongerThanTheLimit()
    {
        var entry = new PnutServer { Nickname = "S", DisplayName = new string('x', PnutServerList.MaxDisplayNameLength + 1) };
        Assert.NotNull(PnutServerList.Validate(entry, new List<PnutServer>(), null));
    }

    [Fact]
    public void SaveKeepsAndTrimsTheCharacterName()
    {
        var list = new List<PnutServer>();
        PnutServerList.Save(list, new PnutServer { Nickname = "S", DisplayName = "  Vasquez " }, null);
        Assert.Equal("Vasquez", PnutServerList.Find(list, "S")!.DisplayName);
    }
}
