using System.Windows;
using System.Windows.Input;
using ClipboardManager.ViewModels;

namespace ClipboardManager.Views;

public partial class QuickAccessWindow : Window
{
    private readonly QuickAccessViewModel _vm;

    public QuickAccessWindow(QuickAccessViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = _vm;
        _vm.RequestClose += () => Hide();
        Loaded += async (_, _) =>
        {
            await _vm.RefreshAsync();
            SearchBox.Focus();
        };
    }

    public async Task ShowPopupAsync()
    {
        // Position near bottom-right / mouse screen work area
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 20;
        Top = workArea.Bottom - Height - 20;

        Show();
        Activate();
        await _vm.RefreshAsync();
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Hide();

    private void ItemsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        _vm.SelectAndCopyCommand.Execute(_vm.SelectedItem);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Hide();
                e.Handled = true;
                break;
            case Key.Down:
                _vm.MoveSelection(1);
                ItemsList.ScrollIntoView(_vm.SelectedItem);
                e.Handled = true;
                break;
            case Key.Up:
                _vm.MoveSelection(-1);
                ItemsList.ScrollIntoView(_vm.SelectedItem);
                e.Handled = true;
                break;
            case Key.Enter:
                _vm.SelectAndCopyCommand.Execute(_vm.SelectedItem);
                e.Handled = true;
                break;
        }
    }
}
