using CodeWalker.GameFiles;

namespace EnhancedExplorer.Core;

public sealed class GameSessionException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// An opened GTA V Enhanced install: decryption keys loaded from the user's own
/// GTA5_Enhanced.exe, plus a cache of the .rpf archives opened so far.
/// Archives are opened lazily, so startup is fast.
/// </summary>
public sealed class GameSession
{
    private readonly Dictionary<string, RpfFile> _archives = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();
    private readonly List<string> _errors = new();

    public string GameFolder { get; }
    public BrowserItem Root { get; }
    public IReadOnlyList<string> Errors { get { lock (_lock) return _errors.ToList(); } }

    private GameSession(string folder)
    {
        GameFolder = folder;
        Root = new BrowserItem
        {
            Name = Path.GetFileName(folder),
            Kind = ItemKind.FileSystemFolder,
            DisplayPath = string.Empty,
            FileSystemPath = folder,
        };
    }

    /// <summary>Validates the folder and loads the Enhanced decryption keys. Takes a few seconds.</summary>
    public static GameSession Open(string folder)
    {
        folder = Path.GetFullPath(folder).TrimEnd('\\');
        if (!GameLocator.IsEnhancedFolder(folder))
            throw new GameSessionException($"Bu klasörde {GameLocator.EnhancedExeName} yok: {folder}");

        try
        {
            // Reads the AES key out of the user's own exe (nothing is bundled with this program).
            GTA5Keys.LoadFromPath(folder, gen9: true, key: null);
        }
        catch (Exception ex)
        {
            throw new GameSessionException(
                "Şifre anahtarları GTA5_Enhanced.exe içinden okunamadı. Oyun güncellenmiş olabilir; " +
                "CodeWalker kütüphanesinin güncel olduğundan emin olun.", ex);
        }
        if (GTA5Keys.PC_AES_KEY == null)
            throw new GameSessionException("GTA5_Enhanced.exe içinde AES anahtarı bulunamadı.");

        // Tells CodeWalker to treat resources (ytd, ydr, ...) as the Enhanced (gen9) format.
        RpfManager.IsGen9 = true;
        return new GameSession(folder);
    }

    /// <summary>Opens (or returns the cached) archive at an absolute path on disk.</summary>
    public RpfFile OpenArchive(string fullPath)
    {
        lock (_lock)
        {
            if (_archives.TryGetValue(fullPath, out var cached)) return cached;
        }

        var rel = Path.GetRelativePath(GameFolder, fullPath);
        var rpf = new RpfFile(fullPath, rel);
        var errs = new List<string>();
        rpf.ScanStructure(null, e => errs.Add(e));
        if (rpf.LastException != null || rpf.Root == null)
        {
            lock (_lock) _errors.AddRange(errs);
            throw new GameSessionException($"Arşiv açılamadı: {rel}\n{rpf.LastException?.Message}", rpf.LastException);
        }

        lock (_lock)
        {
            _errors.AddRange(errs);
            _archives[fullPath] = rpf;
        }
        return rpf;
    }

    /// <summary>Drops a cached archive so the next access re-reads it from disk (after a restore).</summary>
    public void ForgetArchive(string fullPath)
    {
        lock (_lock) _archives.Remove(fullPath);
    }

    /// <summary>Lists the children of a folder, archive, or archive folder.</summary>
    public IReadOnlyList<BrowserItem> GetChildren(BrowserItem parent)
    {
        switch (parent.Kind)
        {
            case ItemKind.FileSystemFolder:
                return ListFileSystemFolder(parent);
            case ItemKind.Archive:
                var archive = parent.Archive ??= OpenArchive(parent.FileSystemPath!);
                return ListArchiveDirectory(archive.Root, archive, parent.DisplayPath);
            case ItemKind.ArchiveDirectory:
                return ListArchiveDirectory(parent.Directory!, parent.Directory!.File, parent.DisplayPath);
            default:
                return Array.Empty<BrowserItem>();
        }
    }

    /// <summary>
    /// Finds an item by its display path, e.g. "update\update.rpf\x64\data\handling.meta".
    /// Walks through folders and (nested) archives. Returns null if not found.
    /// </summary>
    public BrowserItem? Resolve(string displayPath)
    {
        var current = Root;
        foreach (var segment in displayPath.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!current.CanExpand) return null;
            var next = GetChildren(current).FirstOrDefault(c => string.Equals(c.Name, segment, StringComparison.OrdinalIgnoreCase));
            if (next == null) return null;
            current = next;
        }
        return current;
    }

    private IReadOnlyList<BrowserItem> ListFileSystemFolder(BrowserItem parent)
    {
        var dir = parent.FileSystemPath!;
        var items = new List<BrowserItem>();

        foreach (var sub in System.IO.Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(sub);
            if (name.StartsWith('.')) continue; // .egstore etc. (store metadata, not game data)
            items.Add(new BrowserItem
            {
                Name = name,
                Kind = ItemKind.FileSystemFolder,
                DisplayPath = Combine(parent.DisplayPath, name),
                FileSystemPath = sub,
            });
        }

        foreach (var file in System.IO.Directory.GetFiles(dir).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var info = new FileInfo(file);
            var isRpf = info.Extension.Equals(".rpf", StringComparison.OrdinalIgnoreCase);
            BrowserItem item = new()
            {
                Name = info.Name,
                Kind = isRpf ? ItemKind.Archive : ItemKind.FileSystemFile,
                DisplayPath = Combine(parent.DisplayPath, info.Name),
                FileSystemPath = file,
                Size = info.Length,
            };
            if (isRpf)
            {
                lock (_lock) { if (_archives.TryGetValue(file, out var open)) item.Archive = open; }
            }
            items.Add(item);
        }
        return items;
    }

    private static IReadOnlyList<BrowserItem> ListArchiveDirectory(RpfDirectoryEntry dir, RpfFile archive, string parentPath)
    {
        var items = new List<BrowserItem>(dir.Directories.Count + dir.Files.Count);

        foreach (var d in dir.Directories.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
        {
            items.Add(new BrowserItem
            {
                Name = d.Name,
                Kind = ItemKind.ArchiveDirectory,
                DisplayPath = Combine(parentPath, d.Name),
                Directory = d,
            });
        }

        foreach (var f in dir.Files.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
        {
            var child = f is RpfBinaryFileEntry bin
                ? archive.Children?.FirstOrDefault(c => ReferenceEquals(c.ParentFileEntry, bin))
                : null;

            var res = f as RpfResourceFileEntry;
            var binEntry = f as RpfBinaryFileEntry;
            items.Add(new BrowserItem
            {
                Name = f.Name,
                Kind = child != null ? ItemKind.Archive : ItemKind.ArchiveFile,
                DisplayPath = Combine(parentPath, f.Name),
                Entry = f,
                Archive = child,
                Size = f.GetFileSize(),
                UncompressedSize = res != null ? res.SystemSize + res.GraphicsSize
                                 : binEntry != null ? binEntry.FileUncompressedSize : null,
                IsEncrypted = f.IsEncrypted,
                IsResource = res != null,
                ResourceVersion = res?.Version,
            });
        }
        return items;
    }

    private static string Combine(string parent, string name) =>
        parent.Length == 0 ? name : parent + "\\" + name;
}
