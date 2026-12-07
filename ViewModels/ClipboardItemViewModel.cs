using System.Windows.Media.Imaging;
using ClipboardManager.Models;
using ClipboardManager.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClipboardManager.ViewModels;

public sealed partial class ClipboardItemViewModel : ObservableObject
{
    private readonly ImageStorageService _imageStorage;
    private BitmapImage? _thumbnail;

    public ClipboardItem Model { get; }

    [ObservableProperty]
    private bool _isSelected;

    public ClipboardItemViewModel(ClipboardItem model, ImageStorageService imageStorage)
    {
        Model = model;
        _imageStorage = imageStorage;
    }

    public long Id => Model.Id;
    public ClipboardContentType ContentType => Model.ContentType;
    public string Title => Model.Title;
    public string PreviewText => Model.PreviewText;
    public string ContentTypeLabel => Model.ContentTypeLabelFa;
    public string SourceAppName => string.IsNullOrWhiteSpace(Model.SourceAppName) ? "Windows" : Model.SourceAppName;
    public string CreatedAtText => Model.UpdatedAt.ToString("yyyy/MM/dd HH:mm");
    public string FormattedSize => Model.FormattedSize;
    public bool IsPinned => Model.IsPinned;
    public bool IsFavorite => Model.IsFavorite;
    public bool NeverDelete => Model.NeverDelete;
    public int UseCount => Model.UseCount;
    public bool IsImage => Model.ContentType == ClipboardContentType.Image;
    public bool IsTextEditable => Model.ContentType is ClipboardContentType.Text or ClipboardContentType.Code or ClipboardContentType.Link or ClipboardContentType.Html;

    public BitmapImage? Thumbnail
    {
        get
        {
            if (_thumbnail != null) return _thumbnail;
            if (!IsImage || string.IsNullOrWhiteSpace(Model.ImageRelativePath)) return null;
            _thumbnail = ImageStorageService.LoadThumbnail(_imageStorage.GetAbsolutePath(Model.ImageRelativePath), 320);
            return _thumbnail;
        }
    }

    public void RefreshMetadata()
    {
        OnPropertyChanged(nameof(IsPinned));
        OnPropertyChanged(nameof(IsFavorite));
        OnPropertyChanged(nameof(NeverDelete));
        OnPropertyChanged(nameof(UseCount));
        OnPropertyChanged(nameof(PreviewText));
        OnPropertyChanged(nameof(Title));
    }
}
