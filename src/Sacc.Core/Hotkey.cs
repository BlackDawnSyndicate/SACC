using System.Globalization;
using System.Text;

namespace Sacc.Core;

/// <summary>
/// A global hotkey: zero or more modifier keys plus one main key, stored as the Win32 virtual-key values that
/// <c>RegisterHotKey</c> takes directly. Pure and persistence-friendly — <see cref="Format"/> and
/// <see cref="TryParse"/> round-trip a human string like "Ctrl+Alt+F7", which is what the profile stores. The
/// profile key is new, so older profiles that lack it simply read as unbound (S-018: never reinterpret a key).
/// </summary>
public readonly record struct Hotkey(uint Modifiers, uint Key)
{
    // RegisterHotKey fsModifiers flags.
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;

    /// <summary>The unbound hotkey (no main key); <see cref="IsBound"/> is false and it registers nothing.</summary>
    public static readonly Hotkey None = new(0, 0);

    /// <summary>True once a main key is set.</summary>
    public bool IsBound => Key != 0;

    /// <summary>Human-readable, round-trippable form, e.g. "Ctrl+Shift+F" (empty when unbound).</summary>
    public string Format()
    {
        if (!IsBound) return "";
        var sb = new StringBuilder();
        if ((Modifiers & ModControl) != 0) sb.Append("Ctrl+");
        if ((Modifiers & ModAlt) != 0) sb.Append("Alt+");
        if ((Modifiers & ModShift) != 0) sb.Append("Shift+");
        if ((Modifiers & ModWin) != 0) sb.Append("Win+");
        sb.Append(KeyName(Key));
        return sb.ToString();
    }

    public override string ToString() => Format();

    /// <summary>
    /// Parse a string produced by <see cref="Format"/> (case-insensitive; surrounding spaces ignored). A blank
    /// string, or one with no main key, yields <see cref="None"/> and returns false.
    /// </summary>
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = None;
        if (string.IsNullOrWhiteSpace(text)) return false;
        uint mods = 0, key = 0;
        foreach (var raw in text.Split('+'))
        {
            var part = raw.Trim();
            if (part.Length == 0) continue;
            switch (part.ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= ModControl; break;
                case "alt": mods |= ModAlt; break;
                case "shift": mods |= ModShift; break;
                case "win": case "windows": case "super": mods |= ModWin; break;
                default:
                    if (key != 0 || !TryKeyCode(part, out key)) { hotkey = None; return false; }
                    break;
            }
        }
        if (key == 0) { hotkey = None; return false; }
        hotkey = new Hotkey(mods, key);
        return true;
    }

    // --- virtual-key <-> name table (the keys worth binding; Win32 VK values are stable across Windows) ---

    private static string KeyName(uint vk)
    {
        if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();          // A-Z
        if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();          // 0-9 (top row)
        if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x70 + 1);          // F1-F24
        if (vk >= 0x60 && vk <= 0x69) return "Num" + (vk - 0x60);            // Numpad 0-9
        return Named.TryGetValue(vk, out var n) ? n : "0x" + vk.ToString("X2");
    }

    private static bool TryKeyCode(string name, out uint vk)
    {
        vk = 0;
        if (name.Length == 1)
        {
            char c = char.ToUpperInvariant(name[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') { vk = c; return true; }
        }
        var up = name.ToUpperInvariant();
        if (up.Length >= 2 && up[0] == 'F' && int.TryParse(up.AsSpan(1), out var f) && f is >= 1 and <= 24)
        { vk = (uint)(0x70 + f - 1); return true; }
        if (up.StartsWith("NUM") && up.Length > 3 && int.TryParse(up.AsSpan(3), out var n) && n is >= 0 and <= 9)
        { vk = (uint)(0x60 + n); return true; }
        if (up.StartsWith("0X") && uint.TryParse(up.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex) && hex != 0)
        { vk = hex; return true; }
        foreach (var kv in Named)
            if (string.Equals(kv.Value, name, StringComparison.OrdinalIgnoreCase)) { vk = kv.Key; return true; }
        return false;
    }

    private static readonly IReadOnlyDictionary<uint, string> Named = new Dictionary<uint, string>
    {
        [0x20] = "Space", [0x0D] = "Enter", [0x09] = "Tab",
        [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End", [0x24] = "Home",
        [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down",
        [0x2D] = "Insert", [0x2E] = "Delete", [0x08] = "Backspace",
        [0x6A] = "NumMultiply", [0x6B] = "NumAdd", [0x6D] = "NumSubtract",
        [0x6E] = "NumDecimal", [0x6F] = "NumDivide",
        [0xBC] = "Comma", [0xBE] = "Period", [0xBD] = "Minus", [0xBB] = "Plus",
        [0xC0] = "Backtick", [0xDB] = "LBracket", [0xDD] = "RBracket",
        [0xBA] = "Semicolon", [0xDE] = "Quote", [0xDC] = "Backslash", [0xBF] = "Slash",
    };
}
