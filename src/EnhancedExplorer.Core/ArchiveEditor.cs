using System.Diagnostics;
using System.Text;
using System.Xml;
using CodeWalker.GameFiles;
using CodeWalker.Utils;

namespace EnhancedExplorer.Core;

public class EditException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Thrown when an operation can only be done by restructuring the archive and the caller did not allow that.</summary>
public sealed class LayoutChangeRequiredException(string message) : EditException(message);

/// <summary>
/// Writes changes into game archives, safely:
///  1. refuses while the game is running,
///  2. backs up the original archive before the first change (see <see cref="BackupManager"/>),
///  3. keeps the archive's original NG encryption (no "OPEN" archives that need a mod loader),
///  4. re-reads the archive from disk after every change and restores the backup if it can't be read.
/// </summary>
public sealed class ArchiveEditor
{
    private readonly GameSession _session;
    public BackupManager Backups { get; }

    public ArchiveEditor(GameSession session)
    {
        _session = session;
        Backups = new BackupManager(session.GameFolder);
    }

    public static bool IsGameRunning() =>
        Process.GetProcessesByName("GTA5_Enhanced").Length > 0 || Process.GetProcessesByName("GTA5_Enhanced_BE").Length > 0;

    /// <summary>True if this item is inside an archive (files can be added to it / it can be changed).</summary>
    public static bool IsEditable(BrowserItem item) =>
        item.Kind is ItemKind.ArchiveFile or ItemKind.ArchiveDirectory || (item.Kind == ItemKind.Archive);

    // ------------------------------------------------------------------ operations

    private const string LayoutWarning =
        "Bu işlem arşivin düzenini değiştirir (arşiv büyür, içerik tablosu yeniden yazılır). " +
        "Bu yöntemle düzenlenen update.rpf ile GTA V Enhanced açılışta çökmüştü.";

    /// <summary>Adds files and folders from disk into an archive folder (restructures the archive).</summary>
    public int Import(BrowserItem destination, IEnumerable<string> paths, Action<string>? status = null, bool allowLayoutChange = false)
    {
        var dir = GetDirectory(destination);
        RequireLayoutPermission(allowLayoutChange || IsModsArchive(dir.File), "Dosya eklemek");
        int count = 0;
        Run(dir.File, status, () =>
        {
            foreach (var path in paths) count += ImportPath(dir, path, status);
        });
        return count;
    }

    /// <summary>
    /// Replaces an existing archive file's content. Written in place when it fits the file's slot
    /// (archive layout kept); otherwise only when <paramref name="allowLayoutChange"/> is true.
    /// </summary>
    public WriteSafety ReplaceFile(BrowserItem file, byte[] data, Action<string>? status = null, bool allowLayoutChange = false, bool exactSize = false)
    {
        var entry = file.Entry ?? throw new EditException("Bu öğe bir arşiv dosyası değil.");
        allowLayoutChange |= IsModsArchive(entry.File);
        var plan = InPlaceWriter.Plan(entry, data, exactSize);
        if (plan != null && plan.Safety == WriteSafety.EntryPatched && !allowLayoutChange)
            throw new LayoutChangeRequiredException(
                "Yeni içerik dosyanın yerine sığıyor ama boyutu orijinalden farklı; arşivin içerik tablosundaki boyut girdisi değişmek zorunda.\n\n" +
                "Bu yöntemle düzenlenen update.rpf ile oyun hikaye modu yüklenirken çöktü (oyun dosya boyutlarını kendi önbelleğinden, rpf.cache'ten alıyor gibi görünüyor).");
        if (plan != null)
        {
            Run(entry.File, status, () => InPlaceWriter.Apply(plan, _session.GameFolder), inPlace: true);
            return plan.Safety;
        }

        RequireLayoutPermission(allowLayoutChange,
            $"Yeni içerik ({FileTypes.FormatSize(data.Length)}) dosyanın arşivdeki yerine sığmıyor; yazmak");
        var dir = entry.Parent ?? throw new EditException("Dosyanın klasörü bulunamadı.");
        Run(dir.File, status, () => RpfFile.CreateFile(dir, entry.Name, data));
        return WriteSafety.LayoutChanged;
    }

    /// <summary>Plans a replacement without writing anything (to tell the user what kind of write it will be).</summary>
    public static WriteSafety PreviewReplace(BrowserItem file, byte[] data)
    {
        var entry = file.Entry ?? throw new EditException("Bu öğe bir arşiv dosyası değil.");
        return InPlaceWriter.Plan(entry, data)?.Safety ?? WriteSafety.LayoutChanged;
    }

