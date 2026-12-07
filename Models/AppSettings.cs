using System.IO;

namespace ClipboardManager.Models;

public sealed class AppSettings
{
    public string ThemeMode { get; set; } = "Dark"; // "Light" | "Dark"
    public bool IsRtl { get; set; } = true;
    public bool StartWithWindows { get; set; } = true;
    public bool MonitoringPaused { get; set; } = false;
    public bool SaveImages { get; set; } = true;
    public bool FilterSensitiveData { get; set; } = true;

    // Quick Access Hotkey: Ctrl + Shift + V
    public uint HotkeyModifiers { get; set; } = 0x0002 | 0x0004; // MOD_CONTROL | MOD_SHIFT
    public uint HotkeyVirtualKey { get; set; } = 0x56; // 'V'
    public int QuickAccessItemCount { get; set; } = 25;
    public bool QuickAccessAutoClose { get; set; } = true;
    public bool QuickAccessAlwaysOnTop { get; set; } = true;
    public double QuickAccessWidth { get; set; } = 440;
    public double QuickAccessHeight { get; set; } = 560;

    // Retention & Storage limits
    public int MaxRecordCount { get; set; } = 50000;
    public int MaxStorageMb { get; set; } = 2048;
    public int AutoDeleteDays { get; set; } = 0; // 0 = disabled (forever)
    public int TrashRetentionDays { get; set; } = 30;

    public string DataDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ClipboardManager");

    public List<string> ExcludedProcesses { get; set; } = new()
    {
        "KeePass",
        "KeePassXC",
        "Bitwarden",
        "1Password"
    };
}
