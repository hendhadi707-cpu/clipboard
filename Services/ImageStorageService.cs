using System.IO;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;

namespace ClipboardManager.Services;

public sealed class ImageStorageService
{
    private readonly string _imagesRoot;

    public ImageStorageService(string dataDirectory)
    {
        _imagesRoot = Path.Combine(dataDirectory, "Images");
        Directory.CreateDirectory(_imagesRoot);
    }

    public string GetAbsolutePath(string relativePath) => Path.Combine(_imagesRoot, relativePath);

    public (string RelativePath, int Width, int Height, long ByteSize, string Sha256Hash) SaveBitmap(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        using var ms = new MemoryStream();
        encoder.Save(ms);
        var bytes = ms.ToArray();

        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var monthFolder = DateTime.Now.ToString("yyyy-MM");
        var folderPath = Path.Combine(_imagesRoot, monthFolder);
        Directory.CreateDirectory(folderPath);

        var fileName = $"{hash[..16]}_{Guid.NewGuid():N}.png";
        var relativePath = Path.Combine(monthFolder, fileName);
        var absolutePath = Path.Combine(_imagesRoot, relativePath);

        File.WriteAllBytes(absolutePath, bytes);
        return (relativePath, bitmap.PixelWidth, bitmap.PixelHeight, bytes.LongLength, hash);
    }

    public static BitmapImage? LoadThumbnail(string absolutePath, int decodePixelWidth = 320)
    {
        if (!File.Exists(absolutePath)) return null;
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.DecodePixelWidth = decodePixelWidth;
        img.UriSource = new Uri(absolutePath, UriKind.Absolute);
        img.EndInit();
        img.Freeze();
        return img;
    }

    public static BitmapImage? LoadFullImage(string absolutePath)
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
            try
            {
                if (File.Exists(abs)) File.Delete(abs);
            }
            catch
            {
                // Best-effort cleanup
            }
        }
    }
}
