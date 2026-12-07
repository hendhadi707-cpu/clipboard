using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using ClipboardManager.Data;
using ClipboardManager.Models;
using ClipboardManager.Native;

namespace ClipboardManager.Services;

public sealed class ClipboardMonitorService : IDisposable
{
    private readonly ClipboardRepository _repository;
    private readonly ImageStorageService _imageStorage;
    private readonly Func<AppSettings> _getSettings;
    private HwndSource? _hwndSource;
    private volatile bool _ignoreNextChange;
    private DateTime _lastCaptureUtc = DateTime.MinValue;
    private string _lastHash = string.Empty;

    public event Action<ClipboardItem>? ItemCaptured;

    public ClipboardMonitorService(
        ClipboardRepository repository,
        ImageStorageService imageStorage,
        Func<AppSettings> getSettings)
    {
        _repository = repository;
        _imageStorage = imageStorage;
        _getSettings = getSettings;
    }

    public void Start()
    {
        if (_hwndSource != null) return;

        var parameters = new HwndSourceParameters("ClipboardManagerListenerWindow")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _hwndSource = new HwndSource(parameters);
        _hwndSource.AddHook(WndProc);
        Win32Methods.AddClipboardFormatListener(_hwndSource.Handle);
    }

    public void RestoreToClipboard(ClipboardItem item)
    {
        _ignoreNextChange = true;
        try
        {
            switch (item.ContentType)
            {
                case ClipboardContentType.Image when !string.IsNullOrWhiteSpace(item.ImageRelativePath):
                {
                    var abs = _imageStorage.GetAbsolutePath(item.ImageRelativePath);
                    var bmp = ImageStorageService.LoadFullImage(abs);
                    if (bmp != null) Clipboard.SetImage(bmp);
                    break;
                }
                case ClipboardContentType.FileDrop when item.FilePaths.Count > 0:
                {
                    var col = new System.Collections.Specialized.StringCollection();
                    foreach (var p in item.FilePaths) col.Add(p);
                    Clipboard.SetFileDropList(col);
                    break;
                }
                case ClipboardContentType.Html when !string.IsNullOrWhiteSpace(item.HtmlContent):
                {
                    var data = new DataObject();
                    data.SetData(DataFormats.Html, item.HtmlContent);
                    if (!string.IsNullOrEmpty(item.TextContent))
                        data.SetData(DataFormats.UnicodeText, item.TextContent);
                    Clipboard.SetDataObject(data, true);
                    break;
                }
                default:
                    if (!string.IsNullOrEmpty(item.TextContent))
                        Clipboard.SetText(item.TextContent, TextDataFormat.UnicodeText);
                    break;
            }
        }
        finally
        {
            Task.Delay(250).ContinueWith(_ => _ignoreNextChange = false);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Methods.WM_CLIPBOARDUPDATE)
        {
            _ = HandleClipboardUpdateAsync();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private async Task HandleClipboardUpdateAsync()
    {
        var settings = _getSettings();
        if (settings.MonitoringPaused || _ignoreNextChange) return;

        var (procName, appTitle) = Win32Methods.GetForegroundProcessInfo();
        if (!string.IsNullOrWhiteSpace(procName) &&
            settings.ExcludedProcesses.Any(p => procName.Equals(p, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        ClipboardItem? captured = null;

        // Read clipboard on STA thread with small retry in case another app holds clipboard lock briefly
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                captured = ExtractClipboardItem(settings, procName, appTitle);
                break;
            }
            catch
            {
                await Task.Delay(50);
            }
        }

        if (captured == null) return;

        // Debounce duplicate rapid WM_CLIPBOARDUPDATE bursts
        if (captured.ContentHash == _lastHash && (DateTime.UtcNow - _lastCaptureUtc).TotalMilliseconds < 400)
            return;

        _lastHash = captured.ContentHash;
        _lastCaptureUtc = DateTime.UtcNow;

        var (id, _) = await _repository.InsertOrTouchAsync(captured);
        captured.Id = id;
        ItemCaptured?.Invoke(captured);
    }

    private ClipboardItem? ExtractClipboardItem(AppSettings settings, string procName, string appTitle)
    {
        var now = DateTime.UtcNow;

        // 1. FileDrop
        if (Clipboard.ContainsFileDropList())
        {
            var files = Clipboard.GetFileDropList().Cast<string>().ToList();
            if (files.Count == 0) return null;

            var json = JsonSerializer.Serialize(files);
            var hash = ComputeSha256("FILE:" + json);
            var title = files.Count == 1 ? Path.GetFileName(files[0]) : $"{files.Count} فایل کپی‌شده";
            long totalBytes = files.Sum(f => File.Exists(f) ? new FileInfo(f).Length : 0);

            return new ClipboardItem
            {
                ContentType = ClipboardContentType.FileDrop,
                Title = title,
                TextContent = string.Join(Environment.NewLine, files),
                FilePathsJson = json,
                ByteSize = totalBytes,
                ContentHash = hash,
                SourceAppName = appTitle,
                SourceProcessName = procName,
                CreatedAt = now,
                UpdatedAt = now
            };
        }

        // 2. Image
        if (settings.SaveImages && Clipboard.ContainsImage())
        {
            var bmp = Clipboard.GetImage();
            if (bmp != null)
            {
                var (relPath, w, h, byteSize, imgHash) = _imageStorage.SaveBitmap(bmp);
                return new ClipboardItem
                {
                    ContentType = ClipboardContentType.Image,
                    Title = $"تصویر {w}×{h}",
                    ImageRelativePath = relPath,
                    ImageWidth = w,
                    ImageHeight = h,
                    ByteSize = byteSize,
                    ContentHash = "IMG:" + imgHash,
                    SourceAppName = appTitle,
                    SourceProcessName = procName,
                    CreatedAt = now,
                    UpdatedAt = now
                };
            }
        }

        // 3. Text / HTML / Link / Code
        if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
        {
            var text = Clipboard.GetText(TextDataFormat.UnicodeText);
            if (string.IsNullOrWhiteSpace(text)) return null;

            if (settings.FilterSensitiveData && SensitiveDataFilter.IsLikelySensitive(text))
                return null;

            string? html = Clipboard.ContainsText(TextDataFormat.Html)
                ? Clipboard.GetText(TextDataFormat.Html)
                : null;

            var type = ClassifyText(text, html != null);
            var firstLine = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? text;
            var title = firstLine.Length > 100 ? firstLine[..100] : firstLine;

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

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return ClipboardContentType.Link;
        }

        if (LooksLikeCode(trimmed))
            return ClipboardContentType.Code;

        if (hasHtml && trimmed.Contains('<') && trimmed.Contains('>'))
            return ClipboardContentType.Html;

        return ClipboardContentType.Text;
    }

    private static bool LooksLikeCode(string text)
    {
        if (text.Length < 12) return false;
        var codeSignals = new[]
        {
            "namespace ", "public class ", "private ", "const ", "function ",
            "import ", "export ", "SELECT ", "CREATE TABLE", "=>", "def ", "return "
        };
        int hits = codeSignals.Count(s => text.Contains(s, StringComparison.Ordinal));
        return hits >= 2 || (text.Contains('{') && text.Contains('}') && text.Contains(';'));
    }

    public static string ComputeSha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }

    public void Dispose()
    {
        if (_hwndSource != null)
        {
            Win32Methods.RemoveClipboardFormatListener(_hwndSource.Handle);
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }
    }
}
