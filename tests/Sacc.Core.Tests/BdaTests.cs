using System;
using System.Collections.Generic;
using Sacc.Core.Intel;
using Sacc.Core.Model;
using Xunit;

namespace Sacc.Core.Tests;

public class BdaTests
{
    private static readonly DateTime T0 = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Local);

    private static Effect Teleport(Vec3 dest, double tolCm = 1500, int timeoutS = 120) =>
        new("fx-1", EffectKind.TeleportPlayer, "7656119", "Alice", T0, dest, tolCm, TimeSpan.FromSeconds(timeoutS));

    private static Dictionary<string, (Vec3 Pos, DateTime Seen)> Snap(params (string id, Vec3 pos, DateTime seen)[] rows)
    {
        var d = new Dictionary<string, (Vec3, DateTime)>();
        foreach (var r in rows) d[r.id] = (r.pos, r.seen);
        return d;
    }

    [Fact]
    public void ConfirmedWhenTargetReachesDestinationAfterIssue()
    {
        var dest = new Vec3(1000, 2000, 50);
        var fx = Teleport(dest);
        // Read taken 5s after the teleport, player ~1 m from the mark.
        var snap = Snap(("7656119", new Vec3(1080, 2010, 60), T0.AddSeconds(5)));
        var r = Bda.Evaluate(fx, snap, T0.AddSeconds(5));
        Assert.Equal(BdaVerdict.Confirmed, r.Verdict);
    }

    [Fact]
    public void FailedWhenPostIssueReadShowsTargetFarAway()
    {
        var fx = Teleport(new Vec3(1000, 2000, 50), tolCm: 1500);
        // 300 m off, read after the teleport.
        var snap = Snap(("7656119", new Vec3(31000, 2000, 50), T0.AddSeconds(5)));
        var r = Bda.Evaluate(fx, snap, T0.AddSeconds(5));
        Assert.Equal(BdaVerdict.Failed, r.Verdict);
    }

    [Fact]
    public void PendingWhenOnlyPreIssueReadExistsWithinTimeout()
    {
        var dest = new Vec3(1000, 2000, 50);
        var fx = Teleport(dest);
        // The only known fix predates the teleport — even if it happens to sit on the mark, we can't trust it yet.
        var snap = Snap(("7656119", dest, T0.AddSeconds(-10)));
        var r = Bda.Evaluate(fx, snap, T0.AddSeconds(30));
        Assert.Equal(BdaVerdict.Pending, r.Verdict);
    }

    [Fact]
    public void PendingWhenTargetAbsentWithinTimeout()
    {
        var fx = Teleport(new Vec3(1000, 2000, 50));
        var r = Bda.Evaluate(fx, Snap(), T0.AddSeconds(30));
        Assert.Equal(BdaVerdict.Pending, r.Verdict);
    }

    [Fact]
    public void ExpiredWhenNoConfirmingReadPastTimeout()
    {
        var fx = Teleport(new Vec3(1000, 2000, 50), timeoutS: 120);
        var r = Bda.Evaluate(fx, Snap(), T0.AddSeconds(121));
        Assert.Equal(BdaVerdict.Expired, r.Verdict);
    }

    [Fact]
    public void ExpiredWhenOnlyStalePreIssueReadPastTimeout()
    {
        var dest = new Vec3(1000, 2000, 50);
        var fx = Teleport(dest, timeoutS: 60);
        var snap = Snap(("7656119", dest, T0.AddSeconds(-5)));
        var r = Bda.Evaluate(fx, snap, T0.AddSeconds(61));
        Assert.Equal(BdaVerdict.Expired, r.Verdict);
    }

    [Fact]
    public void ReadExactlyAtIssueCounts()
    {
        var dest = new Vec3(1000, 2000, 50);
        var fx = Teleport(dest);
        var snap = Snap(("7656119", dest, T0)); // Seen == Issued boundary
        var r = Bda.Evaluate(fx, snap, T0);
        Assert.Equal(BdaVerdict.Confirmed, r.Verdict);
    }

    [Fact]
    public void ToleranceBoundaryIsInclusive()
    {
        var dest = new Vec3(0, 0, 0);
        var fx = Teleport(dest, tolCm: 1000);
        var snap = Snap(("7656119", new Vec3(1000, 0, 0), T0.AddSeconds(5))); // exactly 1000 cm
        var r = Bda.Evaluate(fx, snap, T0.AddSeconds(5));
        Assert.Equal(BdaVerdict.Confirmed, r.Verdict);
    }
}
