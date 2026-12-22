using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace RightPort.App.Services;

/// <summary>
/// Registers a customizable global hotkey (default Ctrl+Shift+U) via Win32 RegisterHotKey.
/// Handles shortcut conflicts gracefully without throwing.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_ID = 0x5250; // "RP"

    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_WIN = 0x0008;
    private const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    private HwndSource? _source;
    private bool _registered;

    public event EventHandler? HotkeyPressed;
    public string? LastError { get; private set; }

    public void Attach(Window window)
    {
        var helper = new WindowInteropHelper(window);
        helper.EnsureHandle();
        _source = HwndSource.FromHwnd(helper.Handle);
        _source?.AddHook(WndProc);
    }

    public bool Register(string gesture)
    {
        Unregister();
        LastError = null;
        if (_source == null || string.IsNullOrWhiteSpace(gesture)) return false;

        if (!TryParseGesture(gesture, out uint mods, out uint vk))
        {
            LastError = $"Could not parse hotkey '{gesture}'. Try e.g. Ctrl+Shift+U.";
            return false;
        }

        if (!RegisterHotKey(_source.Handle, HOTKEY_ID, mods | MOD_NOREPEAT, vk))
        {
            int err = Marshal.GetLastWin32Error();
            LastError = err == 1409
                ? $"Shortcut '{gesture}' is already in use by another app."
                : $"Could not register shortcut '{gesture}' (error {err}).";
            return false;
        }

        _registered = true;
        return true;
    }

    public void Unregister()
    {
        if (_registered && _source != null)
        {
            UnregisterHotKey(_source.Handle, HOTKEY_ID);
            _registered = false;
        }
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
        {
            HotkeyPressed?.Invoke(this, EventArgs.Empty);
            handled = true;
        }
        return nint.Zero;
    }

    private static bool TryParseGesture(string gesture, out uint mods, out uint vk)
    {
        mods = 0;
        vk = 0;
        var parts = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var p in parts)
        {
            switch (p.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL": mods |= MOD_CONTROL; break;
                case "SHIFT": mods |= MOD_SHIFT; break;
                case "ALT": mods |= MOD_ALT; break;
                case "WIN": mods |= MOD_WIN; break;
                default:
                    if (Enum.TryParse<Key>(p, ignoreCase: true, out var key))
                        vk = (uint)KeyInterop.VirtualKeyFromKey(key);
                    break;
            }
        }
        return vk != 0;
    }

    public void Dispose()
    {
        Unregister();
        if (_source != null)
        {
            _source.RemoveHook(WndProc);
            _source = null;
        }
    }
}
