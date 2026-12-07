using CodeWalker.GameFiles;

namespace EnhancedExplorer.Core;

public enum ItemKind
{
    /// <summary>A real folder on disk (the game folder, update\, x64\ ...).</summary>
    FileSystemFolder,
    /// <summary>A loose file on disk that is not an archive.</summary>
    FileSystemFile,
    /// <summary>An .rpf archive, either on disk or nested inside another archive.</summary>
    Archive,
    /// <summary>A folder inside an archive.</summary>
    ArchiveDirectory,
    /// <summary>A file inside an archive.</summary>
    ArchiveFile,
}

/// <summary>One row in the explorer: anything you can see in the tree or the file list.</summary>
public sealed class BrowserItem
{
    public required string Name { get; init; }
    public required ItemKind Kind { get; init; }

    /// <summary>Path shown to the user, relative to the game folder, e.g. "update\update.rpf\x64\data".</summary>
    public required string DisplayPath { get; init; }

    /// <summary>Size as stored (compressed size for archive entries).</summary>
    public long Size { get; init; }

    /// <summary>Uncompressed size for archive entries, when known.</summary>
    public long? UncompressedSize { get; init; }

    public bool IsEncrypted { get; init; }
    public bool IsResource { get; init; }
    public int? ResourceVersion { get; init; }

    /// <summary>Absolute path on disk, for FileSystemFolder/FileSystemFile and root archives.</summary>
    public string? FileSystemPath { get; init; }

    /// <summary>The opened archive (null for a root archive that has not been opened yet).</summary>
    public RpfFile? Archive { get; internal set; }
    public RpfDirectoryEntry? Directory { get; init; }
    public RpfFileEntry? Entry { get; init; }

    public bool CanExpand => Kind is ItemKind.FileSystemFolder or ItemKind.Archive or ItemKind.ArchiveDirectory;

    public string Extension
    {
        get
        {
            var i = Name.LastIndexOf('.');
            return i >= 0 ? Name[(i + 1)..].ToLowerInvariant() : string.Empty;
        }
    }

    public string TypeName => Kind switch
    {
        ItemKind.FileSystemFolder => "Klasör",
        ItemKind.ArchiveDirectory => "Arşiv klasörü",
        ItemKind.Archive => "RPF arşivi",
        _ => FileTypes.Describe(Extension, IsResource),
    };

    public override string ToString() => DisplayPath;
}
