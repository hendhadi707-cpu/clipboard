using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using ClipboardManager.Data;
using ClipboardManager.Models;
using ClipboardManager.Native;
using Microsoft.Win32;
using Clipboard = System.Windows.Clipboard;
using DataFormats = System.Windows.DataFormats;
using DataObject = System.Windows.DataObject;
using TextDataFormat = System.Windows.TextDataFormat;

namespace ClipboardManager.Services
{
    public sealed class SettingsService
    {
        private static readonly string ConfigPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClipboardManager",
            "settings.json");

        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public AppSettings Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                    return Json.Deserialize<AppSettings>(File.ReadAllText(ConfigPath)) ?? new AppSettings();
            }
            catch { }
            return new AppSettings();
        }

        public void Save(AppSettings settings)
        {
            var dir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ConfigPath, Json.Serialize(settings));
        }
    }

    public static class SensitiveDataFilter
    {
        private static readonly Regex PrivateKeyRx = new Regex(@"-----BEGIN (?:RSA |EC |OPENSSH |PGP )?PRIVATE KEY-----", RegexOptions.Compiled);
        private static readonly Regex TokenRx = new Regex(@"^(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{24,}$|^sk_(?:live|test)_[A-Za-z0-9]{16,}$|^AKIA[0-9A-Z]{16}$", RegexOptions.Compiled);

        public static bool IsLikelySensitive(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            var t = text.Trim();
            if (PrivateKeyRx.IsMatch(t) || TokenRx.IsMatch(t)) return true;

            if (!t.Contains(" ") && !t.Contains("\n") && t.Length >= 12 && t.Length <= 64)
            {
                if (t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    t.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                    t.Contains(":\\"))
                    return false;

                int classes = (t.Any(char.IsUpper) ? 1 : 0) + (t.Any(char.IsLower) ? 1 : 0) +
                              (t.Any(char.IsDigit) ? 1 : 0) + (t.Any(c => !char.IsLetterOrDigit(c)) ? 1 : 0);
                if (classes == 4) return true;
            }
            return false;
        }
    }

    public sealed class ImageStorageService
    {
        private readonly string _imagesRoot;

        public ImageStorageService(string dataDir)
        {
            _imagesRoot = Path.Combine(dataDir, "Images");
            Directory.CreateDirectory(_imagesRoot);
        }

        public string GetAbsolutePath(string relativePath) => Path.Combine(_imagesRoot, relativePath);

        public void SaveBitmap(BitmapSource bitmap, out string relPath, out int width, out int height, out long byteSize, out string shaHash)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                encoder.Save(ms);
                bytes = ms.ToArray();
            }

            using (var sha = SHA256.Create())
            {
                shaHash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
            }

            var monthFolder = DateTime.Now.ToString("yyyy-MM");
            var folderPath = Path.Combine(_imagesRoot, monthFolder);
            Directory.CreateDirectory(folderPath);

            var fileName = shaHash.Substring(0, 16) + "_" + Guid.NewGuid().ToString("N") + ".png";
            relPath = Path.Combine(monthFolder, fileName);
            File.WriteAllBytes(Path.Combine(_imagesRoot, relPath), bytes);

            width = bitmap.PixelWidth;
            height = bitmap.PixelHeight;
            byteSize = bytes.LongLength;
        }

        public static BitmapImage LoadThumbnail(string absolutePath, int decodeWidth = 320)
        {
            if (!File.Exists(absolutePath)) return null;
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.DecodePixelWidth = decodeWidth;
            img.UriSource = new Uri(absolutePath, UriKind.Absolute);
            img.EndInit();
            img.Freeze();
            return img;
        }

        public static BitmapImage LoadFullImage(string absolutePath)
        {
            if (!File.Exists(absolutePath)) return null;
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.UriSource = new Uri(absolutePath, UriKind.Absolute);
            img.EndInit();
            img.Freeze();
            return img;
        }

        public void DeleteImages(IEnumerable<string> relativePaths)
        {
            foreach (var rel in relativePaths)
            {
                if (string.IsNullOrWhiteSpace(rel)) continue;
                var abs = GetAbsolutePath(rel);
                try { if (File.Exists(abs)) File.Delete(abs); } catch { }
            }
        }
    }

    public sealed class ClipboardMonitorService : IDisposable
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private readonly SqliteDatabase _db;
        private readonly ImageStorageService _imageStorage;
        private readonly Func<AppSettings> _getSettings;
        private HwndSource _hwndSource;
        private IntPtr _nextClipboardViewer = IntPtr.Zero;
        private bool _usingVistaListener;
        private volatile bool _ignoreNext;
        private DateTime _lastCaptureUtc = DateTime.MinValue;
        private string _lastHash = string.Empty;

        public event Action<ClipboardItem> ItemCaptured;

        public ClipboardMonitorService(SqliteDatabase db, ImageStorageService imageStorage, Func<AppSettings> getSettings)
        {
            _db = db;
            _imageStorage = imageStorage;
            _getSettings = getSettings;
        }

        public void Start()
        {
            if (_hwndSource != null) return;
            var p = new HwndSourceParameters("ClipboardManagerUniversalListener") { Width = 0, Height = 0, WindowStyle = 0 };
            _hwndSource = new HwndSource(p);
            _hwndSource.AddHook(WndProc);

            if (Win32Methods.IsVistaOrNewer)
            {
                _usingVistaListener = Win32Methods.AddClipboardFormatListener(_hwndSource.Handle);
            }
            else
            {
                // Windows XP SP3 fallback using classic Clipboard Viewer chain
                _usingVistaListener = false;
                _nextClipboardViewer = Win32Methods.SetClipboardViewer(_hwndSource.Handle);
            }
        }

        public void RestoreToClipboard(ClipboardItem item)
        {
            _ignoreNext = true;
            try
            {
                if (item.ContentType == ClipboardContentType.Image && !string.IsNullOrWhiteSpace(item.ImageRelativePath))
                {
                    var bmp = ImageStorageService.LoadFullImage(_imageStorage.GetAbsolutePath(item.ImageRelativePath));
                    if (bmp != null) Clipboard.SetImage(bmp);
                }
                else if (item.ContentType == ClipboardContentType.FileDrop && item.FilePaths.Count > 0)
                {
                    var col = new StringCollection();
                    foreach (var fp in item.FilePaths) col.Add(fp);
                    Clipboard.SetFileDropList(col);
                }
                else if (item.ContentType == ClipboardContentType.Html && !string.IsNullOrWhiteSpace(item.HtmlContent))
                {
                    var data = new DataObject();
                    data.SetData(DataFormats.Html, item.HtmlContent);
                    if (!string.IsNullOrEmpty(item.TextContent))
                        data.SetData(DataFormats.UnicodeText, item.TextContent);
                    Clipboard.SetDataObject(data, true);
                }
                else if (!string.IsNullOrEmpty(item.TextContent))
                {
                    Clipboard.SetText(item.TextContent, TextDataFormat.UnicodeText);
                }
            }
            finally
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    Thread.Sleep(250);
                    _ignoreNext = false;
                });
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_usingVistaListener && msg == Win32Methods.WM_CLIPBOARDUPDATE)
            {
                CaptureClipboard();
                handled = true;
            }
            else if (!_usingVistaListener && msg == Win32Methods.WM_DRAWCLIPBOARD)
            {
                CaptureClipboard();
                if (_nextClipboardViewer != IntPtr.Zero)
                    Win32Methods.SendMessage(_nextClipboardViewer, msg, wParam, lParam);
                handled = true;
            }
            else if (!_usingVistaListener && msg == Win32Methods.WM_CHANGECBCHAIN)
            {
                if (wParam == _nextClipboardViewer)
                    _nextClipboardViewer = lParam;
                else if (_nextClipboardViewer != IntPtr.Zero)
                    Win32Methods.SendMessage(_nextClipboardViewer, msg, wParam, lParam);
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void CaptureClipboard()
        {
            var settings = _getSettings();
            if (settings.MonitoringPaused || _ignoreNext) return;

            Win32Methods.GetForegroundProcessInfo(out string procName, out string appTitle);
            if (!string.IsNullOrWhiteSpace(procName) &&
                settings.ExcludedProcesses.Any(x => procName.Equals(x, StringComparison.OrdinalIgnoreCase)))
                return;

            ClipboardItem item = null;
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    item = ExtractItem(settings, procName, appTitle);
                    break;
                }
                catch
                {
                    Thread.Sleep(40);
                }
            }

            if (item == null) return;
            if (item.ContentHash == _lastHash && (DateTime.UtcNow - _lastCaptureUtc).TotalMilliseconds < 400)
                return;

            _lastHash = item.ContentHash;
            _lastCaptureUtc = DateTime.UtcNow;
            item.Id = _db.InsertOrTouch(item);
            ItemCaptured?.Invoke(item);
        }

        private ClipboardItem ExtractItem(AppSettings settings, string procName, string appTitle)
        {
            var now = DateTime.UtcNow;

            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList().Cast<string>().ToList();
                if (files.Count == 0) return null;
                var json = Json.Serialize(files);
                long size = files.Sum(f => File.Exists(f) ? new FileInfo(f).Length : 0);
                return new ClipboardItem
                {
                    ContentType = ClipboardContentType.FileDrop,
                    Title = files.Count == 1 ? Path.GetFileName(files[0]) : files.Count + " فایل کپی‌شده",
                    TextContent = string.Join(Environment.NewLine, files),
                    FilePathsJson = json,
                    ByteSize = size,
                    ContentHash = ComputeSha256("FILE:" + json),
                    SourceAppName = appTitle,
                    SourceProcessName = procName,
                    CreatedAt = now,
                    UpdatedAt = now
                };
            }

            if (settings.SaveImages && Clipboard.ContainsImage())
            {
                var bmp = Clipboard.GetImage();
                if (bmp != null)
                {
                    _imageStorage.SaveBitmap(bmp, out string rel, out int w, out int h, out long bytes, out string imgHash);
                    return new ClipboardItem
                    {
                        ContentType = ClipboardContentType.Image,
                        Title = string.Format("تصویر {0}x{1}", w, h),
                        ImageRelativePath = rel,
                        ImageWidth = w,
                        ImageHeight = h,
                        ByteSize = bytes,
                        ContentHash = "IMG:" + imgHash,
                        SourceAppName = appTitle,
                        SourceProcessName = procName,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                }
            }

            if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
            {
                var text = Clipboard.GetText(TextDataFormat.UnicodeText);
                if (string.IsNullOrWhiteSpace(text)) return null;
                if (settings.FilterSensitiveData && SensitiveDataFilter.IsLikelySensitive(text)) return null;

                string html = Clipboard.ContainsText(TextDataFormat.Html) ? Clipboard.GetText(TextDataFormat.Html) : null;
                var type = ClassifyText(text, html != null);
                var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var title = lines.Length > 0 ? lines[0] : text;
                if (title.Length > 100) title = title.Substring(0, 100);

                return new ClipboardItem
                {
                    ContentType = type,
                    Title = title,
                    TextContent = text,
                    HtmlContent = html,
                    ByteSize = Encoding.UTF8.GetByteCount(text),
                    ContentHash = ComputeSha256("TXT:" + text),
                    SourceAppName = appTitle,
                    SourceProcessName = procName,
                    CreatedAt = now,
                    UpdatedAt = now
                };
            }

            return null;
        }

        private static ClipboardContentType ClassifyText(string text, bool hasHtml)
        {
            var trimmed = text.Trim();
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out Uri uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                return ClipboardContentType.Link;

            var codeSignals = new[] { "namespace ", "public class ", "const ", "function ", "import ", "SELECT ", "=>", "return " };
            if (codeSignals.Count(s => trimmed.IndexOf(s, StringComparison.Ordinal) >= 0) >= 2 ||
                (trimmed.Contains("{") && trimmed.Contains("}") && trimmed.Contains(";")))
                return ClipboardContentType.Code;

            if (hasHtml && trimmed.Contains("<") && trimmed.Contains(">"))
                return ClipboardContentType.Html;

            return ClipboardContentType.Text;
        }

        public static string ComputeSha256(string input)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
                return BitConverter.ToString(bytes).Replace("-", "");
            }
        }

        public void Dispose()
        {
            if (_hwndSource != null)
            {
                if (_usingVistaListener)
                    Win32Methods.RemoveClipboardFormatListener(_hwndSource.Handle);
                else
                    Win32Methods.ChangeClipboardChain(_hwndSource.Handle, _nextClipboardViewer);

                _hwndSource.RemoveHook(WndProc);
                _hwndSource.Dispose();
                _hwndSource = null;
            }
        }
    }

    public sealed class GlobalHotkeyService : IDisposable
    {
        private const int HotkeyId = 0x9001;
        private HwndSource _hwndSource;
        private bool _registered;

        public event Action HotkeyPressed;

        public bool Register(uint modifiers, uint virtualKey)
        {
            if (_hwndSource == null)
            {
                var p = new HwndSourceParameters("ClipboardManagerHotkeySink") { Width = 0, Height = 0, WindowStyle = 0 };
                _hwndSource = new HwndSource(p);
                _hwndSource.AddHook(WndProc);
            }
            Unregister();
            _registered = Win32Methods.RegisterHotKey(_hwndSource.Handle, HotkeyId, modifiers, virtualKey);
            return _registered;
        }

        public void Unregister()
        {
            if (_registered && _hwndSource != null)
            {
                Win32Methods.UnregisterHotKey(_hwndSource.Handle, HotkeyId);
                _registered = false;
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Win32Methods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                HotkeyPressed?.Invoke();
                handled = true;
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            Unregister();
            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource.Dispose();
                _hwndSource = null;
            }
        }
    }

    public static class StartupService
    {
        public static void SetStartWithWindows(bool enabled)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (enabled)
                    {
                        var exe = Assembly.GetExecutingAssembly().Location;
                        key.SetValue("ClipboardManager", "\"" + exe + "\" --minimized");
                    }
                    else
                    {
                        key.DeleteValue("ClipboardManager", false);
                    }
                }
            }
            catch { }
        }
    }

    public sealed class TrayIconService : IDisposable
    {
        private readonly NotifyIcon _icon;
        private readonly ToolStripMenuItem _pauseItem;

        public event Action OpenMainRequested;
        public event Action OpenQuickAccessRequested;
        public event Action TogglePauseRequested;
        public event Action ExitRequested;

        public TrayIconService(bool isPaused)
        {
            var menu = new ContextMenuStrip();
            var mMain = new ToolStripMenuItem("باز کردن پنجره اصلی");
            mMain.Click += (s, e) => OpenMainRequested?.Invoke();

            var mQuick = new ToolStripMenuItem("دسترسی سریع (Ctrl+Shift+V)");
            mQuick.Click += (s, e) => OpenQuickAccessRequested?.Invoke();

            _pauseItem = new ToolStripMenuItem(isPaused ? "ادامه نظارت بر کلیپ‌بورد" : "توقف موقت نظارت");
            _pauseItem.Click += (s, e) => TogglePauseRequested?.Invoke();

            var mExit = new ToolStripMenuItem("خروج کامل");
            mExit.Click += (s, e) => ExitRequested?.Invoke();

            menu.Items.Add(mMain);
            menu.Items.Add(mQuick);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_pauseItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(mExit);

            _icon = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Visible = true,
                Text = "CLIPBOARD MANAGER",
                ContextMenuStrip = menu
            };
            _icon.DoubleClick += (s, e) => OpenMainRequested?.Invoke();
        }

        public void UpdatePausedState(bool isPaused)
        {
            _pauseItem.Text = isPaused ? "ادامه نظارت بر کلیپ‌بورد" : "توقف موقت نظارت";
        }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.Dispose();
        }
    }

    public sealed class JsonBackupService
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private readonly SqliteDatabase _db;

        public JsonBackupService(SqliteDatabase db) { _db = db; }

        public void ExportJson(string path)
        {
            var payload = new
            {
                ExportedAtUtc = DateTime.UtcNow.ToString("O"),
                Folders = _db.GetFolders(),
                Items = _db.QueryItems(NavigationSection.History, null, null, null, SortMode.Newest, false, 1000000)
            };
            File.WriteAllText(path, Json.Serialize(payload), Encoding.UTF8);
        }

        public int ImportJson(string path)
        {
            var text = File.ReadAllText(path, Encoding.UTF8);
            var doc = Json.Deserialize<BackupDto>(text);
            if (doc == null || doc.Items == null) return 0;
            int count = 0;
            foreach (var item in doc.Items)
            {
                item.FolderId = null;
                _db.InsertOrTouch(item);
                count++;
            }
            return count;
        }

        private sealed class BackupDto
        {
            public List<ClipboardItem> Items { get; set; }
        }
    }
}
