using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Sacc.App.Infrastructure;

/// <summary>
/// A read-only text box that captures a key chord. Click it, press the combo you want (e.g. Ctrl+Alt+F) and it
/// stores the canonical <see cref="Sacc.Core.Hotkey"/> string in <see cref="Hotkey"/>; Esc / Backspace / Delete
/// clears the binding. A modifier-only press is ignored until a real key arrives. The owner binds <see cref="Hotkey"/>
/// two-way to a setting and (re)registers the global hotkey when it changes.
/// </summary>
public sealed class HotkeyBox : TextBox
{
    public static readonly DependencyProperty HotkeyProperty = DependencyProperty.Register(
        nameof(Hotkey), typeof(string), typeof(HotkeyBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnHotkeyChanged));

    /// <summary>The captured hotkey as a canonical string (e.g. "Ctrl+Alt+F"); empty when unbound.</summary>
    public string Hotkey
    {
        get => (string)GetValue(HotkeyProperty);
        set => SetValue(HotkeyProperty, value);
    }

    public HotkeyBox()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        IsUndoEnabled = false;
        Cursor = Cursors.Hand;
        ContextMenu = null;          // no paste — capture is the only way to set it
        UpdateDisplay();
    }

    private static void OnHotkeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((HotkeyBox)d).UpdateDisplay();

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        UpdateDisplay();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        UpdateDisplay();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        e.Handled = true;   // keep every keystroke out of the text buffer; we interpret it ourselves
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key is Key.Escape or Key.Back or Key.Delete)
        {
            Hotkey = "";
            Keyboard.ClearFocus();
            return;
        }

        // Wait for a non-modifier key.
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System or Key.None)
            return;

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0) return;

        uint mods = 0;
        var m = Keyboard.Modifiers;
        if ((m & ModifierKeys.Control) != 0) mods |= Sacc.Core.Hotkey.ModControl;
        if ((m & ModifierKeys.Alt) != 0) mods |= Sacc.Core.Hotkey.ModAlt;
        if ((m & ModifierKeys.Shift) != 0) mods |= Sacc.Core.Hotkey.ModShift;
        if ((m & ModifierKeys.Windows) != 0) mods |= Sacc.Core.Hotkey.ModWin;

        Hotkey = new Sacc.Core.Hotkey(mods, vk).Format();
        Keyboard.ClearFocus();   // commit and leave so the owner re-registers
    }

    private void UpdateDisplay()
    {
        var bound = string.IsNullOrEmpty(Hotkey);
        Text = IsKeyboardFocusWithin
            ? (bound ? "press keys…  (Esc = clear)" : $"{Hotkey}   (press new keys)")
            : (bound ? "Not bound" : Hotkey);
    }
}
