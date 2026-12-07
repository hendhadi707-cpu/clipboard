using System.Windows.Interop;
using ClipboardManager.Native;

namespace ClipboardManager.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int HotkeyId = 0x9001;
    private HwndSource? _hwndSource;
    private bool _registered;

    public event Action? HotkeyPressed;

    public bool Register(uint modifiers, uint virtualKey)
    {
        EnsureHwnd();
        Unregister();

        if (_hwndSource == null) return false;
        _registered = Win32Methods.RegisterHotKey(_hwndSource.Handle, HotkeyId, modifiers, virtualKey);
        return _registered;
    }

    public void Unregister()
    {
        if (_registered && _hwndSource != null)
        {
            Win32Methods.UnregisterHotKey(_hwndSource.Handle, HotkeyId);
            _registered = false;
        }
    }

    private void EnsureHwnd()
    {
        if (_hwndSource != null) return;
        var parameters = new HwndSourceParameters("ClipboardManagerHotkeySink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _hwndSource = new HwndSource(parameters);
        _hwndSource.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Methods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            HotkeyPressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        if (_hwndSource != null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }
    }
}
