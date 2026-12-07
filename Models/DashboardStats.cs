namespace ClipboardManager.Models;

public sealed class DashboardStats
{
    public int TotalItems { get; set; }
    public int TextCount { get; set; }
    public int ImageCount { get; set; }
    public int LinkCount { get; set; }
    public int CodeCount { get; set; }
    public int FileCount { get; set; }
    public int PinnedCount { get; set; }
    public int FavoriteCount { get; set; }
    public int TrashCount { get; set; }
    public long TotalStorageBytes { get; set; }
}
