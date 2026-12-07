namespace ClipboardManager.Models;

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
