using System.Runtime.InteropServices;
using System.Windows.Interop;
using Sacc.Core;

namespace Sacc.App.Infrastructure;

/// <summary>
/// Registers system-wide hotkeys against a window handle and routes each press to an action. Global (not just
/// while SACC is focused) is the whole point: the player is in SCUM, which holds focus, so a plain WPF key binding
/// would never fire. Built on Win32 <c>RegisterHotKey</c> + a WM_HOTKEY message hook on the owning window.
/// </summary>
public sealed class GlobalHotkeys : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;   // don't re-fire while the key is held — a toggle must flip once per press

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly IntPtr _hwnd;
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _actions = new();
    private int _nextId = 1;
    private bool _disposed;

    /// <summary>Attach to an existing window handle. Call once the window's HWND exists (OnSourceInitialized).</summary>
    public GlobalHotkeys(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd)
                  ?? throw new InvalidOperationException("No HwndSource for the window handle.");
        _source.AddHook(WndProc);
    }

    /// <summary>
    /// Try to register <paramref name="hotkey"/> so pressing it runs <paramref name="onPressed"/>. Returns false if
    /// the hotkey is unbound, or if Windows refuses it because another application already owns that combo.
    /// </summary>
    public bool TryRegister(Hotkey hotkey, Action onPressed)
    {
        if (_disposed || !hotkey.IsBound) return false;
        int id = _nextId++;
        if (!RegisterHotKey(_hwnd, id, hotkey.Modifiers | MOD_NOREPEAT, hotkey.Key)) return false;
        _actions[id] = onPressed;
        return true;
    }

    /// <summary>Drop every registered hotkey so a fresh set can be registered after a settings change.</summary>
    public void Clear()
    {
        foreach (var id in _actions.Keys) UnregisterHotKey(_hwnd, id);
        _actions.Clear();
        _nextId = 1;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _actions.TryGetValue(wParam.ToInt32(), out var act))
        {
            handled = true;
            act();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Clear();
        _source.RemoveHook(WndProc);
    }
}
