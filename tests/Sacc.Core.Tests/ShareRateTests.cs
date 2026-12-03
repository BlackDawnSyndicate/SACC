using Sacc.Core;

namespace Sacc.Core.Tests;

public class ShareRateTests
{
    [Fact]
    public void OwnWebhookAllowsFastIntervalDownToTheOwnFloor()
    {
        Assert.Equal(5, ShareRate.Clamp(5, sharedWebhook: false));
        Assert.Equal(5, ShareRate.Clamp(2, sharedWebhook: false));   // below the own floor is raised to it
        Assert.Equal(8, ShareRate.Clamp(8, sharedWebhook: false));   // above the floor passes through
    }

    [Fact]
    public void SharedWebhookFloorsHigherToProtectTheCrewBucket()
    {
        Assert.Equal(15, ShareRate.Clamp(5, sharedWebhook: true));   // a fast value is raised to the shared floor
        Assert.Equal(15, ShareRate.Clamp(15, sharedWebhook: true));
        Assert.Equal(30, ShareRate.Clamp(30, sharedWebhook: true));  // a slower value passes through
    }

    [Fact]
    public void ZeroOrNegativeUsesTheDefault()
    {
        Assert.Equal(ShareRate.DefaultSeconds, ShareRate.Clamp(0, sharedWebhook: false));
        Assert.Equal(ShareRate.DefaultSeconds, ShareRate.Clamp(-10, sharedWebhook: false));
    }

    [Fact]
    public void ClampsToTheCeiling()
    {
        Assert.Equal(ShareRate.MaxSeconds, ShareRate.Clamp(99999, sharedWebhook: false));
        Assert.Equal(ShareRate.MaxSeconds, ShareRate.Clamp(99999, sharedWebhook: true));
    }
}
