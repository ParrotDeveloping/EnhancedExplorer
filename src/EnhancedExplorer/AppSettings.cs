using System.Text.Json;

namespace EnhancedExplorer;

/// <summary>Per-user settings stored in %APPDATA%\EnhancedExplorer\settings.json.</summary>
internal sealed class AppSettings
{
    public string? GameFolder { get; set; }
    public string? LastExportFolder { get; set; }
    public ThemeMode Theme { get; set; } = ThemeMode.Dark;
    public bool GroupByType { get; set; } = true;

    /// <summary>Check GitHub for a newer release at startup (in the background).</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>Minimum hours between startup checks (default: once a day).</summary>
    public int UpdateCheckIntervalHours { get; set; } = 24;
    public DateTime? LastUpdateCheck { get; set; }
    /// <summary>A release the user chose to skip ("Bu sürümü atla"); startup checks stay quiet about it.</summary>
    public string? SkippedVersion { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EnhancedExplorer", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch (Exception) { /* corrupt or unreadable: start fresh */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { /* settings are a convenience; never crash over them */ }
    }
}
