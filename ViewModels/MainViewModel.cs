using System.Collections.ObjectModel;
using ClipboardManager.Data;
using ClipboardManager.Models;
using ClipboardManager.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClipboardManager.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly ClipboardRepository _clipboardRepo;
    private readonly FolderRepository _folderRepo;
    private readonly SettingsService _settingsService;
    private readonly ClipboardMonitorService _monitorService;
    private readonly ImageStorageService _imageStorage;
    private readonly BackupService _backupService;

    public ObservableCollection<ClipboardItemViewModel> Items { get; } = new();
    public ObservableCollection<ClipboardFolder> Folders { get; } = new();

    [ObservableProperty] private NavigationSection _currentSection = NavigationSection.Dashboard;
    [ObservableProperty] private ClipboardItemViewModel? _activeItem;
    [ObservableProperty] private ClipboardFolder? _selectedFolder;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private ClipboardContentType? _typeFilter;
    [ObservableProperty] private SortMode _sortMode = SortMode.Newest;
    [ObservableProperty] private bool _onlyRecentlyUsed;
    [ObservableProperty] private DashboardStats _stats = new();
    [ObservableProperty] private AppSettings _settings;
    [ObservableProperty] private string _editableText = string.Empty;
    [ObservableProperty] private string _newFolderName = string.Empty;
    [ObservableProperty] private string _excludedProcessInput = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public event Action<AppSettings>? SettingsChanged;
    public event Action<ClipboardItem>? OpenImageViewerRequested;

    public MainViewModel(
        ClipboardRepository clipboardRepo,
        FolderRepository folderRepo,
        SettingsService settingsService,
        ClipboardMonitorService monitorService,
        ImageStorageService imageStorage,
        BackupService backupService,
        AppSettings settings)
    {
        _clipboardRepo = clipboardRepo;
        _folderRepo = folderRepo;
        _settingsService = settingsService;
        _monitorService = monitorService;
        _imageStorage = imageStorage;
        _backupService = backupService;
        _settings = settings;
    }

    public async Task LoadAsync()
    {
        Stats = await _clipboardRepo.GetStatsAsync();
        var folderList = await _folderRepo.GetAllAsync();
        Folders.Clear();
        foreach (var f in folderList) Folders.Add(f);

        var rows = await _clipboardRepo.QueryItemsAsync(
            CurrentSection,
            SearchQuery,
            TypeFilter,
            SelectedFolder?.Id,
            dateFromUtc: null,
            dateToUtc: null,
            SortMode,
            OnlyRecentlyUsed,
            limit: CurrentSection == NavigationSection.Dashboard ? 40 : 500);

        Items.Clear();
        foreach (var r in rows)
            Items.Add(new ClipboardItemViewModel(r, _imageStorage));

        if (ActiveItem != null)
        {
            ActiveItem = Items.FirstOrDefault(x => x.Id == ActiveItem.Id) ?? Items.FirstOrDefault();
        }
        else
        {
            ActiveItem = Items.FirstOrDefault();
        }

        EditableText = ActiveItem?.Model.TextContent ?? string.Empty;
    }

    partial void OnActiveItemChanged(ClipboardItemViewModel? value)
    {
        EditableText = value?.Model.TextContent ?? string.Empty;
    }

    partial void OnSearchQueryChanged(string value) => _ = LoadAsync();
    partial void OnTypeFilterChanged(ClipboardContentType? value) => _ = LoadAsync();
    partial void OnSortModeChanged(SortMode value) => _ = LoadAsync();
    partial void OnOnlyRecentlyUsedChanged(bool value) => _ = LoadAsync();
    partial void OnSelectedFolderChanged(ClipboardFolder? value) => _ = LoadAsync();

    [RelayCommand]
    private async Task NavigateAsync(NavigationSection section)
    {
        CurrentSection = section;
        if (section != NavigationSection.Folders)
            SelectedFolder = null;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task CopyItemAsync(ClipboardItemViewModel? item)
    {
        if (item == null) return;
        _monitorService.RestoreToClipboard(item.Model);
        await _clipboardRepo.IncrementUseCountAsync(item.Id);
        item.Model.UseCount++;
        item.RefreshMetadata();
        StatusMessage = "در کلیپ‌بورد ویندوز کپی شد.";
    }

    [RelayCommand]
    private async Task CopySelectedBulkAsync()
    {
        var selected = Items.Where(i => i.IsSelected && !string.IsNullOrEmpty(i.Model.TextContent)).ToList();
        if (selected.Count == 0) return;

        var combined = string.Join(Environment.NewLine + Environment.NewLine, selected.Select(s => s.Model.TextContent));
        var tempItem = new ClipboardItem
        {
            ContentType = ClipboardContentType.Text,
            TextContent = combined
        };
        _monitorService.RestoreToClipboard(tempItem);
        foreach (var s in selected) await _clipboardRepo.IncrementUseCountAsync(s.Id);
        StatusMessage = $"{selected.Count} مورد انتخابی کپی شد.";
    }

    [RelayCommand]
    private async Task TogglePinAsync(ClipboardItemViewModel? item)
    {
        if (item == null) return;
        item.Model.IsPinned = !item.Model.IsPinned;
        await _clipboardRepo.SetFlagAsync(item.Id, "IsPinned", item.Model.IsPinned);
        item.RefreshMetadata();
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync(ClipboardItemViewModel? item)
    {
        if (item == null) return;
        item.Model.IsFavorite = !item.Model.IsFavorite;
        await _clipboardRepo.SetFlagAsync(item.Id, "IsFavorite", item.Model.IsFavorite);
        item.RefreshMetadata();
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ToggleNeverDeleteAsync(ClipboardItemViewModel? item)
    {
        if (item == null) return;
        item.Model.NeverDelete = !item.Model.NeverDelete;
        await _clipboardRepo.SetFlagAsync(item.Id, "NeverDelete", item.Model.NeverDelete);
        item.RefreshMetadata();
    }

    [RelayCommand]
    private async Task SaveEditedTextAsync()
    {
        if (ActiveItem == null || !ActiveItem.IsTextEditable) return;
        var hash = ClipboardMonitorService.ComputeSha256("TXT:" + EditableText);
        await _clipboardRepo.UpdateTextAsync(ActiveItem.Id, EditableText, hash);
        ActiveItem.Model.TextContent = EditableText;
        ActiveItem.RefreshMetadata();
        await LoadAsync();
        StatusMessage = "متن ویرایش و ذخیره شد.";
    }

    [RelayCommand]
    private void SelectAll()
    {
        bool allSelected = Items.Count > 0 && Items.All(i => i.IsSelected);
        foreach (var item in Items)
            item.IsSelected = !allSelected;
    }

    [RelayCommand]
    private async Task DeleteItemAsync(ClipboardItemViewModel? item)
    {
        if (item == null) return;
        if (CurrentSection == NavigationSection.Trash)
        {
            var imgPaths = await _clipboardRepo.PermanentDeleteAsync(new[] { item.Id });
            _imageStorage.DeleteImages(imgPaths);
        }
        else
        {
            await _clipboardRepo.SoftDeleteAsync(new[] { item.Id });
        }
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteSelectedBulkAsync()
    {
        var ids = Items.Where(i => i.IsSelected).Select(i => i.Id).ToList();
        if (ids.Count == 0) return;

        if (CurrentSection == NavigationSection.Trash)
        {
            var imgPaths = await _clipboardRepo.PermanentDeleteAsync(ids);
            _imageStorage.DeleteImages(imgPaths);
        }
        else
        {
            await _clipboardRepo.SoftDeleteAsync(ids);
        }
        await LoadAsync();
    }

    [RelayCommand]
    private async Task RestoreSelectedBulkAsync()
    {
        var ids = Items.Where(i => i.IsSelected).Select(i => i.Id).ToList();
        if (ids.Count == 0 && ActiveItem != null) ids.Add(ActiveItem.Id);
        if (ids.Count == 0) return;

        await _clipboardRepo.RestoreAsync(ids);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task EmptyTrashAsync()
    {
        var imgs = await _clipboardRepo.EmptyTrashAsync();
        _imageStorage.DeleteImages(imgs);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ClearAllDatabaseAsync()
    {
        var imgs = await _clipboardRepo.ClearAllAsync(includeProtected: true);
        _imageStorage.DeleteImages(imgs);
        await LoadAsync();
        StatusMessage = "کل حافظه با موفقیت پاک‌سازی شد.";
    }

    [RelayCommand]
    private async Task CreateFolderAsync()
    {
        if (string.IsNullOrWhiteSpace(NewFolderName)) return;
        await _folderRepo.CreateAsync(NewFolderName);
        NewFolderName = string.Empty;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteFolderAsync(ClipboardFolder? folder)
    {
        if (folder == null) return;
        await _folderRepo.DeleteAsync(folder.Id);
        if (SelectedFolder?.Id == folder.Id) SelectedFolder = null;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task MoveSelectedToFolderAsync(ClipboardFolder? folder)
    {
        if (folder == null) return;
        var ids = Items.Where(i => i.IsSelected).Select(i => i.Id).ToList();
        if (ids.Count == 0 && ActiveItem != null) ids.Add(ActiveItem.Id);
        if (ids.Count == 0) return;

        await _clipboardRepo.MoveToFolderAsync(ids, folder.Id);
        await LoadAsync();
        StatusMessage = $"موارد انتخابی به پوشه «{folder.Name}» منتقل شدند.";
    }

    [RelayCommand]
    private void ViewFullImage(ClipboardItemViewModel? item)
    {
        if (item == null || !item.IsImage) return;
        OpenImageViewerRequested?.Invoke(item.Model);
    }

    [RelayCommand]
    private void SaveSettings()
    {
        _settingsService.Save(Settings);
        StartupService.SetStartWithWindows(Settings.StartWithWindows);
        SettingsChanged?.Invoke(Settings);
        StatusMessage = "تنظیمات ذخیره و اعمال شد.";
    }

    [RelayCommand]
    private void AddExcludedProcess()
    {
        if (string.IsNullOrWhiteSpace(ExcludedProcessInput)) return;
        var name = ExcludedProcessInput.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
        if (!Settings.ExcludedProcesses.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            Settings.ExcludedProcesses.Add(name);
            SaveSettings();
        }
        ExcludedProcessInput = string.Empty;
    }

    public Task ExportBackupAsync(string zipPath) => _backupService.ExportBackupZipAsync(zipPath);

    public async Task<int> ImportBackupAsync(string zipPath)
    {
        var count = await _backupService.ImportBackupZipAsync(zipPath);
        await LoadAsync();
        return count;
    }
}
