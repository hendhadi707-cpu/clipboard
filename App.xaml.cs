using System.IO;
using System.Windows;
using ClipboardManager.Data;
using ClipboardManager.Models;
using ClipboardManager.Services;
using ClipboardManager.ViewModels;
using ClipboardManager.Views;

namespace ClipboardManager;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private ClipboardMonitorService? _monitor;
    private GlobalHotkeyService? _hotkey;
    private TrayIconService? _tray;
    private MainWindow? _mainWindow;
    private QuickAccessWindow? _quickAccessWindow;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "Global\\ClipboardManagerDesktop_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        var settingsService = new SettingsService();
        var settings = settingsService.Load();
        ApplyTheme(settings.ThemeMode);

        var dbPath = Path.Combine(settings.DataDirectory, "clipboard.db");
        var dbInit = new DatabaseInitializer(dbPath);
        await dbInit.InitializeAsync();

        var clipboardRepo = new ClipboardRepository(dbInit.ConnectionString);
        var folderRepo = new FolderRepository(dbInit.ConnectionString);
        var imageStorage = new ImageStorageService(settings.DataDirectory);
        var backupService = new BackupService(clipboardRepo, folderRepo, imageStorage);

        // Run retention cleanup on startup (never deletes Pinned or NeverDelete items)
        var orphanImgs = await clipboardRepo.RunRetentionCleanupAsync(settings);
        imageStorage.DeleteImages(orphanImgs);

        _monitor = new ClipboardMonitorService(clipboardRepo, imageStorage, () => settings);
        _monitor.Start();

        var mainVm = new MainViewModel(clipboardRepo, folderRepo, settingsService, _monitor, imageStorage, backupService, settings);
        var quickVm = new QuickAccessViewModel(clipboardRepo, _monitor, imageStorage, settings);

        _mainWindow = new MainWindow(mainVm);
        _quickAccessWindow = new QuickAccessWindow(quickVm);

        mainVm.OpenImageViewerRequested += item =>
        {
            var viewer = new ImageViewerWindow(item, imageStorage, _monitor);
            viewer.Show();
        };

        mainVm.SettingsChanged += updated =>
        {
            ApplyTheme(updated.ThemeMode);
            _tray?.UpdatePausedState(updated.MonitoringPaused);
            _hotkey?.Register(updated.HotkeyModifiers, updated.HotkeyVirtualKey);
        };

        _monitor.ItemCaptured += _ => Dispatcher.InvokeAsync(() =>
        {
            if (_mainWindow?.IsVisible == true)
                _ = mainVm.LoadAsync();
        });

        _hotkey = new GlobalHotkeyService();
        _hotkey.HotkeyPressed += () => Dispatcher.InvokeAsync(async () =>
        {
            if (_quickAccessWindow != null)
                await _quickAccessWindow.ShowPopupAsync();
        });
        _hotkey.Register(settings.HotkeyModifiers, settings.HotkeyVirtualKey);

        _tray = new TrayIconService(settings.MonitoringPaused);
        _tray.OpenMainRequested += () =>
        {
            if (_mainWindow == null) return;
            _mainWindow.Show();
            _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();
        };
        _tray.OpenQuickAccessRequested += async () =>
        {
            if (_quickAccessWindow != null)
                await _quickAccessWindow.ShowPopupAsync();
        };
        _tray.TogglePauseRequested += () =>
        {
            settings.MonitoringPaused = !settings.MonitoringPaused;
            settingsService.Save(settings);
            _tray.UpdatePausedState(settings.MonitoringPaused);
        };
        _tray.ExitRequested += () =>
        {
            _mainWindow?.ForceClose();
            Shutdown();
        };

        StartupService.SetStartWithWindows(settings.StartWithWindows);

        bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        if (!startMinimized)
        {
            _mainWindow.Show();
        }
    }

    private void ApplyTheme(string themeMode)
    {
        var uri = themeMode.Equals("Light", StringComparison.OrdinalIgnoreCase)
            ? new Uri("Themes/LightTheme.xaml", UriKind.Relative)
            : new Uri("Themes/DarkTheme.xaml", UriKind.Relative);

        Resources.MergedDictionaries.Clear();
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = uri });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkey?.Dispose();
        _monitor?.Dispose();
        _tray?.Dispose();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
