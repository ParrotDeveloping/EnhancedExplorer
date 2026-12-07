namespace EnhancedExplorer.Core;

/// <summary>
/// Installs the files of a (converted) OpenIV package into the mods folder: the target archive is
/// copied to mods\ once, missing folders inside it are created, and each file is added there.
/// Loose files go to mods\&lt;path&gt;. The original game files are never touched.
/// </summary>
public static class ModInstaller
{
    public sealed record Result(int Installed, List<string> Errors);

    public static Result Install(GameSession session, ArchiveEditor editor, IReadOnlyList<OivTarget> targets, Action<string>? status = null)
    {
        var game = session.GameFolder;
        if (!ModsFolder.IsLoaderInstalled(game))
            throw new EditException("Önce ASI Yöneticisi'nden mods yükleyicisini kurun (ASI yükleyici + RageOpenV.asi). Kurulum mods klasörüne yapılır.");
        if (ArchiveEditor.IsGameRunning())
            throw new EditException("Oyun açıkken kurulum yapılamaz. Önce oyunu kapatın.");

        int installed = 0;
        var errors = new List<string>();
        var staging = Path.Combine(Path.GetTempPath(), "EnhancedExplorer", "kurulum", Guid.NewGuid().ToString("N"));

        try
        {
            // loose files
            foreach (var t in targets.Where(t => t.ArchivePath == null))
            {
                try
                {
                    var dest = Path.Combine(ModsFolder.Root(game), t.InnerPath);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    File.Copy(t.SourceFile, dest, true);
                    installed++;
                    status?.Invoke("Kopyalandı: " + t.InnerPath);
                }
                catch (Exception ex) { errors.Add($"{t.Describe()}: {ex.Message}"); }
            }

            // archive files, one batch per target folder (each batch is one verified write)
            foreach (var group in targets.Where(t => t.ArchivePath != null)
                         .GroupBy(t => (t.ArchivePath + "\\" + Path.GetDirectoryName(t.InnerPath)).TrimEnd('\\'), StringComparer.OrdinalIgnoreCase))
            {
                var first = group.First();
                try
                {
                    var top = TopArchive(first.ArchivePath!);
                    var original = Path.Combine(game, top);
                    if (!File.Exists(original)) throw new EditException($"oyunda {top} yok");
                    ModsFolder.EnsureCopy(game, original, status);

                    var dir = EnsureFolder(session, editor, ModsFolder.FolderName + "\\" + group.Key, status);

                    // files are added under their target names (a package's source names can differ)
                    var batch = Path.Combine(staging, installed.ToString());
                    Directory.CreateDirectory(batch);
                    var files = new List<string>();
                    foreach (var t in group)
                    {
                        if (!File.Exists(t.SourceFile)) { errors.Add($"{t.Describe()}: pakette dosya yok ({Path.GetFileName(t.SourceFile)})"); continue; }
                        var staged = Path.Combine(batch, Path.GetFileName(t.InnerPath));
                        File.Copy(t.SourceFile, staged, true);
                        files.Add(staged);
                    }
                    if (files.Count == 0) continue;
                    status?.Invoke($"Kuruluyor: {group.Key} ({files.Count} dosya)");
                    installed += editor.Import(dir, files, status, allowLayoutChange: true);
                }
                catch (Exception ex) { errors.Add($"{group.Key}: {ex.Message}"); }
            }
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
        }
        return new Result(installed, errors);
    }

    /// <summary>"update\update.rpf\x64\a.rpf" → "update\update.rpf" (the archive file on disk).</summary>
    private static string TopArchive(string archivePath)
    {
        var parts = archivePath.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        int i = Array.FindIndex(parts, p => p.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase));
        if (i < 0) throw new EditException("arşiv yolu anlaşılamadı: " + archivePath);
        return string.Join("\\", parts.Take(i + 1));
    }

    /// <summary>Resolves a folder inside a mods archive, creating missing folders on the way.</summary>
    private static BrowserItem EnsureFolder(GameSession session, ArchiveEditor editor, string displayPath, Action<string>? status)
    {
        var existing = session.Resolve(displayPath);
        if (existing != null) return existing;
        var parts = displayPath.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        BrowserItem? current = null;
        string path = "";
        foreach (var part in parts)
        {
            var next = path.Length == 0 ? part : path + "\\" + part;
            var item = session.Resolve(next);
            if (item == null)
            {
                if (current == null || current.Kind is not (ItemKind.Archive or ItemKind.ArchiveDirectory))
                    throw new EditException("klasör bulunamadı: " + next);
                status?.Invoke("Klasör oluşturuluyor: " + part);
                editor.CreateFolder(current, part, status, allowLayoutChange: true);
                item = session.Resolve(next) ?? throw new EditException("klasör oluşturulamadı: " + next);
            }
            current = item;
            path = next;
        }
        return current!;
    }
}
