using Sacc.Core.Model;

namespace Sacc.Core.Tests;

public class KitSnapshotTests
{
    private static Kit Sample() => new()
    {
        Name = "Arctic Nest",
        Group = "Events/Nest",
        Description = "cold loadout",
        FillMagazines = false,
        Source = "nest.zip!arctic",
        SourceDate = new DateTime(2026, 1, 2),
        Items =
        {
            new KitItem { Code = "Weapon_M9", Amount = 2, StackCount = 15 },
            new KitItem { Code = "Batteries", Amount = 5, StackFull = true },
            new KitItem { SahId = 99, Amount = 1 },
        },
        ExtraCommands = { "#SetFamePoints 1000" },
    };

    [Fact]
    public void Snapshot_copies_every_persisted_field_into_an_independent_kit()
    {
        var kit = Sample();
        var snap = kit.Snapshot();

        Assert.NotSame(kit, snap);
        Assert.NotSame(kit.Items, snap.Items);
        Assert.Equal(kit.Name, snap.Name);
        Assert.Equal(kit.Group, snap.Group);
        Assert.Equal(kit.Description, snap.Description);
        Assert.Equal(kit.FillMagazines, snap.FillMagazines);
        Assert.Equal(kit.Source, snap.Source);
        Assert.Equal(kit.SourceDate, snap.SourceDate);
        Assert.Equal(new[] { "Weapon_M9", "Batteries", null }, snap.Items.Select(i => i.Code));
        Assert.Equal(new[] { 2, 5, 1 }, snap.Items.Select(i => i.Amount));
        Assert.Equal("#SetFamePoints 1000", Assert.Single(snap.ExtraCommands));

        // A snapshot is a detached copy: editing the live kit must not touch it.
        kit.Items[0].Amount = 99;
        kit.Items.Add(new KitItem { Code = "Extra" });
        kit.Name = "changed";
        Assert.Equal(2, snap.Items[0].Amount);
        Assert.Equal(3, snap.Items.Count);
        Assert.Equal("Arctic Nest", snap.Name);
    }

    [Fact]
    public void RestoreFrom_reverts_edits_and_keeps_the_kit_instance()
    {
        var kit = Sample();
        var saved = kit.Snapshot();

        // Simulate a round of unsaved edits.
        kit.Name = "renamed";
        kit.Group = "Trash";
        kit.FillMagazines = true;
        kit.Items.Clear();
        kit.Items.Add(new KitItem { Code = "Junk", Amount = 1 });
        kit.ExtraCommands.Clear();

        kit.RestoreFrom(saved);

        Assert.Equal("Arctic Nest", kit.Name);
        Assert.Equal("Events/Nest", kit.Group);
        Assert.False(kit.FillMagazines);
        Assert.Equal(3, kit.Items.Count);
        Assert.Equal("Weapon_M9", kit.Items[0].Code);
        Assert.Equal(15, kit.Items[0].StackCount);
        Assert.True(kit.Items[1].StackFull);
        Assert.Equal(99, kit.Items[2].SahId);
        Assert.Equal("#SetFamePoints 1000", Assert.Single(kit.ExtraCommands));

        // Restoring copies in fresh rows, not references to the snapshot's.
        kit.Items[0].Amount = 7;
        Assert.Equal(2, saved.Items[0].Amount);
    }
}
