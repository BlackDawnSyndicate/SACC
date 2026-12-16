using Sacc.Core;

namespace Sacc.Core.Tests;

public class ScumInputTests
{
    // Shapes taken verbatim from a live Input.ini.
    private const string Sample = """
        ActionMappings=(ActionName="Mapping_Chat",bShift=False,bCtrl=False,bAlt=False,bCmd=False,Key=T)
        ActionMappings=(ActionName="Mapping_CopyLocation",bShift=False,bCtrl=True,bAlt=False,bCmd=False,Key=C)
        ActionMappings=(ActionName="Mapping_PasteLocation",bShift=False,bCtrl=True,bAlt=False,bCmd=False,Key=V)
        """;

    [Fact]
    public void ParsesDefaultCopyLocationAsCtrlC()
    {
        Assert.True(ScumInput.TryParseActionBinding(Sample, ScumInput.CopyLocationAction, out var b));
        Assert.Equal("C", b.Key);
        Assert.True(b.Ctrl);
        Assert.False(b.Shift);
        Assert.False(b.Alt);
        Assert.False(b.Cmd);
        Assert.True(b.HasKey);
    }

    [Fact]
    public void ParsesARebindToABareFunctionKey()
    {
        const string ini = "ActionMappings=(ActionName=\"Mapping_CopyLocation\",bShift=False,bCtrl=False,bAlt=False,bCmd=False,Key=F9)";
        Assert.True(ScumInput.TryParseActionBinding(ini, ScumInput.CopyLocationAction, out var b));
        Assert.Equal("F9", b.Key);
        Assert.False(b.Ctrl);
    }

    [Fact]
    public void FieldOrderInsideTheEntryDoesNotMatter()
    {
        const string ini = "ActionMappings=(ActionName=\"Mapping_CopyLocation\",Key=H,bAlt=True,bShift=True,bCtrl=False,bCmd=False)";
        Assert.True(ScumInput.TryParseActionBinding(ini, ScumInput.CopyLocationAction, out var b));
        Assert.Equal("H", b.Key);
        Assert.True(b.Alt);
        Assert.True(b.Shift);
        Assert.False(b.Ctrl);
    }

    [Fact]
    public void LastDuplicateEntryWins()
    {
        const string ini = """
            ActionMappings=(ActionName="Mapping_CopyLocation",bShift=False,bCtrl=True,bAlt=False,bCmd=False,Key=C)
            ActionMappings=(ActionName="Mapping_CopyLocation",bShift=False,bCtrl=False,bAlt=False,bCmd=False,Key=F10)
            """;
        Assert.True(ScumInput.TryParseActionBinding(ini, ScumInput.CopyLocationAction, out var b));
        Assert.Equal("F10", b.Key);
        Assert.False(b.Ctrl);
    }

    [Fact]
    public void UnboundActionReturnsFalse()
    {
        const string ini = "ActionMappings=(ActionName=\"Mapping_CopyLocation\",bShift=False,bCtrl=False,bAlt=False,bCmd=False,Key=None)";
        Assert.False(ScumInput.TryParseActionBinding(ini, ScumInput.CopyLocationAction, out var b));
        Assert.False(b.HasKey);
    }

    [Fact]
    public void AbsentActionReturnsFalse() =>
        Assert.False(ScumInput.TryParseActionBinding(Sample, "Mapping_DoesNotExist", out _));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void EmptyInputReturnsFalse(string? ini) =>
        Assert.False(ScumInput.TryParseActionBinding(ini, ScumInput.CopyLocationAction, out _));

    [Fact]
    public void DoesNotConfuseCopyLocationWithPasteLocation()
    {
        // Mapping_PasteLocation also ends in "Location" and is Ctrl+V — make sure we match the exact action.
        Assert.True(ScumInput.TryParseActionBinding(Sample, ScumInput.CopyLocationAction, out var b));
        Assert.Equal("C", b.Key);
    }

