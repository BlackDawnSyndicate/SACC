using Sacc.Core;
using Xunit;

namespace Sacc.Core.Tests;

public class HotkeyTests
{
    [Fact]
    public void None_IsUnbound_AndFormatsEmpty()
    {
        Assert.False(Hotkey.None.IsBound);
        Assert.Equal("", Hotkey.None.Format());
        Assert.False(Hotkey.TryParse("", out var hk));
        Assert.Equal(Hotkey.None, hk);
    }

    [Theory]
    [InlineData(Hotkey.ModControl | Hotkey.ModAlt, (uint)'F', "Ctrl+Alt+F")]
    [InlineData(Hotkey.ModControl, (uint)'C', "Ctrl+C")]
    [InlineData(Hotkey.ModShift | Hotkey.ModWin, (uint)'9', "Shift+Win+9")]
    [InlineData(0u, 0x77u, "F8")]                 // bare key, no modifiers
    [InlineData(Hotkey.ModControl, 0x70u, "Ctrl+F1")]
    [InlineData(0u, 0x62u, "Num2")]
    public void FormatsAndRoundTrips(uint mods, uint vk, string expected)
    {
        var hk = new Hotkey(mods, vk);
        Assert.Equal(expected, hk.Format());

        Assert.True(Hotkey.TryParse(expected, out var parsed));
        Assert.Equal(hk, parsed);
    }

    [Fact]
    public void Parse_IsCaseInsensitive_AndIgnoresSpaces()
    {
        Assert.True(Hotkey.TryParse("  control + shift + f7 ", out var hk));
        Assert.Equal(new Hotkey(Hotkey.ModControl | Hotkey.ModShift, 0x76), hk);
    }

    [Fact]
    public void Parse_ModifiersOnly_Fails()
    {
        Assert.False(Hotkey.TryParse("Ctrl+Shift", out var hk));
        Assert.Equal(Hotkey.None, hk);
    }

    [Fact]
    public void Parse_TwoMainKeys_Fails()
    {
        Assert.False(Hotkey.TryParse("Ctrl+F+G", out _));
    }

    [Fact]
    public void Parse_UnknownKey_Fails()
    {
        Assert.False(Hotkey.TryParse("Ctrl+Nonsense", out _));
    }

    [Fact]
    public void NamedKeys_RoundTrip()
    {
        foreach (var name in new[] { "Space", "Enter", "Home", "Left", "Delete", "NumAdd" })
        {
            Assert.True(Hotkey.TryParse(name, out var hk));
            Assert.Equal(name, hk.Format());
        }
    }

    [Theory]
    [InlineData("Alt+P")]
    [InlineData("Alt+O")]
    [InlineData("Plus")]     // the + / = key (OEM_PLUS), named so the "+" separator stays unambiguous
    [InlineData("Minus")]    // the - / _ key (OEM_MINUS)
    public void DefaultBindings_ParseAndRoundTrip(string binding)
    {
        Assert.True(Hotkey.TryParse(binding, out var hk));
        Assert.True(hk.IsBound);
        Assert.Equal(binding, hk.Format());
    }
}
