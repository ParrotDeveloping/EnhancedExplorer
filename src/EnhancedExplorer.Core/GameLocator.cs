using Microsoft.Win32;

namespace EnhancedExplorer.Core;

/// <summary>Finds a GTA V Enhanced install on this PC.</summary>
public static class GameLocator
{
    public const string EnhancedExeName = "GTA5_Enhanced.exe";

    public static bool IsEnhancedFolder(string? folder) =>
        !string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, EnhancedExeName));

    /// <summary>Returns the first candidate folder that contains GTA5_Enhanced.exe, or null.</summary>
    public static string? FindGameFolder() => FindCandidates().FirstOrDefault(IsEnhancedFolder);

    public static IEnumerable<string> FindCandidates()
    {
        // Rockstar writes the install folder for every store (Epic / Steam / Rockstar Launcher) here.
        foreach (var baseKey in new[] { @"SOFTWARE\WOW6432Node\Rockstar Games\GTAV Enhanced", @"SOFTWARE\Rockstar Games\GTAV Enhanced" })
        {
            using var key = Registry.LocalMachine.OpenSubKey(baseKey);
            if (key == null) continue;
            foreach (var valueName in new[] { "InstallFolderEpic", "InstallFolderSteam", "InstallFolder" })
            {
                if (key.GetValue(valueName) is string s && s.Length > 0)
                    yield return s.TrimEnd('\\');
            }
        }

        foreach (var lib in SteamLibraries())
        {
            yield return Path.Combine(lib, "steamapps", "common", "Grand Theft Auto V Enhanced");
        }

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
        {
            yield return Path.Combine(drive.RootDirectory.FullName, "Program Files", "Rockstar Games", "Grand Theft Auto V Enhanced");
            yield return Path.Combine(drive.RootDirectory.FullName, "Program Files", "Epic Games", "GTAVEnhanced");
        }
    }

    private static IEnumerable<string> SteamLibraries()
    {
        var steamRoot = @"C:\Program Files (x86)\Steam";
        var vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        var result = new List<string> { steamRoot };
        try
        {
            if (File.Exists(vdf))
            {
                foreach (var line in File.ReadLines(vdf))
                {
                    var parts = line.Split('"', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                    .Where(p => p.Length > 0).ToArray();
                    if (parts.Length >= 2 && parts[0] == "path")
                        result.Add(parts[1].Replace(@"\\", @"\"));
                }
            }
        }
        catch (IOException) { }
        return result.Distinct(StringComparer.OrdinalIgnoreCase);
    }
}