    [Fact]
    public void BoundKeysCollectsActionAndAxisKeys()
    {
        const string ini = """
            AxisMappings=(AxisName="Axis_MoveForward",Scale=1.000000,Key=W)
            ActionMappings=(ActionName="Mapping_Chat",bShift=False,bCtrl=False,bAlt=False,bCmd=False,Key=T)
            ActionMappings=(ActionName="Mapping_CopyLocation",bShift=False,bCtrl=True,bAlt=False,bCmd=False,Key=C)
            """;
        var keys = ScumInput.BoundKeys(ini);
        Assert.Contains("W", keys);
        Assert.Contains("T", keys);
        Assert.Contains("C", keys);
        Assert.DoesNotContain("F9", keys);
    }

    [Fact]
    public void BoundKeysSkipsUnboundEntries()
    {
        const string ini = "ActionMappings=(ActionName=\"Mapping_Charge\",bShift=False,bCtrl=False,bAlt=False,bCmd=False,Key=None)";
        Assert.Empty(ScumInput.BoundKeys(ini));
    }

    [Fact]
    public void ChooseCopyKeyPicksFirstFreeSuggestion()
    {
        // The top choice is taken, so the chooser should fall to the second suggestion.
        var top = ScumInput.SuggestedCopyKeys[0];
        var ini = $"ActionMappings=(ActionName=\"Mapping_Something\",bShift=False,bCtrl=False,bAlt=False,bCmd=False,Key={top})";
        Assert.Equal(ScumInput.SuggestedCopyKeys[1], ScumInput.ChooseCopyKey(ini));
    }

    [Fact]
    public void ChooseCopyKeyPicksTopChoiceWhenNothingClashes() =>
        Assert.Equal(ScumInput.SuggestedCopyKeys[0], ScumInput.ChooseCopyKey(Sample));

    [Fact]
    public void ChooseCopyKeyReturnsNullWhenEverySuggestionIsTaken()
    {
        var lines = new List<string>();
        foreach (var k in ScumInput.SuggestedCopyKeys)
            lines.Add($"ActionMappings=(ActionName=\"Mapping_{k}\",bShift=False,bCtrl=False,bAlt=False,bCmd=False,Key={k})");
        Assert.Null(ScumInput.ChooseCopyKey(string.Join("\r\n", lines)));
    }

    [Fact]
    public void WithCopyLocationBoundToRewritesInPlaceAndKeepsOtherLines()
    {
        const string ini = "line-a\r\nActionMappings=(ActionName=\"Mapping_CopyLocation\",bShift=False,bCtrl=True,bAlt=False,bCmd=False,Key=C)\r\nline-b\r\n";
        var result = ScumInput.WithCopyLocationBoundTo(ini, "Pause");

        Assert.StartsWith("line-a\r\n", result);
        Assert.EndsWith("line-b\r\n", result);
        Assert.Equal(ini.Split("\r\n").Length, result.Split("\r\n").Length); // no lines added or lost
        Assert.DoesNotContain("Key=C)", result);

        // The rewritten entry parses back to the new key with no modifiers.
        Assert.True(ScumInput.TryParseActionBinding(result, ScumInput.CopyLocationAction, out var b));
        Assert.Equal("Pause", b.Key);
        Assert.False(b.Ctrl);
        Assert.False(b.Shift);
        Assert.False(b.Alt);
    }

    [Fact]
    public void WithCopyLocationBoundToInsertsWhenActionIsAbsent()
    {
        const string ini = "ActionMappings=(ActionName=\"Mapping_Chat\",bShift=False,bCtrl=False,bAlt=False,bCmd=False,Key=T)\r\n";
        var result = ScumInput.WithCopyLocationBoundTo(ini, "F9");

        Assert.Contains("Key=T)", result); // original kept
        Assert.True(ScumInput.TryParseActionBinding(result, ScumInput.CopyLocationAction, out var b));
        Assert.Equal("F9", b.Key);
    }
}
