using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class ShareDepartureTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    private static SharedLocation Loc(string id, string name, DateTimeOffset t, DepartReason d = DepartReason.None) =>
        new() { Id = id, Name = name, X = 0, Y = 0, Z = 0, Updated = t, Depart = d };

    private static SharedLocation[] One(string id, string name, DateTimeOffset t, DepartReason d = DepartReason.None) =>
        new[] { Loc(id, name, t, d) };

    [Fact]
    public void LiveFriend_AnnouncesNothing()
    {
        var tr = new DepartureTracker(90);
        Assert.Empty(tr.Update(One("d:1", "Jackie", T0), T0));
        Assert.Empty(tr.Update(One("d:1", "Jackie", T0.AddSeconds(20)), T0.AddSeconds(20)));
    }

    [Fact]
    public void GracefulStop_AnnouncedOnce_ThenSilent()
    {
        var tr = new DepartureTracker(90);
        tr.Update(One("d:1", "Jackie", T0), T0);   // live
        var dep = tr.Update(One("d:1", "Jackie", T0.AddSeconds(5), DepartReason.Stopped), T0.AddSeconds(5));
        Assert.Single(dep);
        Assert.Equal(DepartKind.Stopped, dep[0].Kind);
        // The goodbye message lingers in the channel; it must not be announced again.
        Assert.Empty(tr.Update(One("d:1", "Jackie", T0.AddSeconds(5), DepartReason.Stopped), T0.AddSeconds(25)));
    }

    [Fact]
    public void GracefulClose_Announced()
    {
        var tr = new DepartureTracker(90);
        tr.Update(One("d:1", "Nix", T0), T0);
        var dep = tr.Update(One("d:1", "Nix", T0.AddSeconds(5), DepartReason.Closed), T0.AddSeconds(5));
        Assert.Single(dep);
        Assert.Equal(DepartKind.Closed, dep[0].Kind);
    }

    [Fact]
    public void SilentBeyondTimeout_AnnouncedAsTimedOut()
    {
        var tr = new DepartureTracker(90);
        tr.Update(One("d:1", "Nix", T0), T0);   // live
        // Same stale fix, but the clock has moved past the timeout and no goodbye arrived.
        var dep = tr.Update(One("d:1", "Nix", T0), T0.AddSeconds(120));
        Assert.Single(dep);
        Assert.Equal(DepartKind.TimedOut, dep[0].Kind);
    }

    [Fact]
    public void VanishedFromChannel_AnnouncedAsTimedOut()
    {
        var tr = new DepartureTracker(90);
        tr.Update(One("d:1", "Nix", T0), T0);
        var dep = tr.Update(Array.Empty<SharedLocation>(), T0.AddSeconds(30));
        Assert.Single(dep);
        Assert.Equal(DepartKind.TimedOut, dep[0].Kind);
    }

    [Fact]
    public void FirstSeenAlreadyDeparted_IsNotAnnounced()
    {
        var tr = new DepartureTracker(90);
        Assert.Empty(tr.Update(One("d:1", "Ghost", T0, DepartReason.Stopped), T0));
    }

    [Fact]
    public void FirstSeenAlreadyStale_IsNotAnnounced()
    {
        var tr = new DepartureTracker(90);
        Assert.Empty(tr.Update(One("d:1", "Ghost", T0), T0.AddSeconds(300)));
    }

    [Fact]
    public void ResumeAfterDeparture_CanAnnounceAgain()
    {
        var tr = new DepartureTracker(90);
        tr.Update(One("d:1", "X", T0), T0);
        Assert.Single(tr.Update(One("d:1", "X", T0.AddSeconds(5), DepartReason.Stopped), T0.AddSeconds(5)));
        // Resumes with a fresh live fix → re-armed.
        Assert.Empty(tr.Update(One("d:1", "X", T0.AddSeconds(60)), T0.AddSeconds(60)));
        var dep = tr.Update(One("d:1", "X", T0.AddSeconds(65), DepartReason.Closed), T0.AddSeconds(65));
        Assert.Single(dep);
        Assert.Equal(DepartKind.Closed, dep[0].Kind);
    }

    [Fact]
    public void OnlyTheDepartingFriendIsAnnounced()
    {
        var tr = new DepartureTracker(90);
        tr.Update(new[] { Loc("d:1", "A", T0), Loc("d:2", "B", T0) }, T0);
        var dep = tr.Update(new[]
        {
            Loc("d:1", "A", T0.AddSeconds(5), DepartReason.Stopped),
            Loc("d:2", "B", T0.AddSeconds(5)),
        }, T0.AddSeconds(5));
        Assert.Single(dep);
        Assert.Equal("d:1", dep[0].Who.Id);
    }

    [Theory]
    [InlineData(DepartKind.Stopped, "Jackie has stopped location sharing")]
    [InlineData(DepartKind.Closed, "Jackie has closed the client")]
    [InlineData(DepartKind.TimedOut, "Jackie has timed out")]
    public void MessageReadsNaturally(DepartKind kind, string expected)
    {
        Assert.Equal(expected, new Departure(Loc("d:1", "Jackie", T0), kind).Message);
    }

    [Fact]
    public void NamelessFriend_FallsBackToAFriend()
    {
        Assert.Equal("A friend has timed out", new Departure(Loc("d:1", "", T0), DepartKind.TimedOut).Message);
    }
}
