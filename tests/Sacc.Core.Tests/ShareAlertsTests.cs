using Sacc.Core;

namespace Sacc.Core.Tests;

public class ShareAlertsTests
{
    private static SharedLocation Friend(string id, ShareStatusTag tag = ShareStatusTag.None) => new()
    {
        Id = id, Name = id, X = 1, Y = 2, Z = 3, Updated = DateTimeOffset.UtcNow, Tag = tag,
    };

    private static HashSet<string> Suspects(params string[] ids) => new(ids, StringComparer.Ordinal);

    [Fact]
    public void FirstTickPrimesSilently()
    {
        var t = new ShareAlertTracker();
        var alerts = t.Update(new[] { Friend("a"), Friend("b") }, Suspects());
        Assert.Empty(alerts);
    }

    [Fact]
    public void ChimesOnlineForAFriendThatNewlyAppears()
    {
        var t = new ShareAlertTracker();
        t.Update(new[] { Friend("a") }, Suspects());                          // prime
        var alerts = t.Update(new[] { Friend("a"), Friend("b") }, Suspects());
        Assert.Contains(ShareAlert.FriendOnline, alerts);
        Assert.Single(alerts);                                               // only the new one
    }

    [Fact]
    public void ChimesImposterOnlyOnTheNewFlagEdge()
    {
        var t = new ShareAlertTracker();
        t.Update(new[] { Friend("a") }, Suspects());                          // prime, not suspicious
        var first = t.Update(new[] { Friend("a") }, Suspects("a"));           // becomes suspicious
        Assert.Contains(ShareAlert.Imposter, first);
        var second = t.Update(new[] { Friend("a") }, Suspects("a"));          // still suspicious — no repeat
        Assert.DoesNotContain(ShareAlert.Imposter, second);
    }

    [Fact]
    public void ChimesDistressOnTagTransition()
    {
        var t = new ShareAlertTracker();
        t.Update(new[] { Friend("a") }, Suspects());                          // prime, no tag
        var up = t.Update(new[] { Friend("a", ShareStatusTag.Mayday) }, Suspects());
        Assert.Contains(ShareAlert.Mayday, up);
        var hold = t.Update(new[] { Friend("a", ShareStatusTag.Mayday) }, Suspects());
        Assert.DoesNotContain(ShareAlert.Mayday, hold);                       // steady tag is silent
        var ride = t.Update(new[] { Friend("a", ShareStatusTag.NeedRide) }, Suspects());
        Assert.Contains(ShareAlert.NeedRide, ride);                           // changing tag re-chimes
    }

    [Fact]
    public void DepartedFriendRearmsOnlineAndTag()
    {
        var t = new ShareAlertTracker();
        t.Update(new[] { Friend("a", ShareStatusTag.Mayday) }, Suspects());   // prime live with a tag
        t.Update(Array.Empty<SharedLocation>(), Suspects());                  // a leaves → forgotten
        var back = t.Update(new[] { Friend("a", ShareStatusTag.Mayday) }, Suspects());
        Assert.Contains(ShareAlert.FriendOnline, back);                       // re-appears → online again
        Assert.Contains(ShareAlert.Mayday, back);                             // and its tag fires fresh
    }

    [Fact]
    public void AFinalBroadcastIsNotTreatedAsLive()
    {
        var t = new ShareAlertTracker();
        t.Update(new[] { Friend("a") }, Suspects());                          // prime live
        var gone = Friend("a") with { Depart = DepartReason.Stopped };
        var alerts = t.Update(new[] { gone }, Suspects());
        Assert.Empty(alerts);                                                 // offline is handled by DepartureTracker, not here
    }
}