    public void Delete(IReadOnlyList<BrowserItem> items, Action<string>? status = null, bool allowLayoutChange = false)
    {
        var entries = items.Select(EntryOf).ToList();
        if (entries.Count == 0) return;
        var archive = entries[0].File;
        RequireLayoutPermission(allowLayoutChange || IsModsArchive(archive), "Silmek");
        if (entries.Any(e => GetTopParent(e.File) != GetTopParent(archive)))
            throw new EditException("Tek seferde yalnızca aynı arşivdeki öğeler silinebilir.");
        Run(archive, status, () =>
        {
            foreach (var e in entries) RpfFile.DeleteEntry(e);
        });
    }

    public void Rename(BrowserItem item, string newName, Action<string>? status = null, bool allowLayoutChange = false)
    {
        CheckName(newName);
        var entry = EntryOf(item);
        RequireLayoutPermission(allowLayoutChange || IsModsArchive(entry.File), "Yeniden adlandırmak");
        Run(entry.File, status, () => RpfFile.RenameEntry(entry, newName));
    }

    public void CreateFolder(BrowserItem parent, string name, Action<string>? status = null, bool allowLayoutChange = false)
    {
        CheckName(name);
        var dir = GetDirectory(parent);
        RequireLayoutPermission(allowLayoutChange || IsModsArchive(dir.File), "Klasör oluşturmak");
        if (dir.Directories.Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new EditException($"\"{name}\" adında bir klasör zaten var.");
        Run(dir.File, status, () => RpfFile.CreateDirectory(dir, name));
    }

    /// <summary>
    /// True for archives inside the mods folder while the mods loader is installed: the game reads
    /// those through the loader (rpf.cache check skipped), so restructuring them is safe.
    /// </summary>
    public bool IsModsArchive(RpfFile archive) =>
        ModsFolder.IsInMods(_session.GameFolder, GetTopParent(archive).FilePath) && ModsFolder.IsLoaderInstalled(_session.GameFolder);

    /// <summary>True if the item lives in an original game archive (not a mods copy).</summary>
    public bool IsOriginalArchiveItem(BrowserItem item) =>
        RootArchivePath(item) is { } path && !ModsFolder.IsInMods(_session.GameFolder, path);

    /// <summary>Path of the top-level .rpf on disk that contains the item (or is the item), else null.</summary>
    public static string? RootArchivePath(BrowserItem item)
    {
        var file = item.Entry?.File ?? item.Directory?.File ?? item.Archive;
        if (file != null) return GetTopParent(file).FilePath;
        return item.Kind == ItemKind.Archive ? item.FileSystemPath : null;
    }

    private static void RequireLayoutPermission(bool allowed, string what)
    {
        if (!allowed) throw new LayoutChangeRequiredException($"{what} arşivin düzenini değiştirmeyi gerektiriyor.\n\n{LayoutWarning}");
    }

    /// <summary>
    /// Turns edited text back into file bytes: plain text as UTF-8, converted XML back into its binary format.
    /// </summary>
    public static byte[] TextToFileData(TextContent original, string editedText)
    {
        if (original.Format == null)
            return new UTF8Encoding(false).GetBytes(editedText);
        if (!original.CanSaveBack)
            throw new EditException("Bu biçim metin olarak düzenlenip geri kaydedilemez (yalnızca görüntüleme).");

        var doc = new XmlDocument();
        try { doc.LoadXml(editedText); }
        catch (XmlException ex) { throw new EditException($"XML hatalı (satır {ex.LineNumber}, sütun {ex.LinePosition}): {ex.Message}", ex); }

        var data = XmlMeta.GetData(doc, original.Format.Value, string.Empty);
        return data ?? throw new EditException("XML, oyun biçimine geri dönüştürülemedi (şema desteklenmiyor).");
    }

    /// <summary>
    /// Replaces one texture and returns the new resource file bytes. Prefers a pixel-only patch
    /// (keeps the resource layout, usually fits the original slot); falls back to rebuilding the .ytd.
    /// </summary>
    public static byte[] ReplaceTexture(BrowserItem ytdItem, string textureName, byte[] ddsData) =>
        ReplaceTexture(ytdItem, textureName, ddsData, out _);

    public static byte[] ReplaceTexture(BrowserItem ytdItem, string textureName, byte[] ddsData, out string? pixelPatchFailure)
    {
        var patched = TexturePatcher.Patch(ytdItem, textureName, ddsData, out pixelPatchFailure);
        if (patched != null) return patched;
        return RebuildYtdWithTexture(ytdItem, textureName, ddsData);
    }

    private static byte[] RebuildYtdWithTexture(BrowserItem ytdItem, string textureName, byte[] ddsData)
    {
        var entry = ytdItem.Entry ?? throw new EditException("Bu öğe bir arşiv dosyası değil.");
        if (ytdItem.Extension != "ytd") throw new EditException("Doku değiştirme şimdilik yalnızca .ytd dosyalarında destekleniyor.");
        var ytd = RpfFile.GetFile<YtdFile>(entry, Viewers.ReadRaw(ytdItem))
                  ?? throw new EditException("YTD okunamadı.");
        var textures = ytd.TextureDict?.Textures?.data_items?.ToList() ?? throw new EditException("YTD içinde doku listesi yok.");
        int index = textures.FindIndex(t => string.Equals(t?.Name, textureName, StringComparison.OrdinalIgnoreCase));
        if (index < 0) throw new EditException($"\"{textureName}\" dokusu bulunamadı.");

        Texture replacement;
        try { replacement = DDSIO.GetTexture(ddsData); }
        catch (Exception ex) { throw new EditException("DDS dosyası okunamadı: " + ex.Message, ex); }
        replacement.Name = textures[index].Name;
        replacement.NameHash = textures[index].NameHash;
        textures[index] = replacement;
        ytd.TextureDict!.BuildFromTextureList(textures);
        return ytd.Save();
    }

    /// <summary>
    /// Makes edited plain text exactly <paramref name="targetBytes"/> long (UTF-8), because the archive
    /// table / NG key of a file depend on its uncompressed size and the game must see them unchanged.
    /// Shorter text is padded with trailing spaces; longer XML-like text first loses leading indentation.
    /// Returns null if it cannot be made to fit.
    /// </summary>
    public static byte[]? FitTextToLength(string text, int targetBytes)
    {
        var enc = new UTF8Encoding(false);
        var bytes = enc.GetBytes(text);
        if (bytes.Length > targetBytes && text.TrimStart().StartsWith('<'))
        {
            // drop indentation, line by line from the end, until it fits (insignificant whitespace in XML)
            var lines = text.Split('\n');
            int excess = bytes.Length - targetBytes;
            for (int i = lines.Length - 1; i >= 0 && excess > 0; i--)
            {
                var line = lines[i];
                int lead = line.Length - line.TrimStart(' ', '\t').Length;
                int cut = Math.Min(lead, excess);
                if (cut > 0) { lines[i] = line[cut..]; excess -= cut; }
            }
            bytes = enc.GetBytes(string.Join('\n', lines));
        }
        if (bytes.Length > targetBytes) return null;
        if (bytes.Length == targetBytes) return bytes;
        var result = new byte[targetBytes];
        Buffer.BlockCopy(bytes, 0, result, 0, bytes.Length);
        Array.Fill(result, (byte)' ', bytes.Length, targetBytes - bytes.Length);
        return result;
    }

    // ------------------------------------------------------------------ safety pipeline

    private void Run(RpfFile archive, Action<string>? status, Action change, bool inPlace = false)
    {
        if (IsGameRunning())
            throw new EditException("GTA V Enhanced açıkken arşivler değiştirilemez. Önce oyunu kapatın.");

        NgEncryption.EnsureReady(status);

        var root = GetTopParent(archive);
        // A mods copy needs no backup: the untouched original in the game folder is the backup.
        bool modsCopy = ModsFolder.IsInMods(_session.GameFolder, root.FilePath);
        if (!modsCopy) Backups.EnsureBackup(root.FilePath, status);

        status?.Invoke("Yazılıyor…");
        try
        {
            change();
            if (!inPlace) FixNgHeaderKeys(archive); // in-place writes never change sizes, so never rewrite headers
        }
        catch (Exception ex)
        {
            RestoreAfterFailure(root, status);
            throw new EditException("Değişiklik yazılamadı, arşiv yedekten geri yüklendi.\n\n" + ex.Message, ex);
        }

        status?.Invoke("Doğrulanıyor…");
        var problem = Verify(root);
        if (problem != null)
        {
            RestoreAfterFailure(root, status);
            throw new EditException("Değişiklikten sonra arşiv okunamadı, yedekten geri yüklendi.\n\n" + problem);
        }
        status?.Invoke("Kaydedildi.");
    }

    /// <summary>
    /// NG header keys depend on the archive's size. CodeWalker can leave the size it encrypts with
    /// out of date after a change, so recompute it from disk / the parent entry and re-encrypt headers,
    /// innermost archive first.
    /// </summary>
    private static void FixNgHeaderKeys(RpfFile archive)
    {
        for (int pass = 0; pass < 3; pass++)
        {
            bool changed = false;
            for (var f = archive; f != null; f = f.Parent)
            {
                long expected = f.Parent == null ? new FileInfo(f.FilePath).Length : f.ParentFileEntry!.GetFileSize();
                if (f.FileSize != expected && f.Encryption is RpfEncryption.NG or RpfEncryption.AES)
                {
                    f.FileSize = expected;
                    RpfFile.SetEncryptionType(f, f.Encryption); // rewrites (re-encrypts) the header in place
                    changed = true;
                }
            }
            if (!changed) return;
        }
    }

    /// <summary>Opens the archive fresh from disk, exactly like a first read. Returns an error message or null.</summary>
    private string? Verify(RpfFile root)
    {
        var errors = new List<string>();
        var fresh = new RpfFile(root.FilePath, Path.GetRelativePath(_session.GameFolder, root.FilePath));
        fresh.ScanStructure(null, e => errors.Add(e));
        if (fresh.LastException != null) return fresh.LastException.Message;
        if (errors.Count > 0) return errors[0];
        if (fresh.GrandTotalFileCount == 0) return "Arşiv boş göründü.";
        return null;
    }

    private void RestoreAfterFailure(RpfFile root, Action<string>? status)
    {
        if (ModsFolder.IsInMods(_session.GameFolder, root.FilePath))
        {
            // No backup for mods copies: move the broken copy aside, so the game falls back to the original.
            _session.ForgetArchive(root.FilePath);
            var aside = root.FilePath + ".bozuk";
            if (File.Exists(aside)) File.Delete(aside);
            File.Move(root.FilePath, aside);
            status?.Invoke("Bozulan mods kopyası kenara alındı: " + Path.GetFileName(aside));
            return;
        }
        var backup = Backups.Find(root.FilePath);
        if (backup == null) return;
        Backups.Restore(backup, status);
        _session.ForgetArchive(root.FilePath);
    }

    /// <summary>Restores an archive from its backup and drops it from the cache.</summary>
    public void Restore(BackupRecord record, Action<string>? status = null)
    {
        if (IsGameRunning())
            throw new EditException("GTA V Enhanced açıkken geri yükleme yapılamaz. Önce oyunu kapatın.");
        Backups.Restore(record, status);
        _session.ForgetArchive(Path.Combine(_session.GameFolder, record.RelativePath));
    }

    // ------------------------------------------------------------------ helpers

    private int ImportPath(RpfDirectoryEntry dir, string path, Action<string>? status)
    {
        if (Directory.Exists(path))
        {
            var name = Path.GetFileName(path.TrimEnd('\\'));
            CheckName(name);
            var sub = dir.Directories.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
                      ?? RpfFile.CreateDirectory(dir, name);
            int n = 0;
            foreach (var child in Directory.GetFileSystemEntries(path)) n += ImportPath(sub, child, status);
            return n;
        }
        var fileName = Path.GetFileName(path);
        CheckName(fileName);
        status?.Invoke("Ekleniyor: " + fileName);
        RpfFile.CreateFile(dir, fileName, File.ReadAllBytes(path));
        return 1;
    }

    private static RpfDirectoryEntry GetDirectory(BrowserItem item) => item.Kind switch
    {
        ItemKind.Archive => (item.Archive ?? throw new EditException("Arşiv henüz açılmadı.")).Root,
        ItemKind.ArchiveDirectory => item.Directory!,
        _ => throw new EditException("Dosyalar yalnızca bir arşivin içine eklenebilir. Önce bir .rpf arşivi açın."),
    };

    private static RpfEntry EntryOf(BrowserItem item) => item.Kind switch
    {
        ItemKind.ArchiveFile => item.Entry!,
        ItemKind.ArchiveDirectory => item.Directory!,
        ItemKind.Archive when item.Entry != null => item.Entry, // nested archive = a file entry
        _ => throw new EditException($"\"{item.Name}\" değiştirilemez (oyun klasöründeki dosyalar düzenlenmez)."),
    };

    private static RpfFile GetTopParent(RpfFile f)
    {
        while (f.Parent != null) f = f.Parent;
        return f;
    }

    private static void CheckName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new EditException($"Geçersiz ad: \"{name}\"");
        if (name.Any(c => c > 127))
            throw new EditException($"Arşiv içi adlarda Türkçe/özel karakter kullanılamaz: \"{name}\"");
    }
}
