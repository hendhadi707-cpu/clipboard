using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ClipboardManager.Models;
using ClipboardManager.ViewModels;
using Microsoft.Win32;

namespace ClipboardManager.Views
{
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
            Loaded += (s, e) => _vm.Load();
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
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnClosing(e);
        }

        private void SortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_vm == null || !(sender is ComboBox cb)) return;
            _vm.SortMode = (SortMode)cb.SelectedIndex;
        }

        private void TypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_vm == null || !(sender is ComboBox cb)) return;
            switch (cb.SelectedIndex)
            {
                case 1: _vm.TypeFilter = ClipboardContentType.Text; break;
                case 2: _vm.TypeFilter = ClipboardContentType.Link; break;
                case 3: _vm.TypeFilter = ClipboardContentType.Code; break;
                case 4: _vm.TypeFilter = ClipboardContentType.Image; break;
                case 5: _vm.TypeFilter = ClipboardContentType.FileDrop; break;
                default: _vm.TypeFilter = null; break;
            }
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

        private void ExportBackup_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "JSON Backup (*.json)|*.json", FileName = "ClipboardManager_Backup_" + DateTime.Now.ToString("yyyyMMdd") + ".json" };
            if (dlg.ShowDialog() == true)
            {
                _vm.ExportJsonBackup(dlg.FileName);
                _vm.StatusMessage = "نسخه پشتیبان ذخیره شد.";
            }
        }

        private void ImportBackup_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "JSON Backup (*.json)|*.json" };
            if (dlg.ShowDialog() == true)
            {
                int count = _vm.ImportJsonBackup(dlg.FileName);
                _vm.StatusMessage = count + " مورد بازیابی شد.";
            }
        }

        private void ClearAllWithConfirm_Click(object sender, RoutedEventArgs e)
        {
            var res = MessageBox.Show("آیا مطمئن هستید که کل حافظه کلیپ‌بورد پاک شود؟", "تأیید پاک‌سازی", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (res == MessageBoxResult.Yes)
                _vm.ClearAllDatabaseCommand.Execute(null);
        }
    }
}
