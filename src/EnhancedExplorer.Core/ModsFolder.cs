namespace EnhancedExplorer.Core;

/// <summary>
/// OpenIV-style "mods" folder. The original game archives are never touched: an archive is copied
/// to &lt;game&gt;\mods\&lt;same relative path&gt; and edited there. At runtime the mods loader
/// (Ultimate ASI Loader as xinput1_4.dll + official RageOpenV.asi v1.0) makes the game read the copy
/// instead of the original and skips the rpf.cache check, so the copy's own table is used and layout
/// changes are fine. Verified in game 2026-11-29 (size-changed handling.meta loaded from mods\).
/// </summary>
public static class ModsFolder
{
    public const string FolderName = "mods";
    public static readonly string[] LoaderFiles = ["xinput1_4.dll", "RageOpenV.asi"];

    public static string Root(string gameFolder) => Path.Combine(gameFolder, FolderName);

    public static bool IsInMods(string gameFolder, string path)
    {
        var root = Path.GetFullPath(Root(gameFolder)).TrimEnd('\\') + "\\";
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when the loader files are next to the game executable.</summary>
    public static bool IsLoaderInstalled(string gameFolder) =>
        LoaderFiles.All(f => File.Exists(Path.Combine(gameFolder, f)));

    /// <summary>The program's own loader\ folder (next to the exe). Loader files are not shipped; they are downloaded here.</summary>
    public static string BundledLoaderDir => Path.Combine(AppContext.BaseDirectory, "loader");

    /// <summary>Fallback download folder when the program folder is not writable.</summary>
    public static string UserLoaderDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EnhancedExplorer", "loader");

    /// <summary>RageOpenV's default config (console and logging off), written when the game folder has none.</summary>
    public const string DefaultRageOpenVIni = """
        [config]
        console=false
        [log]
        info=false
        mods=false
        rpf=false
        device=false

        """;

    /// <summary>Local path of a loader file (program loader\ first, then %LOCALAPPDATA%), or null if not downloaded yet.</summary>
    public static string? FindLoaderFile(string fileName, string? sourceDir = null)
    {
        var dirs = sourceDir != null ? new[] { sourceDir } : new[] { BundledLoaderDir, UserLoaderDir };
        return dirs.Select(d => Path.Combine(d, fileName)).FirstOrDefault(File.Exists);
    }

    /// <summary>Loader files that are not available locally yet (they must be downloaded first).</summary>
    public static IReadOnlyList<string> MissingLoaderFiles(IEnumerable<string>? files = null) =>
        (files ?? LoaderFiles).Where(f => FindLoaderFile(f) == null).ToList();

    /// <summary>Where downloaded loader files go: the program's loader\ folder if writable, else %LOCALAPPDATA%.</summary>
    public static string WritableLoaderDir()
    {
        foreach (var dir in new[] { BundledLoaderDir, UserLoaderDir })
        {
            try
            {
                Directory.CreateDirectory(dir);
                var probe = Path.Combine(dir, ".write-test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return dir;
            }
            catch (Exception) { /* try the next one */ }
        }
        throw new EditException("Yükleyici dosyaları için yazılabilir klasör yok.");
    }

    /// <summary>Copies the loader files (and a default RageOpenV.ini if none exists) next to the game exe.</summary>
    public static void InstallLoader(string gameFolder, string? sourceDir = null)
    {
        var sources = LoaderFiles.Select(f => (f, src: FindLoaderFile(f, sourceDir))).ToList();
        var missing = sources.Where(x => x.src == null).Select(x => x.f).ToList();
        if (missing.Count > 0) throw new EditException("Yükleyici dosyası bulunamadı: " + string.Join(", ", missing) + " (önce indirilmeli)");
        foreach (var (f, src) in sources) File.Copy(src!, Path.Combine(gameFolder, f), true);
        WriteDefaultIni(gameFolder, sourceDir);
        Directory.CreateDirectory(Root(gameFolder));
    }

    /// <summary>Installs one loader file (e.g. only the ASI loader).</summary>
    public static void InstallFile(string gameFolder, string fileName, string? sourceDir = null)
    {
        var src = FindLoaderFile(fileName, sourceDir)
            ?? throw new EditException("Yükleyici dosyası bulunamadı: " + fileName + " (önce indirilmeli)");
        File.Copy(src, Path.Combine(gameFolder, fileName), true);
        if (fileName.Equals("RageOpenV.asi", StringComparison.OrdinalIgnoreCase))
        {
            WriteDefaultIni(gameFolder, sourceDir);
            Directory.CreateDirectory(Root(gameFolder));
        }
    }

    private static void WriteDefaultIni(string gameFolder, string? sourceDir)
    {
        var target = Path.Combine(gameFolder, "RageOpenV.ini");
        if (File.Exists(target)) return;
        var ini = FindLoaderFile("RageOpenV.ini", sourceDir);
        if (ini != null) File.Copy(ini, target);
        else File.WriteAllText(target, DefaultRageOpenVIni);
    }

    /// <summary>Removes one loader file (and RageOpenV's ini/log with the plugin).</summary>
    public static void RemoveFile(string gameFolder, string fileName)
    {
        var names = fileName.Equals("RageOpenV.asi", StringComparison.OrdinalIgnoreCase)
            ? new[] { fileName, "RageOpenV.ini", "RageOpenV.log" } : new[] { fileName };
        foreach (var n in names)
        {
            var p = Path.Combine(gameFolder, n);
            if (File.Exists(p)) File.Delete(p);
        }
    }

    /// <summary>Removes the loader files (the mods folder itself is kept; without the loader the game ignores it).</summary>
    public static void RemoveLoader(string gameFolder)
    {
        foreach (var f in LoaderFiles.Append("RageOpenV.ini"))
        {
            var p = Path.Combine(gameFolder, f);
            if (File.Exists(p)) File.Delete(p);
        }
    }

    /// <summary>The mods-folder path for an original game file (same relative path under mods\).</summary>
    public static string ModPathFor(string gameFolder, string originalPath)
    {
        if (IsInMods(gameFolder, originalPath)) return originalPath;
        var rel = Path.GetRelativePath(gameFolder, originalPath);
        if (rel.StartsWith("..")) throw new EditException("Dosya oyun klasörünün içinde değil: " + originalPath);
        return Path.Combine(Root(gameFolder), rel);
    }

    /// <summary>The original game file a mods copy stands in for.</summary>
    public static string OriginalPathFor(string gameFolder, string modPath) =>
        Path.Combine(gameFolder, Path.GetRelativePath(Root(gameFolder), modPath));

    /// <summary>Copies an original archive into the mods folder (once). Returns the copy's path.</summary>
    public static string EnsureCopy(string gameFolder, string originalPath, Action<string>? status = null)
    {
        var target = ModPathFor(gameFolder, originalPath);
        if (File.Exists(target)) return target;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var tmp = target + ".kopyalaniyor";
        var size = new FileInfo(originalPath).Length;
        using (var src = new FileStream(originalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
        using (var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        {
            var buf = new byte[4 << 20];
            long done = 0; int n; int lastPct = -1;
            while ((n = src.Read(buf, 0, buf.Length)) > 0)
            {
                dst.Write(buf, 0, n);
                done += n;
                int pct = (int)(done * 100 / Math.Max(1, size));
                if (pct != lastPct) { lastPct = pct; status?.Invoke($"mods klasörüne kopyalanıyor: {Path.GetFileName(originalPath)} %{pct}"); }
            }
        }
        File.Move(tmp, target);
        return target;
    }

    /// <summary>
    /// Maps a display path of an item in an original archive to the same item in its mods copy
    /// (e.g. "update\update.rpf\common\data" → "mods\update\update.rpf\common\data").
    /// </summary>
    public static string ModDisplayPathFor(string displayPath) =>
        displayPath.StartsWith(FolderName + "\\", StringComparison.OrdinalIgnoreCase) ? displayPath : FolderName + "\\" + displayPath;
}
