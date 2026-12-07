using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ClipboardManager.Native
{
    internal static class Win32Methods
    {
        // Vista+ (Windows Vista, 7, 8, 10, 11)
        public const int WM_CLIPBOARDUPDATE = 0x031D;

        // Windows XP fallback (Clipboard Viewer Chain)
        public const int WM_DRAWCLIPBOARD = 0x0308;
        public const int WM_CHANGECBCHAIN = 0x030D;

        public const int WM_HOTKEY = 0x0312;

        public static bool IsVistaOrNewer => Environment.OSVersion.Version.Major >= 6;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetClipboardViewer(IntPtr hWndNewViewer);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ChangeClipboardChain(IntPtr hWndRemove, IntPtr hWndNewNext);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        public static void GetForegroundProcessInfo(out string processName, out string appTitle)
        {
            processName = string.Empty;
            appTitle = string.Empty;
            try
            {
                var hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return;
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == 0) return;
                using (var proc = Process.GetProcessById((int)pid))
                {
                    processName = proc.ProcessName ?? string.Empty;
                    appTitle = string.IsNullOrWhiteSpace(proc.MainWindowTitle) ? processName : proc.MainWindowTitle;
                }
            }
            catch
            {
                // Ignore inaccessible elevated processes
            }
        }
    }
}
