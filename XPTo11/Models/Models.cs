using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace ClipboardManager.Models
{
    public enum ClipboardContentType
    {
        Text = 0,
        Html = 1,
        Link = 2,
        Code = 3,
        Image = 4,
        FileDrop = 5
    }

    public enum SortMode
    {
        Newest = 0,
        Oldest = 1,
        MostUsed = 2,
        ContentType = 3
    }

    public enum NavigationSection
    {
        Dashboard = 0,
        History = 1,
        ImageGallery = 2,
        Favorites = 3,
        Pinned = 4,
        Folders = 5,
        Trash = 6,
        Settings = 7
    }

    public sealed class ClipboardItem
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public long Id { get; set; }
        public ClipboardContentType ContentType { get; set; }
        public string Title { get; set; } = string.Empty;
        public string TextContent { get; set; }
        public string HtmlContent { get; set; }
        public string ImageRelativePath { get; set; }
        public int? ImageWidth { get; set; }
        public int? ImageHeight { get; set; }
        public long ByteSize { get; set; }
        public string FilePathsJson { get; set; }
        public string ContentHash { get; set; } = string.Empty;
        public string SourceAppName { get; set; } = string.Empty;
        public string SourceProcessName { get; set; } = string.Empty;
        public long? FolderId { get; set; }
        public bool IsPinned { get; set; }
        public bool IsFavorite { get; set; }
        public bool NeverDelete { get; set; }
        public int UseCount { get; set; }
        public DateTime? LastUsedAt { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }
        public DateTime? DeletedAt { get; set; }

        public IList<string> FilePaths
        {
            get
            {
                if (string.IsNullOrWhiteSpace(FilePathsJson)) return new List<string>();
                try
                {
                    return Json.Deserialize<List<string>>(FilePathsJson) ?? new List<string>();
                }
                catch
                {
                    return new List<string>();
                }
            }
        }

        public string PreviewText
        {
            get
            {
                if (ContentType == ClipboardContentType.Image)
                    return string.Format("{0}x{1} · {2}", ImageWidth ?? 0, ImageHeight ?? 0, FormatSize(ByteSize));
                if (ContentType == ClipboardContentType.FileDrop)
                {
                    var files = FilePaths;
                    return files.Count == 0 ? Title : string.Join(Environment.NewLine, files.Take(5));
                }
                var raw = (TextContent ?? Title ?? string.Empty).Trim();
                return raw.Length > 280 ? raw.Substring(0, 280) + "..." : raw;
            }
        }

        public string ContentTypeLabelFa
        {
            get
            {
                switch (ContentType)
                {
                    case ClipboardContentType.Html: return "HTML";
                    case ClipboardContentType.Link: return "لینک";
                    case ClipboardContentType.Code: return "کد";
                    case ClipboardContentType.Image: return "تصویر";
                    case ClipboardContentType.FileDrop: return "فایل";
                    default: return "متن";
                }
            }
        }

        public string FormattedSize => FormatSize(ByteSize);

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("F1") + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("F2") + " MB";
        }
    }

    public sealed class ClipboardFolder
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string ColorHex { get; set; } = "#0078D4";
        public int SortOrder { get; set; }
        public int ItemCount { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public sealed class AppSettings
    {
        public string ThemeMode { get; set; } = "Dark";
        public bool IsRtl { get; set; } = true;
        public bool StartWithWindows { get; set; } = true;
        public bool MonitoringPaused { get; set; } = false;
        public bool SaveImages { get; set; } = true;
        public bool FilterSensitiveData { get; set; } = true;
        public uint HotkeyModifiers { get; set; } = 0x0002 | 0x0004;
        public uint HotkeyVirtualKey { get; set; } = 0x56;
        public int QuickAccessItemCount { get; set; } = 25;
        public bool QuickAccessAutoClose { get; set; } = true;
        public bool QuickAccessAlwaysOnTop { get; set; } = true;
        public int MaxRecordCount { get; set; } = 50000;
        public int AutoDeleteDays { get; set; } = 0;
        public int TrashRetentionDays { get; set; } = 30;
        public string DataDirectory { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClipboardManager");
        public List<string> ExcludedProcesses { get; set; } = new List<string>
        {
            "KeePass", "KeePassXC", "Bitwarden", "1Password"
        };
    }

    public sealed class DashboardStats
    {
        public int TotalItems { get; set; }
        public int TextCount { get; set; }
        public int ImageCount { get; set; }
        public int PinnedCount { get; set; }
        public int TrashCount { get; set; }
    }
}
