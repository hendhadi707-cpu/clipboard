using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using ClipboardManager.Data;
using ClipboardManager.Models;
using ClipboardManager.Services;
using ClipboardManager.ViewModels;
using ClipboardManager.Views;

namespace ClipboardManager
{
    public partial class App : Application
    {
        private Mutex _mutex;
        private ClipboardMonitorService _monitor;
        private GlobalHotkeyService _hotkey;
        private TrayIconService _tray;
        private MainWindow _mainWindow;
        private QuickAccessWindow _quickAccessWindow;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            _mutex = new Mutex(true, "Global\\ClipboardManagerXPTo11_SingleInstance", out bool createdNew);
            if (!createdNew) { Shutdown(); return; }

            var settingsService = new SettingsService();
            var settings = settingsService.Load();
            ApplyTheme(settings.ThemeMode);

            var dbPath = Path.Combine(settings.DataDirectory, "clipboard.db");
            var db = new SqliteDatabase(dbPath);
            db.Initialize();

            var imageStorage = new ImageStorageService(settings.DataDirectory);
            var orphanImgs = db.RunRetentionCleanup(settings);
            imageStorage.DeleteImages(orphanImgs);

            _monitor = new ClipboardMonitorService(db, imageStorage, () => settings);
            _monitor.Start();

            var backup = new JsonBackupService(db);
            var mainVm = new MainViewModel(db, settingsService, _monitor, imageStorage, backup, settings);
            var quickVm = new QuickAccessViewModel(db, _monitor, imageStorage, settings);

            _mainWindow = new MainWindow(mainVm);
            _quickAccessWindow = new QuickAccessWindow(quickVm);

            mainVm.OpenImageViewerRequested += item => new ImageViewerWindow(item, imageStorage, _monitor).Show();
            mainVm.SettingsChanged += updated =>
            {
                ApplyTheme(updated.ThemeMode);
                _tray?.UpdatePausedState(updated.MonitoringPaused);
                _hotkey?.Register(updated.HotkeyModifiers, updated.HotkeyVirtualKey);
            };

            _monitor.ItemCaptured += _ => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_mainWindow != null && _mainWindow.IsVisible) mainVm.Load();
            }));

            _hotkey = new GlobalHotkeyService();
            _hotkey.HotkeyPressed += () => Dispatcher.BeginInvoke(new Action(() => _quickAccessWindow?.ShowPopup()));
            _hotkey.Register(settings.HotkeyModifiers, settings.HotkeyVirtualKey);

            _tray = new TrayIconService(settings.MonitoringPaused);
            _tray.OpenMainRequested += () =>
            {
                if (_mainWindow == null) return;
                _mainWindow.Show();
                _mainWindow.WindowState = WindowState.Normal;
                _mainWindow.Activate();
            };
            _tray.OpenQuickAccessRequested += () => _quickAccessWindow?.ShowPopup();
            _tray.TogglePauseRequested += () =>
            {
                settings.MonitoringPaused = !settings.MonitoringPaused;
                settingsService.Save(settings);
                _tray.UpdatePausedState(settings.MonitoringPaused);
            };
            _tray.ExitRequested += () => { _mainWindow?.ForceClose(); Shutdown(); };

            StartupService.SetStartWithWindows(settings.StartWithWindows);

            bool minimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
            if (!minimized) _mainWindow.Show();
        }

        private void ApplyTheme(string mode)
        {
            var uri = mode.Equals("Light", StringComparison.OrdinalIgnoreCase)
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
            _mutex?.Dispose();
            base.OnExit(e);
        }
    }
}
