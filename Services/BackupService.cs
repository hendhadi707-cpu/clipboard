using System.IO;
using System.IO.Compression;
using System.Text.Json;
using ClipboardManager.Data;
using ClipboardManager.Models;

namespace ClipboardManager.Services;

public sealed class BackupService
{
    private readonly ClipboardRepository _clipboardRepo;
    private readonly FolderRepository _folderRepo;
    private readonly ImageStorageService _imageStorage;

    public BackupService(
        ClipboardRepository clipboardRepo,
        FolderRepository folderRepo,
        ImageStorageService imageStorage)
    {
        _clipboardRepo = clipboardRepo;
        _folderRepo = folderRepo;
        _imageStorage = imageStorage;
    }

    public async Task ExportBackupZipAsync(string destinationZipPath)
    {
        var items = await _clipboardRepo.ExportAllAsync();
        var folders = await _folderRepo.GetAllAsync();

        var tempDir = Path.Combine(Path.GetTempPath(), $"cbm_export_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var payload = new BackupPayload
            {
                ExportedAtUtc = DateTime.UtcNow,
                Folders = folders,
                Items = items
            };

            var jsonPath = Path.Combine(tempDir, "backup.json");
            await File.WriteAllTextAsync(jsonPath, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));

            var imagesOut = Path.Combine(tempDir, "Images");
            Directory.CreateDirectory(imagesOut);

            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.ImageRelativePath)) continue;
                var src = _imageStorage.GetAbsolutePath(item.ImageRelativePath);
                if (!File.Exists(src)) continue;

                var dest = Path.Combine(imagesOut, item.ImageRelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(src, dest, overwrite: true);
            }

            if (File.Exists(destinationZipPath))
                File.Delete(destinationZipPath);

            ZipFile.CreateFromDirectory(tempDir, destinationZipPath, CompressionLevel.Optimal, false);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    public async Task<int> ImportBackupZipAsync(string sourceZipPath)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cbm_import_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            ZipFile.ExtractToDirectory(sourceZipPath, tempDir);
            var jsonPath = Path.Combine(tempDir, "backup.json");
            if (!File.Exists(jsonPath)) return 0;

            var json = await File.ReadAllTextAsync(jsonPath);
            var payload = JsonSerializer.Deserialize<BackupPayload>(json);
            if (payload == null) return 0;

            var folderMap = new Dictionary<long, long>();
            var existingFolders = await _folderRepo.GetAllAsync();

            foreach (var f in payload.Folders)
            {
                var match = existingFolders.FirstOrDefault(x => x.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    folderMap[f.Id] = match.Id;
                }
                else
                {
                    var newId = await _folderRepo.CreateAsync(f.Name, f.ColorHex);
                    folderMap[f.Id] = newId;
                }
            }

            int imported = 0;
            foreach (var item in payload.Items)
            {
                if (!string.IsNullOrWhiteSpace(item.ImageRelativePath))
                {
                    var srcImg = Path.Combine(tempDir, "Images", item.ImageRelativePath);
                    var destImg = _imageStorage.GetAbsolutePath(item.ImageRelativePath);
                    if (File.Exists(srcImg) && !File.Exists(destImg))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(destImg)!);
                        File.Copy(srcImg, destImg);
                    }
                }

                if (item.FolderId.HasValue && folderMap.TryGetValue(item.FolderId.Value, out var mappedFolderId))
                {
                    item.FolderId = mappedFolderId;
                }
                else
                {
                    item.FolderId = null;
                }

                var (_, wasDup) = await _clipboardRepo.InsertOrTouchAsync(item);
                if (!wasDup) imported++;
            }

            return imported;
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    private sealed class BackupPayload
    {
        public DateTime ExportedAtUtc { get; set; }
        public List<ClipboardFolder> Folders { get; set; } = new();
        public List<ClipboardItem> Items { get; set; } = new();
    }
}
