using System.Drawing;
using System.Windows.Forms;

namespace ClipboardManager.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _pauseItem;

    public event Action? OpenMainRequested;
    public event Action? OpenQuickAccessRequested;
    public event Action? TogglePauseRequested;
    public event Action? ExitRequested;

    public TrayIconService(bool isPaused)
    {
        var menu = new ContextMenuStrip();

        var openMain = new ToolStripMenuItem("باز کردن پنجره اصلی");
        openMain.Click += (_, _) => OpenMainRequested?.Invoke();

        var openQuick = new ToolStripMenuItem("پنجره دسترسی سریع (Ctrl+Shift+V)");
        openQuick.Click += (_, _) => OpenQuickAccessRequested?.Invoke();

        _pauseItem = new ToolStripMenuItem(isPaused ? "ادامه نظارت بر کلیپ‌بورد" : "توقف موقت نظارت");
        _pauseItem.Click += (_, _) => TogglePauseRequested?.Invoke();

        var exit = new ToolStripMenuItem("خروج کامل");
        exit.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(openMain);
        menu.Items.Add(openQuick);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_pauseItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exit);

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Visible = true,
            Text = "CLIPBOARD MANAGER — Everything You Copy, Always Within Reach.",
            ContextMenuStrip = menu
        };

        _notifyIcon.DoubleClick += (_, _) => OpenMainRequested?.Invoke();
    }

    public void UpdatePausedState(bool isPaused)
    {
        _pauseItem.Text = isPaused ? "ادامه نظارت بر کلیپ‌بورد" : "توقف موقت نظارت";
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
