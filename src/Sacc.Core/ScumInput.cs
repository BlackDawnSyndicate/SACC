using System;
using System.Collections.Generic;
using System.IO;

namespace Sacc.Core;

/// <summary>
/// One key binding read from SCUM's <c>Input.ini</c>: the main key's name (SCUM/Unreal spelling,
/// e.g. <c>C</c>, <c>F9</c>, <c>SpaceBar</c>) plus which modifiers it holds. The app layer maps the
/// key name to a Windows virtual-key when it needs to synthesise the press.
/// </summary>
public readonly record struct ScumKeybind(string Key, bool Ctrl, bool Shift, bool Alt, bool Cmd)
{
    /// <summary>True when an actual key is bound (SCUM writes <c>Key=None</c> for an unbound action).</summary>
    public bool HasKey => !string.IsNullOrWhiteSpace(Key) && !Key.Equals("None", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Reads and edits key bindings in the text of SCUM's <c>Input.ini</c>. Pure string work; no file access.</summary>
public static class ScumInput
{
    /// <summary>The copy-location action, whose default binding is Ctrl+C.</summary>
    public const string CopyLocationAction = "Mapping_CopyLocation";

    /// <summary>
    /// Keys SACC may suggest for copy-location, in priority order. Each must be (a) one SACC can actually synthesise
    /// via SendInput, and (b) safe even when the player happens to be physically holding Ctrl/Shift/Alt as SACC presses
    /// it. That rules out F4 (Alt+F4 quits), Tab/Escape (Alt+Tab / Alt+Esc / Ctrl+Esc), and — crucially — Pause, which
    /// looks ideal but can't be injected (its scan code collides with NumLock). ScrollLock leads: inert, almost never
    /// bound in-game, and a clean single-byte scan code. Then the upper function keys, then the editing-cluster keys
    /// (injected with the extended-key flag). The chooser skips any already bound to a control.
    /// </summary>
    public static readonly string[] SuggestedCopyKeys =
        { "ScrollLock", "F9", "F8", "F7", "F6", "F5", "Insert", "Delete", "Home", "End" };

    /// <summary>
    /// Pulls one <c>ActionMappings</c> entry (e.g. <see cref="CopyLocationAction"/>) out of the contents of
    /// <c>Input.ini</c>. A line looks like:
    /// <code>ActionMappings=(ActionName="Mapping_CopyLocation",bShift=False,bCtrl=True,bAlt=False,bCmd=False,Key=C)</code>
    /// If the same action is bound more than once the last entry wins, matching how the game loads the file.
    /// Field order inside the entry is not assumed. Returns false when the action is absent or left unbound.
    /// </summary>
    public static bool TryParseActionBinding(string? iniText, string actionName, out ScumKeybind bind)
    {
        bind = default;
        if (string.IsNullOrEmpty(iniText) || string.IsNullOrEmpty(actionName)) return false;

        var token = "ActionName=\"" + actionName + "\"";
        string? chosen = null;
        using var reader = new StringReader(iniText);
        for (var line = reader.ReadLine(); line != null; line = reader.ReadLine())
            if (line.Contains(token, StringComparison.Ordinal)) chosen = line; // last wins

        if (chosen == null) return false;

        bind = new ScumKeybind(
            Field(chosen, "Key") ?? "",
            Ctrl: Flag(chosen, "bCtrl"),
            Shift: Flag(chosen, "bShift"),
            Alt: Flag(chosen, "bAlt"),
            Cmd: Flag(chosen, "bCmd"));
        return bind.HasKey;
    }

    /// <summary>
    /// Every key name bound by any <c>ActionMappings</c> or <c>AxisMappings</c> entry in the file (modifiers ignored).
    /// This is the set of keys SACC must not reuse, so a suggested copy-location key never fights a game control.
    /// </summary>
    public static HashSet<string> BoundKeys(string? iniText)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(iniText)) return keys;
        using var reader = new StringReader(iniText);
        for (var line = reader.ReadLine(); line != null; line = reader.ReadLine())
        {
            if (line.IndexOf("ActionMappings=", StringComparison.Ordinal) < 0 &&
                line.IndexOf("AxisMappings=", StringComparison.Ordinal) < 0) continue;
            var key = Field(line, "Key");
            if (!string.IsNullOrEmpty(key) && !key.Equals("None", StringComparison.OrdinalIgnoreCase))
                keys.Add(key);
        }
        return keys;
    }

    /// <summary>
    /// Picks the first <see cref="SuggestedCopyKeys"/> entry not already bound to a control, or null when every
    /// suggestion is taken (the caller then asks the player to free a key in SCUM themselves).
    /// </summary>
    public static string? ChooseCopyKey(string? iniText)
    {
        var used = BoundKeys(iniText);
        foreach (var k in SuggestedCopyKeys)
            if (!used.Contains(k)) return k;
        return null;
    }

    /// <summary>
    /// Returns <paramref name="iniText"/> with <see cref="CopyLocationAction"/> rebound to <paramref name="key"/> with
    /// no modifiers. Rewrites the existing entry in place (preserving the surrounding bytes and line endings) if present;
    /// otherwise inserts a new entry next to the other <c>ActionMappings</c> so it lands in the right config section.
    /// </summary>
    public static string WithCopyLocationBoundTo(string iniText, string key)
    {
        var entry = $"ActionMappings=(ActionName=\"{CopyLocationAction}\",bShift=False,bCtrl=False,bAlt=False,bCmd=False,Key={key})";
        var token = "ActionName=\"" + CopyLocationAction + "\"";

        var at = iniText.IndexOf(token, StringComparison.Ordinal);
        if (at >= 0)
        {
            // Replace just the line carrying the token, keeping the newline characters on either side intact.
            var lineStart = iniText.LastIndexOf('\n', at) + 1;          // 0 if the token is on the first line
            var lineEnd = iniText.IndexOf('\n', at);
            if (lineEnd < 0) lineEnd = iniText.Length;
            if (lineEnd > lineStart && iniText[lineEnd - 1] == '\r') lineEnd--; // leave a trailing \r in place
            return iniText[..lineStart] + entry + iniText[lineEnd..];
        }

        // No existing entry: drop one in beside the first ActionMappings line so it stays in [/Script/Engine.InputSettings].
        var nl = iniText.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var anchor = iniText.IndexOf("ActionMappings=", StringComparison.Ordinal);
        if (anchor < 0) anchor = iniText.IndexOf("AxisMappings=", StringComparison.Ordinal);
        if (anchor >= 0)
        {
            var insertAt = iniText.LastIndexOf('\n', anchor) + 1;
            return iniText[..insertAt] + entry + nl + iniText[insertAt..];
        }

        // Nothing to anchor to: append (last resort).
        var sep = iniText.Length == 0 || iniText.EndsWith("\n", StringComparison.Ordinal) ? "" : nl;
        return iniText + sep + entry + nl;
    }

    private static bool Flag(string line, string name) =>
        string.Equals(Field(line, name), "True", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads <c>name=VALUE</c> from one entry, where VALUE runs to the next comma or close-paren.</summary>
    private static string? Field(string line, string name)
    {
        var needle = name + "=";
        var i = line.IndexOf(needle, StringComparison.Ordinal);
        if (i < 0) return null;
        i += needle.Length;
        var j = i;
        while (j < line.Length && line[j] != ',' && line[j] != ')') j++;
        return line.Substring(i, j - i).Trim();
    }
}
