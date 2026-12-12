using Sacc.Core;

namespace Sacc.Core.Tests;

public class IdentityLedgerTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000);

    [Fact]
    public void NewComboIsPersistWorthy_RepeatIsNot()
    {
        var led = new IdentityLedger();
        Assert.True(led.Observe("A", "Bob", "D1", "bob#disc", T0));          // new
        Assert.False(led.Observe("A", "Bob", "D1", "bob#disc", T0.AddMinutes(1))); // same combo again
        var only = Assert.Single(led.Snapshot());
        Assert.Equal(2, only.Count);
        Assert.Equal(T0.AddMinutes(1), only.LastSeen);
    }

    [Fact]
    public void UpdatesMetaWhenDiscordNameChanges()
    {
        var led = new IdentityLedger();
        led.Observe("A", "Bob", "D1", "old", T0);
        Assert.True(led.Observe("A", "Bob", "D1", "new", T0.AddMinutes(1)));
        Assert.Equal("new", Assert.Single(led.Snapshot()).DiscordName);
    }

    [Fact]
    public void IgnoresWhollyEmptyObservation()
    {
        var led = new IdentityLedger();
        Assert.False(led.Observe("", "", "", "", T0));
        Assert.Empty(led.Snapshot());
    }

    [Fact]
    public void FlagsOneSteamIdAcrossTwoDiscordAccounts()
    {
        var led = new IdentityLedger();
        led.Observe("A", "Bob", "D1", "", T0);
        led.Observe("A", "Bobby", "D2", "", T0);   // same SteamID, different Discord + name
        led.Observe("Z", "Solo", "D9", "", T0);    // unrelated, clean
        led.FlagConflicts();

        Assert.True(led.IsFlagged("A", "Bob", "D1"));
        Assert.True(led.IsFlagged("A", "Bobby", "D2"));
        Assert.False(led.IsFlagged("Z", "Solo", "D9"));
        Assert.Contains("Discord", led.Snapshot().First(s => s.SteamId == "A").Flag);
    }

    [Fact]
    public void FlagsOneNameAcrossTwoSteamIds()
    {
        var led = new IdentityLedger();
        led.Observe("A", "Impostor", "D1", "", T0);
        led.Observe("B", "Impostor", "D2", "", T0);
        led.FlagConflicts();
        Assert.True(led.IsFlagged("A", "Impostor", "D1"));
        Assert.True(led.IsFlagged("B", "Impostor", "D2"));
    }

    [Fact]
    public void CleanSetHasNoFlags()
    {
        var led = new IdentityLedger();
        led.Observe("A", "Bob", "D1", "", T0);
        led.Observe("B", "Carl", "D2", "", T0);
        led.FlagConflicts();
        Assert.DoesNotContain(led.Snapshot(), s => s.Flagged);
    }

    [Fact]
    public void LoadAndClearRoundTrip()
    {
        var led = new IdentityLedger();
        led.Observe("A", "Bob", "D1", "bob", T0);
        var saved = led.Snapshot();

        var led2 = new IdentityLedger();
        led2.Load(saved);
        Assert.Single(led2.Snapshot());
        Assert.False(led2.Observe("A", "Bob", "D1", "bob", T0)); // already known after load

        led2.Clear();
        Assert.Empty(led2.Snapshot());
    }
}
