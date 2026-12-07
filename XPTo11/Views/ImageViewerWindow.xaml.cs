using System.IO;
using System.Windows;
using ClipboardManager.Models;
using ClipboardManager.Services;
using Microsoft.Win32;

namespace ClipboardManager.Views
{
    public partial class ImageViewerWindow : Window
    {
        private readonly ClipboardItem _item;
        private readonly ImageStorageService _imageStorage;
        private readonly ClipboardMonitorService _monitor;

        public ImageViewerWindow(ClipboardItem item, ImageStorageService imageStorage, ClipboardMonitorService monitor)
        {
            InitializeComponent();
            _item = item;
            _imageStorage = imageStorage;
            _monitor = monitor;

            TitleBlock.Text = item.Title;
            MetaBlock.Text = string.Format("{0}x{1} · {2} · {3:yyyy/MM/dd HH:mm}", item.ImageWidth ?? 0, item.ImageHeight ?? 0, item.FormattedSize, item.CreatedAt);

            if (!string.IsNullOrWhiteSpace(item.ImageRelativePath))
                FullImage.Source = ImageStorageService.LoadFullImage(_imageStorage.GetAbsolutePath(item.ImageRelativePath));
        }

        private void CopyImage_Click(object sender, RoutedEventArgs e)
        {
            _monitor.RestoreToClipboard(_item);
            StatusText.Text = "تصویر در کلیپ‌بورد کپی شد.";
        }

        private void SaveAs_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_item.ImageRelativePath)) return;
            var src = _imageStorage.GetAbsolutePath(_item.ImageRelativePath);
            if (!File.Exists(src)) return;

            var dlg = new SaveFileDialog { Filter = "PNG Image (*.png)|*.png", FileName = "clipboard_" + _item.Id + ".png" };
            if (dlg.ShowDialog() == true)
            {
                File.Copy(src, dlg.FileName, true);
                StatusText.Text = "در مسیر " + dlg.FileName + " ذخیره شد.";
            }
        }
    }
}
