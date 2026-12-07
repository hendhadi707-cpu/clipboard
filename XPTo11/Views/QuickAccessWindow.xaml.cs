using System.Windows;
using System.Windows.Input;
using ClipboardManager.ViewModels;

namespace ClipboardManager.Views
{
    public partial class QuickAccessWindow : Window
    {
        private readonly QuickAccessViewModel _vm;

        public QuickAccessWindow(QuickAccessViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = _vm;
            _vm.RequestClose += () => Hide();
            Loaded += (s, e) => { _vm.Refresh(); SearchBox.Focus(); };
        }

        public void ShowPopup()
        {
            var work = SystemParameters.WorkArea;
            Left = work.Right - Width - 20;
            Top = work.Bottom - Height - 20;
            Show();
            Activate();
            _vm.Refresh();
            SearchBox.Focus();
            SearchBox.SelectAll();
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Hide();

        private void ItemsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            _vm.SelectAndCopyCommand.Execute(_vm.SelectedItem);
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { Hide(); e.Handled = true; }
            else if (e.Key == Key.Down) { _vm.MoveSelection(1); ItemsList.ScrollIntoView(_vm.SelectedItem); e.Handled = true; }
            else if (e.Key == Key.Up) { _vm.MoveSelection(-1); ItemsList.ScrollIntoView(_vm.SelectedItem); e.Handled = true; }
            else if (e.Key == Key.Enter) { _vm.SelectAndCopyCommand.Execute(_vm.SelectedItem); e.Handled = true; }
        }
    }
}
