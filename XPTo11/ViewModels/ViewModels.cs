using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using ClipboardManager.Data;
using ClipboardManager.Models;
using ClipboardManager.Services;

namespace ClipboardManager.ViewModels
{
    public sealed class RelayCommand : ICommand
    {
        private readonly Action<object> _execute;
        public RelayCommand(Action<object> execute) { _execute = execute; }
        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object parameter) => true;
        public void Execute(object parameter) => _execute(parameter);
    }

    public abstract class NotifyBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed class ClipboardItemViewModel : NotifyBase
    {
        private readonly ImageStorageService _imageStorage;
        private BitmapImage _thumb;
        private bool _isSelected;

        public ClipboardItem Model { get; }

        public ClipboardItemViewModel(ClipboardItem model, ImageStorageService imageStorage)
        {
            Model = model;
            _imageStorage = imageStorage;
        }

        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; Raise("IsSelected"); }
        }

        public long Id => Model.Id;
        public string PreviewText => Model.PreviewText;
        public string ContentTypeLabel => Model.ContentTypeLabelFa;
        public string SourceAppName => string.IsNullOrWhiteSpace(Model.SourceAppName) ? "Windows" : Model.SourceAppName;
        public string CreatedAtText => Model.UpdatedAt.ToString("yyyy/MM/dd HH:mm");
        public int UseCount => Model.UseCount;
        public bool IsImage => Model.ContentType == ClipboardContentType.Image;
        public bool IsTextEditable => Model.ContentType != ClipboardContentType.Image && Model.ContentType != ClipboardContentType.FileDrop;

        public BitmapImage Thumbnail
        {
            get
            {
                if (_thumb != null) return _thumb;
                if (!IsImage || string.IsNullOrWhiteSpace(Model.ImageRelativePath)) return null;
                _thumb = ImageStorageService.LoadThumbnail(_imageStorage.GetAbsolutePath(Model.ImageRelativePath), 320);
                return _thumb;
            }
        }

        public void Refresh()
        {
            Raise("PreviewText");
            Raise("UseCount");
        }
    }

    public sealed class MainViewModel : NotifyBase
    {
        private readonly SqliteDatabase _db;
        private readonly SettingsService _settingsService;
        private readonly ClipboardMonitorService _monitor;
        private readonly ImageStorageService _imageStorage;
        private readonly JsonBackupService _backup;

        private NavigationSection _currentSection = NavigationSection.Dashboard;
        private ClipboardItemViewModel _activeItem;
        private ClipboardFolder _selectedFolder;
        private string _searchQuery = string.Empty;
        private ClipboardContentType? _typeFilter;
        private SortMode _sortMode = SortMode.Newest;
        private bool _onlyRecentlyUsed;
        private DashboardStats _stats = new DashboardStats();
        private string _editableText = string.Empty;
        private string _newFolderName = string.Empty;
        private string _excludedProcessInput = string.Empty;
        private string _statusMessage = string.Empty;

        public ObservableCollection<ClipboardItemViewModel> Items { get; } = new ObservableCollection<ClipboardItemViewModel>();
        public ObservableCollection<ClipboardFolder> Folders { get; } = new ObservableCollection<ClipboardFolder>();
        public AppSettings Settings { get; }

        public event Action<AppSettings> SettingsChanged;
        public event Action<ClipboardItem> OpenImageViewerRequested;

        public ICommand NavigateCommand { get; }
        public ICommand CopyItemCommand { get; }
        public ICommand CopySelectedBulkCommand { get; }
        public ICommand TogglePinCommand { get; }
        public ICommand ToggleFavoriteCommand { get; }
        public ICommand ToggleNeverDeleteCommand { get; }
        public ICommand SaveEditedTextCommand { get; }
        public ICommand SelectAllCommand { get; }
        public ICommand DeleteItemCommand { get; }
        public ICommand DeleteSelectedBulkCommand { get; }
        public ICommand RestoreSelectedBulkCommand { get; }
        public ICommand EmptyTrashCommand { get; }
        public ICommand ClearAllDatabaseCommand { get; }
        public ICommand CreateFolderCommand { get; }
        public ICommand DeleteFolderCommand { get; }
        public ICommand MoveSelectedToFolderCommand { get; }
        public ICommand ViewFullImageCommand { get; }
        public ICommand SaveSettingsCommand { get; }
        public ICommand AddExcludedProcessCommand { get; }

        public MainViewModel(
            SqliteDatabase db,
            SettingsService settingsService,
            ClipboardMonitorService monitor,
            ImageStorageService imageStorage,
            JsonBackupService backup,
            AppSettings settings)
        {
            _db = db;
            _settingsService = settingsService;
            _monitor = monitor;
            _imageStorage = imageStorage;
            _backup = backup;
            Settings = settings;

            NavigateCommand = new RelayCommand(p => { if (p is NavigationSection s) { CurrentSection = s; Load(); } });
            CopyItemCommand = new RelayCommand(p => CopyItem(p as ClipboardItemViewModel));
            CopySelectedBulkCommand = new RelayCommand(_ => CopySelectedBulk());
            TogglePinCommand = new RelayCommand(p => ToggleFlag(p as ClipboardItemViewModel, "IsPinned"));
            ToggleFavoriteCommand = new RelayCommand(p => ToggleFlag(p as ClipboardItemViewModel, "IsFavorite"));
            ToggleNeverDeleteCommand = new RelayCommand(p => ToggleFlag(p as ClipboardItemViewModel, "NeverDelete"));
            SaveEditedTextCommand = new RelayCommand(_ => SaveEditedText());
            SelectAllCommand = new RelayCommand(_ => SelectAll());
            DeleteItemCommand = new RelayCommand(p => DeleteItem(p as ClipboardItemViewModel));
            DeleteSelectedBulkCommand = new RelayCommand(_ => DeleteSelectedBulk());
            RestoreSelectedBulkCommand = new RelayCommand(_ => RestoreSelectedBulk());
            EmptyTrashCommand = new RelayCommand(_ => { _imageStorage.DeleteImages(_db.EmptyTrash()); Load(); });
            ClearAllDatabaseCommand = new RelayCommand(_ => { _imageStorage.DeleteImages(_db.ClearAll()); Load(); StatusMessage = "کل حافظه پاک‌سازی شد."; });
            CreateFolderCommand = new RelayCommand(_ => CreateFolder());
            DeleteFolderCommand = new RelayCommand(p => { if (p is ClipboardFolder f) { _db.DeleteFolder(f.Id); Load(); } });
            MoveSelectedToFolderCommand = new RelayCommand(p => MoveSelectedToFolder(p as ClipboardFolder));
            ViewFullImageCommand = new RelayCommand(p => { var vm = p as ClipboardItemViewModel; if (vm != null && vm.IsImage) OpenImageViewerRequested?.Invoke(vm.Model); });
            SaveSettingsCommand = new RelayCommand(_ => SaveSettings());
            AddExcludedProcessCommand = new RelayCommand(_ => AddExcludedProcess());
        }

        public NavigationSection CurrentSection { get => _currentSection; set { _currentSection = value; Raise("CurrentSection"); } }
        public ClipboardItemViewModel ActiveItem { get => _activeItem; set { _activeItem = value; Raise("ActiveItem"); EditableText = value?.Model.TextContent ?? string.Empty; } }
        public ClipboardFolder SelectedFolder { get => _selectedFolder; set { _selectedFolder = value; Raise("SelectedFolder"); Load(); } }
        public string SearchQuery { get => _searchQuery; set { _searchQuery = value; Raise("SearchQuery"); Load(); } }
        public ClipboardContentType? TypeFilter { get => _typeFilter; set { _typeFilter = value; Raise("TypeFilter"); Load(); } }
        public SortMode SortMode { get => _sortMode; set { _sortMode = value; Raise("SortMode"); Load(); } }
        public bool OnlyRecentlyUsed { get => _onlyRecentlyUsed; set { _onlyRecentlyUsed = value; Raise("OnlyRecentlyUsed"); Load(); } }
        public DashboardStats Stats { get => _stats; set { _stats = value; Raise("Stats"); } }
        public string EditableText { get => _editableText; set { _editableText = value; Raise("EditableText"); } }
        public string NewFolderName { get => _newFolderName; set { _newFolderName = value; Raise("NewFolderName"); } }
        public string ExcludedProcessInput { get => _excludedProcessInput; set { _excludedProcessInput = value; Raise("ExcludedProcessInput"); } }
        public string StatusMessage { get => _statusMessage; set { _statusMessage = value; Raise("StatusMessage"); } }

        public void Load()
        {
            Stats = _db.GetStats();
            Folders.Clear();
            foreach (var f in _db.GetFolders()) Folders.Add(f);

            var rows = _db.QueryItems(CurrentSection, SearchQuery, TypeFilter, SelectedFolder?.Id, SortMode, OnlyRecentlyUsed, CurrentSection == NavigationSection.Dashboard ? 40 : 500);
            Items.Clear();
            foreach (var r in rows) Items.Add(new ClipboardItemViewModel(r, _imageStorage));
            ActiveItem = Items.FirstOrDefault();
        }

        private void CopyItem(ClipboardItemViewModel vm)
        {
            if (vm == null) return;
            _monitor.RestoreToClipboard(vm.Model);
            _db.IncrementUseCount(vm.Id);
            vm.Model.UseCount++;
            vm.Refresh();
            StatusMessage = "در کلیپ‌بورد ویندوز کپی شد.";
        }

        private void CopySelectedBulk()
        {
            var selected = Items.Where(i => i.IsSelected && !string.IsNullOrEmpty(i.Model.TextContent)).ToList();
            if (selected.Count == 0) return;
            var combined = string.Join(Environment.NewLine + Environment.NewLine, selected.Select(s => s.Model.TextContent));
            _monitor.RestoreToClipboard(new ClipboardItem { ContentType = ClipboardContentType.Text, TextContent = combined });
            StatusMessage = selected.Count + " مورد انتخابی کپی شد.";
        }

        private void ToggleFlag(ClipboardItemViewModel vm, string col)
        {
            if (vm == null) return;
            bool val = col == "IsPinned" ? (vm.Model.IsPinned = !vm.Model.IsPinned)
                     : col == "IsFavorite" ? (vm.Model.IsFavorite = !vm.Model.IsFavorite)
                     : (vm.Model.NeverDelete = !vm.Model.NeverDelete);
            _db.SetFlag(vm.Id, col, val);
            Load();
        }

        private void SaveEditedText()
        {
            if (ActiveItem == null || !ActiveItem.IsTextEditable) return;
            var hash = ClipboardMonitorService.ComputeSha256("TXT:" + EditableText);
            _db.UpdateText(ActiveItem.Id, EditableText, hash);
            Load();
            StatusMessage = "متن ویرایش و ذخیره شد.";
        }

        private void SelectAll()
        {
            bool all = Items.Count > 0 && Items.All(i => i.IsSelected);
            foreach (var i in Items) i.IsSelected = !all;
        }

        private void DeleteItem(ClipboardItemViewModel vm)
        {
            if (vm == null) return;
            if (CurrentSection == NavigationSection.Trash)
                _imageStorage.DeleteImages(_db.PermanentDelete(new[] { vm.Id }));
            else
                _db.SoftDelete(new[] { vm.Id });
            Load();
        }

        private void DeleteSelectedBulk()
        {
            var ids = Items.Where(i => i.IsSelected).Select(i => i.Id).ToList();
            if (ids.Count == 0) return;
            if (CurrentSection == NavigationSection.Trash)
                _imageStorage.DeleteImages(_db.PermanentDelete(ids));
            else
                _db.SoftDelete(ids);
            Load();
        }

        private void RestoreSelectedBulk()
        {
            var ids = Items.Where(i => i.IsSelected).Select(i => i.Id).ToList();
            if (ids.Count == 0 && ActiveItem != null) ids.Add(ActiveItem.Id);
            if (ids.Count == 0) return;
            _db.Restore(ids);
            Load();
        }

        private void CreateFolder()
        {
            if (string.IsNullOrWhiteSpace(NewFolderName)) return;
            _db.CreateFolder(NewFolderName);
            NewFolderName = string.Empty;
            Load();
        }

        private void MoveSelectedToFolder(ClipboardFolder folder)
        {
            if (folder == null) return;
            var ids = Items.Where(i => i.IsSelected).Select(i => i.Id).ToList();
            if (ids.Count == 0 && ActiveItem != null) ids.Add(ActiveItem.Id);
            if (ids.Count == 0) return;
            _db.MoveToFolder(ids, folder.Id);
            Load();
        }

        private void SaveSettings()
        {
            _settingsService.Save(Settings);
            StartupService.SetStartWithWindows(Settings.StartWithWindows);
            SettingsChanged?.Invoke(Settings);
            StatusMessage = "تنظیمات ذخیره شد.";
        }

        private void AddExcludedProcess()
        {
            if (string.IsNullOrWhiteSpace(ExcludedProcessInput)) return;
            var p = ExcludedProcessInput.Trim().Replace(".exe", "");
            if (!Settings.ExcludedProcesses.Any(x => x.Equals(p, StringComparison.OrdinalIgnoreCase)))
            {
                Settings.ExcludedProcesses.Add(p);
                SaveSettings();
            }
            ExcludedProcessInput = string.Empty;
        }

        public void ExportJsonBackup(string path) => _backup.ExportJson(path);
        public int ImportJsonBackup(string path) { int c = _backup.ImportJson(path); Load(); return c; }
    }

    public sealed class QuickAccessViewModel : NotifyBase
    {
        private readonly SqliteDatabase _db;
        private readonly ClipboardMonitorService _monitor;
        private readonly ImageStorageService _imageStorage;
        private readonly AppSettings _settings;
        private string _searchQuery = string.Empty;
        private ClipboardItemViewModel _selectedItem;
        private bool _alwaysOnTop;
        private bool _autoClose;

        public ObservableCollection<ClipboardItemViewModel> RecentItems { get; } = new ObservableCollection<ClipboardItemViewModel>();
        public ICommand SelectAndCopyCommand { get; }
        public event Action RequestClose;

        public QuickAccessViewModel(SqliteDatabase db, ClipboardMonitorService monitor, ImageStorageService imageStorage, AppSettings settings)
        {
            _db = db;
            _monitor = monitor;
            _imageStorage = imageStorage;
            _settings = settings;
            _alwaysOnTop = settings.QuickAccessAlwaysOnTop;
            _autoClose = settings.QuickAccessAutoClose;
            SelectAndCopyCommand = new RelayCommand(p => SelectAndCopy(p as ClipboardItemViewModel));
        }

        public string SearchQuery { get => _searchQuery; set { _searchQuery = value; Raise("SearchQuery"); Refresh(); } }
        public ClipboardItemViewModel SelectedItem { get => _selectedItem; set { _selectedItem = value; Raise("SelectedItem"); } }
        public bool AlwaysOnTop { get => _alwaysOnTop; set { _alwaysOnTop = value; Raise("AlwaysOnTop"); } }
        public bool AutoClose { get => _autoClose; set { _autoClose = value; Raise("AutoClose"); } }

        public void Refresh()
        {
            var rows = _db.QueryItems(NavigationSection.History, SearchQuery, null, null, SortMode.Newest, false, Math.Max(20, _settings.QuickAccessItemCount));
            RecentItems.Clear();
            foreach (var r in rows) RecentItems.Add(new ClipboardItemViewModel(r, _imageStorage));
            SelectedItem = RecentItems.FirstOrDefault();
        }

        private void SelectAndCopy(ClipboardItemViewModel item)
        {
            var target = item ?? SelectedItem;
            if (target == null) return;
            _monitor.RestoreToClipboard(target.Model);
            _db.IncrementUseCount(target.Id);
            if (AutoClose) RequestClose?.Invoke();
        }

        public void MoveSelection(int delta)
        {
            if (RecentItems.Count == 0) return;
            if (SelectedItem == null) { SelectedItem = RecentItems[0]; return; }
            int idx = RecentItems.IndexOf(SelectedItem) + delta;
            if (idx < 0) idx = 0;
            if (idx >= RecentItems.Count) idx = RecentItems.Count - 1;
            SelectedItem = RecentItems[idx];
        }
    }
}
