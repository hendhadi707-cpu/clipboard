using System.IO;
using System.Text.Json;
using ClipboardManager.Models;

namespace ClipboardManager.Data;

public sealed class SettingsService
{
    private static readonly string BootstrapConfigPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ClipboardManager",
        "settings.json");

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(BootstrapConfigPath))
            {
                var json = File.ReadAllText(BootstrapConfigPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch
        {
            // Fall back to defaults on corrupt config
        }
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        var dir = Path.GetDirectoryName(BootstrapConfigPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(BootstrapConfigPath, json);
    }
}
