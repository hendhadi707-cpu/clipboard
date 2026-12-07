using System.Collections.ObjectModel;
using ClipboardManager.Data;
using ClipboardManager.Models;
using ClipboardManager.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClipboardManager.ViewModels;

public sealed partial class QuickAccessViewModel : ObservableObject
{
    private readonly ClipboardRepository _repository;
    private readonly ClipboardMonitorService _monitorService;
    private readonly ImageStorageService _imageStorage;
    private readonly AppSettings _settings;

    public ObservableCollection<ClipboardItemViewModel> RecentItems { get; } = new();

    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private ClipboardItemViewModel? _selectedItem;
    [ObservableProperty] private bool _alwaysOnTop;
    [ObservableProperty] private bool _autoClose;

    public event Action? RequestClose;

    public QuickAccessViewModel(
        ClipboardRepository repository,
        ClipboardMonitorService monitorService,
        ImageStorageService imageStorage,
        AppSettings settings)
    {
        _repository = repository;
        _monitorService = monitorService;
        _imageStorage = imageStorage;
        _settings = settings;
        _alwaysOnTop = settings.QuickAccessAlwaysOnTop;
        _autoClose = settings.QuickAccessAutoClose;
    }

    public async Task RefreshAsync()
    {
        var rows = await _repository.GetQuickAccessItemsAsync(SearchQuery, Math.Max(20, _settings.QuickAccessItemCount));
        RecentItems.Clear();
        foreach (var row in rows)
            RecentItems.Add(new ClipboardItemViewModel(row, _imageStorage));
        SelectedItem = RecentItems.FirstOrDefault();
    }

    partial void OnSearchQueryChanged(string value) => _ = RefreshAsync();

    [RelayCommand]
    private async Task SelectAndCopyAsync(ClipboardItemViewModel? item)
    {
        var target = item ?? SelectedItem;
        if (target == null) return;

        _monitorService.RestoreToClipboard(target.Model);
        await _repository.IncrementUseCountAsync(target.Id);

        if (AutoClose)
            RequestClose?.Invoke();
    }

    public void MoveSelection(int delta)
    {
        if (RecentItems.Count == 0) return;
        if (SelectedItem == null)
        {
            SelectedItem = RecentItems[0];
            return;
        }
        int idx = RecentItems.IndexOf(SelectedItem);
        int next = Math.Clamp(idx + delta, 0, RecentItems.Count - 1);
        SelectedItem = RecentItems[next];
    }
}
