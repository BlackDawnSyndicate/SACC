using Sacc.Core.Model;

namespace Sacc.Core.Tests;

public class StartupDefaultsTests
{
    [Fact]
    public void A_NewInstallStartsOnPnutOnly()
    {
        Assert.True(new Settings().PlayerMode);
    }

    [Fact]
    public void A_NewInstallBroadcastsTheRoamingStatus()
    {
        Assert.Equal("Roaming", new Settings().ShareStatusMessage);
    }
}
