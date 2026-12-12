using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class PaletteIndexTests
{
    private static readonly List<PaletteEntry> Entries = new()
    {
        new(PaletteKind.Nav,      "nav:Map",       "Map",        "", "home navigate view"),
        new(PaletteKind.Nav,      "nav:Settings",  "Settings",   "", "options preferences view"),
        new(PaletteKind.Command,  "cmd:spawn-item","Spawn item", "", "spawner give"),
        new(PaletteKind.Command,  "cmd:teleport",  "Teleport",   "", "move tp"),
        new(PaletteKind.Location, "loc:0",         "Base camp",  "", "home notes"),
        new(PaletteKind.Panel,    "panel:Map/Fishing", "Fishing", "Map panel", "map fishing fish spots"),
    };

    [Fact]
    public void EmptyQuery_ListsRecentsFirst_ThenInputOrder()
    {
        var r = PaletteIndex.Search(Entries, "", new[] { "cmd:teleport", "nav:Settings" });
        Assert.Equal("cmd:teleport", r[0].Id);
        Assert.Equal("nav:Settings", r[1].Id);
        Assert.Equal("nav:Map", r[2].Id);   // first non-recent keeps input order
    }

    [Fact]
    public void AllWordsMustMatch_AcrossTitleAndKeywords()
    {
        var r = PaletteIndex.Search(Entries, "spawn give");
        Assert.Single(r);
        Assert.Equal("cmd:spawn-item", r[0].Id);
    }

    [Fact]
    public void ExactTitle_RanksFirst()
    {
        var r = PaletteIndex.Search(Entries, "Map");
        Assert.Equal("nav:Map", r[0].Id);
    }

    [Fact]
    public void TitlePrefix_RanksAboveKeywordOnlyMatch()
    {
        // "te" prefixes "Teleport"; "Base camp" only matches via the keyword "notes".
        var r = PaletteIndex.Search(Entries, "te");
        Assert.Equal("cmd:teleport", r[0].Id);
    }

    [Fact]
    public void RespectsMax()
    {
        Assert.Equal(2, PaletteIndex.Search(Entries, "", max: 2).Count);
    }

    [Fact]
    public void NoMatch_ReturnsEmpty()
    {
        Assert.Empty(PaletteIndex.Search(Entries, "zzzznomatch"));
    }

    [Fact]
    public void PanelEntry_DeepLink_RanksByExactTitle()
    {
        // The user's example: typing "fishing" lands on the Map's Fishing sub-panel.
        var r = PaletteIndex.Search(Entries, "fishing");
        Assert.Equal("panel:Map/Fishing", r[0].Id);
        Assert.Equal(PaletteKind.Panel, r[0].Kind);
    }
}
