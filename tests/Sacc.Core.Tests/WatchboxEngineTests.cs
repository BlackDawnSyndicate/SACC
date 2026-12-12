using Sacc.Core.Intel;

namespace Sacc.Core.Tests;

public class WatchboxEngineTests
{
    private static Watchbox Box(string id, WatchboxTrigger t = WatchboxTrigger.Enter, bool on = true) =>
        new() { Id = id, Name = id, AreaId = "a", Trigger = t, Enabled = on };

    private static Dictionary<string, IReadOnlySet<string>> Inside(string box, params string[] ids) =>
        new() { [box] = new HashSet<string>(ids) };

    [Fact]
    public void FirstTickSeedsSilently()
    {
        var e = new WatchboxEngine();
        var boxes = new[] { Box("w") };
        var alerts = e.Evaluate(boxes, Inside("w", "alice", "bob"));
        Assert.Empty(alerts);   // already-inside players must not fire on arming
    }

    [Fact]
    public void EntryFiresOnSecondTick()
    {
        var e = new WatchboxEngine();
        var boxes = new[] { Box("w") };
        e.Evaluate(boxes, Inside("w", "alice"));                 // baseline: alice inside
        var alerts = e.Evaluate(boxes, Inside("w", "alice", "bob"));
        var a = Assert.Single(alerts);
        Assert.Equal("bob", a.EntityId);
        Assert.Equal(WatchboxTrigger.Enter, a.Direction);
    }

    [Fact]
    public void EnterOnlyIgnoresLeaves()
    {
        var e = new WatchboxEngine();
        var boxes = new[] { Box("w", WatchboxTrigger.Enter) };
        e.Evaluate(boxes, Inside("w", "alice", "bob"));
        var alerts = e.Evaluate(boxes, Inside("w", "alice"));   // bob left
        Assert.Empty(alerts);
    }

    [Fact]
    public void LeaveOnlyIgnoresEnters()
    {
        var e = new WatchboxEngine();
        var boxes = new[] { Box("w", WatchboxTrigger.Leave) };
        e.Evaluate(boxes, Inside("w", "alice"));
        var alerts = e.Evaluate(boxes, Inside("w", "alice", "bob"));   // bob entered
        Assert.Empty(alerts);
        var left = e.Evaluate(boxes, Inside("w", "bob"));              // alice left
        var a = Assert.Single(left);
        Assert.Equal("alice", a.EntityId);
        Assert.Equal(WatchboxTrigger.Leave, a.Direction);
    }

    [Fact]
    public void BothFiresEnterAndLeave()
    {
        var e = new WatchboxEngine();
        var boxes = new[] { Box("w", WatchboxTrigger.Both) };
        e.Evaluate(boxes, Inside("w", "alice"));
        var alerts = e.Evaluate(boxes, Inside("w", "bob"));   // alice left, bob entered
        Assert.Equal(2, alerts.Count);
        Assert.Contains(alerts, x => x.EntityId == "bob" && x.Direction == WatchboxTrigger.Enter);
        Assert.Contains(alerts, x => x.EntityId == "alice" && x.Direction == WatchboxTrigger.Leave);
    }

    [Fact]
    public void StableMembershipIsQuiet()
    {
        var e = new WatchboxEngine();
        var boxes = new[] { Box("w", WatchboxTrigger.Both) };
        e.Evaluate(boxes, Inside("w", "alice", "bob"));
        Assert.Empty(e.Evaluate(boxes, Inside("w", "bob", "alice")));   // same set, order irrelevant
    }

    [Fact]
    public void DisabledBoxIsQuietAndReArmingReseedsSilently()
    {
        var e = new WatchboxEngine();
        var on = new[] { Box("w") };
        e.Evaluate(on, Inside("w", "alice"));                // baseline
        var off = new[] { Box("w", WatchboxTrigger.Enter, on: false) };
        Assert.Empty(e.Evaluate(off, Inside("w", "alice", "bob")));   // disabled → silent, state forgotten
        // Re-enabled: bob already inside is the new baseline, so no spurious entry.
        Assert.Empty(e.Evaluate(on, Inside("w", "alice", "bob")));
        // A genuinely new entrant now fires.
        var later = e.Evaluate(on, Inside("w", "alice", "bob", "carol"));
        Assert.Single(later);
        Assert.Equal("carol", later[0].EntityId);
    }

    [Fact]
    public void MissingEntryMeansEmptyArea()
    {
        var e = new WatchboxEngine();
        var boxes = new[] { Box("w", WatchboxTrigger.Both) };
        e.Evaluate(boxes, Inside("w", "alice"));
        // No key for "w" this tick → area is empty → alice left.
        var alerts = e.Evaluate(boxes, new Dictionary<string, IReadOnlySet<string>>());
        var a = Assert.Single(alerts);
        Assert.Equal("alice", a.EntityId);
        Assert.Equal(WatchboxTrigger.Leave, a.Direction);
    }

    [Fact]
    public void AlertMessageReadsNaturally()
    {
        var e = new WatchboxEngine();
        var boxes = new[] { new Watchbox { Id = "w", Name = "Zone 3", AreaId = "a", Trigger = WatchboxTrigger.Enter } };
        e.Evaluate(boxes, Inside("w"));
        var names = new Dictionary<string, string> { ["alice"] = "Alice" };
        var alerts = e.Evaluate(boxes, Inside("w", "alice"), names);
        Assert.Equal("Alice entered Zone 3", alerts[0].Message);
    }
}
