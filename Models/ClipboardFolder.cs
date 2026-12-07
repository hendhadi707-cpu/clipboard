namespace ClipboardManager.Models;

public sealed class ClipboardFolder
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#0078D4";
    public int SortOrder { get; set; }
    public int ItemCount { get; set; }
    public DateTime CreatedAt { get; set; }
}
