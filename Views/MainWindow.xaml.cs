using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ClipboardManager.Models;
using ClipboardManager.ViewModels;
using Microsoft.Win32;

namespace ClipboardManager.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private bool _allowClose;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = _vm;
        FlowDirection = _vm.Settings.IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Loaded += async (_, _) => await _vm.LoadAsync();
    }

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            // Keep background clipboard listener & Ctrl+Shift+V working in Tray
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private void SortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_vm == null || sender is not ComboBox cb) return;
        _vm.SortMode = (SortMode)cb.SelectedIndex;
    }

    private void TypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_vm == null || sender is not ComboBox cb) return;
        _vm.TypeFilter = cb.SelectedIndex switch
        {
            1 => ClipboardContentType.Text,
            2 => ClipboardContentType.Link,
            3 => ClipboardContentType.Code,
            4 => ClipboardContentType.Image,
            5 => ClipboardContentType.FileDrop,
            _ => null
        };
    }

    private void DarkTheme_Click(object sender, RoutedEventArgs e)
    {
        _vm.Settings.ThemeMode = "Dark";
        _vm.SaveSettingsCommand.Execute(null);
    }

    private void LightTheme_Click(object sender, RoutedEventArgs e)
    {
        _vm.Settings.ThemeMode = "Light";
        _vm.SaveSettingsCommand.Execute(null);
    }

    private async void ExportBackup_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Clipboard Backup (*.zip)|*.zip",
            FileName = $"ClipboardManager_Backup_{DateTime.Now:yyyyMMdd_HHmm}.zip"
        };
        if (dlg.ShowDialog() == true)
        {
            await _vm.ExportBackupAsync(dlg.FileName);
            _vm.StatusMessage = "نسخه پشتیبان با موفقیت ذخیره شد.";
        }
    }

    private async void ImportBackup_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Clipboard Backup (*.zip)|*.zip"
        };
        if (dlg.ShowDialog() == true)
        {
            var count = await _vm.ImportBackupAsync(dlg.FileName);
            _vm.StatusMessage = $"{count} مورد جدید از نسخه پشتیبان بازیابی شد.";
        }
    }

    private async void ClearAllWithConfirm_Click(object sender, RoutedEventArgs e)
    {
        var res = MessageBox.Show(
            "آیا مطمئن هستید که می‌خواهید تمام موارد ذخیره‌شده و تصاویر محلی را برای همیشه پاک کنید؟",
            "تأیید پاک‌سازی کامل",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (res == MessageBoxResult.Yes)
        {
            await _vm.ClearAllDatabaseCommand.ExecuteAsync(null);
        }
    }
}
