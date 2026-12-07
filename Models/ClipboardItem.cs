using System.Text.Json;

namespace ClipboardManager.Models;

public sealed class ClipboardItem
{
    public long Id { get; set; }
    public ClipboardContentType ContentType { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? TextContent { get; set; }
    public string? HtmlContent { get; set; }
    public string? ImageRelativePath { get; set; }
    public int? ImageWidth { get; set; }
    public int? ImageHeight { get; set; }
    public long ByteSize { get; set; }
    public string? FilePathsJson { get; set; }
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

    public IReadOnlyList<string> FilePaths
    {
        get
        {
            if (string.IsNullOrWhiteSpace(FilePathsJson))
                return Array.Empty<string>();
            try
            {
                return JsonSerializer.Deserialize<List<string>>(FilePathsJson) ?? new List<string>();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }
    }

    public string PreviewText
    {
        get
        {
            if (ContentType == ClipboardContentType.Image)
                return $"{ImageWidth ?? 0}×{ImageHeight ?? 0} · {FormatSize(ByteSize)}";
            if (ContentType == ClipboardContentType.FileDrop)
            {
                var files = FilePaths;
                return files.Count == 0 ? Title : string.Join(Environment.NewLine, files.Take(5));
            }
            var raw = (TextContent ?? Title).Trim();
            return raw.Length > 280 ? raw[..280] + "…" : raw;
        }
    }

    public string ContentTypeLabelFa => ContentType switch
    {
        ClipboardContentType.Text => "متن",
        ClipboardContentType.Html => "HTML",
        ClipboardContentType.Link => "لینک",
        ClipboardContentType.Code => "کد",
        ClipboardContentType.Image => "تصویر",
        ClipboardContentType.FileDrop => "فایل",
        _ => "متن"
    };

    public string FormattedSize => FormatSize(ByteSize);

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }
}
