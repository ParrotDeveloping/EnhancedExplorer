using CodeWalker.GameFiles;

namespace EnhancedExplorer.Core;

public sealed record ExportResult(int FilesWritten, long BytesWritten, IReadOnlyList<string> Failures);

/// <summary>Copies files out of the game archives onto disk. Never modifies the game.</summary>
public sealed class Exporter(GameSession session)
{
    /// <summary>
    /// Reads one archive file. Resource files (ytd, ydr, yft ...) are returned as standalone
    /// files with their RSC7 header, the same form OpenIV/CodeWalker export, so other tools can open them.
    /// </summary>
    public static byte[] ReadEntry(RpfFileEntry entry)
    {
        var data = entry.File.ExtractFile(entry)
                   ?? throw new IOException($"Çıkarılamadı: {entry.Path}\n{entry.File.LastError}");
        if (entry is RpfResourceFileEntry res)
        {
            data = ResourceBuilder.Compress(data);
            data = ResourceBuilder.AddResourceHeader(res, data);
        }
        return data;
    }

    /// <summary>
    /// Exports the given items into <paramref name="destFolder"/>. Folders and archives are exported
    /// as folders with their contents; nested .rpf files inside them are written as .rpf files.
    /// </summary>
    public ExportResult Export(IEnumerable<BrowserItem> items, string destFolder, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var state = new State(progress, ct);
        System.IO.Directory.CreateDirectory(destFolder);
        foreach (var item in items)
        {
            ExportItem(item, destFolder, state, expandArchive: true);
        }
        return new ExportResult(state.Files, state.Bytes, state.Failures);
    }

    private void ExportItem(BrowserItem item, string destFolder, State state, bool expandArchive)
    {
        state.Ct.ThrowIfCancellationRequested();
        var target = Path.Combine(destFolder, SafeName(item.Name));
        try
        {
            switch (item.Kind)
            {
                case ItemKind.ArchiveFile:
                    Write(target, ReadEntry(item.Entry!), item, state);
                    break;

                case ItemKind.FileSystemFile:
                    state.Progress?.Report(item.DisplayPath);
                    File.Copy(item.FileSystemPath!, target, overwrite: true);
                    state.Files++;
                    state.Bytes += new FileInfo(target).Length;
                    break;

                case ItemKind.Archive when !expandArchive && item.Entry != null:
                    // nested archive inside an exported folder: keep it as a .rpf file
                    Write(target, item.Entry.File.ExtractFile(item.Entry)
                                  ?? throw new IOException(item.Entry.File.LastError), item, state);
                    break;

                case ItemKind.Archive:
                case ItemKind.ArchiveDirectory:
                    // "x64a.rpf" -> folder "x64a.rpf" holding its contents
                    System.IO.Directory.CreateDirectory(target);
                    foreach (var child in session.GetChildren(item))
                        ExportItem(child, target, state, expandArchive: false);
                    break;

                case ItemKind.FileSystemFolder:
                    state.Failures.Add($"{item.DisplayPath}: disk klasörleri dışa aktarılmaz (oyun klasörü çok büyük). İçindeki arşivleri seçin.");
                    break;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            state.Failures.Add($"{item.DisplayPath}: {ex.Message}");
        }
    }

    private static void Write(string target, byte[] data, BrowserItem item, State state)
    {
        state.Progress?.Report(item.DisplayPath);
        File.WriteAllBytes(target, data);
        state.Files++;
        state.Bytes += data.Length;
    }

    private static string SafeName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }

    private sealed class State(IProgress<string>? progress, CancellationToken ct)
    {
        public IProgress<string>? Progress { get; } = progress;
        public CancellationToken Ct { get; } = ct;
        public int Files;
        public long Bytes;
        public List<string> Failures { get; } = new();
    }
}
