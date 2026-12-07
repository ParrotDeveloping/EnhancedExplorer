using System.Text.Json;

namespace EnhancedExplorer.Core;

/// <summary>One saved original archive.</summary>
public sealed record BackupRecord(string RelativePath, string BackupFile, DateTime CreatedUtc, long Size, DateTime? OriginalWriteUtc = null);

/// <summary>
/// Keeps an untouched copy of every game archive before Enhanced Explorer first writes to it.
/// Only the first (original) copy is kept, so "restore" always returns the archive to how the game shipped it.
/// Backups live next to the game folder: "&lt;game folder&gt;_EnhancedExplorer_Yedek".
/// </summary>
public sealed class BackupManager
{
    private readonly string _gameFolder;
    private readonly object _lock = new();

    public string BackupFolder { get; }
    public string GameFolder => _gameFolder;
    private string ManifestPath => Path.Combine(BackupFolder, "yedekler.json");

    public BackupManager(string gameFolder)
    {
        _gameFolder = gameFolder;
        BackupFolder = Path.Combine(Path.GetDirectoryName(gameFolder) ?? gameFolder, Path.GetFileName(gameFolder) + "_EnhancedExplorer_Yedek");
    }

    public IReadOnlyList<BackupRecord> List()
    {
        lock (_lock) return Load().Where(r => File.Exists(Path.Combine(BackupFolder, r.BackupFile))).ToList();
    }

    public BackupRecord? Find(string archiveFullPath)
    {
        var rel = Path.GetRelativePath(_gameFolder, archiveFullPath);
        return List().FirstOrDefault(r => string.Equals(r.RelativePath, rel, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Copies the archive to the backup folder unless an original copy already exists.</summary>
    public BackupRecord EnsureBackup(string archiveFullPath, Action<string>? status = null)
    {
        lock (_lock)
        {
            var existing = Find(archiveFullPath);
            if (existing != null) return existing;

            var rel = Path.GetRelativePath(_gameFolder, archiveFullPath);
            var size = new FileInfo(archiveFullPath).Length;
            Directory.CreateDirectory(BackupFolder);
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(BackupFolder))!).AvailableFreeSpace;
            if (free < size + 512L * 1024 * 1024)
                throw new IOException($"Yedek için yeterli disk alanı yok. Gerekli: {FileTypes.FormatSize(size)}, boş: {FileTypes.FormatSize(free)}.");

            var backupName = rel.Replace("\\", "__"); // "update\update.rpf" -> "update__update.rpf"
            var target = Path.Combine(BackupFolder, backupName);
            var temp = target + ".kopyalaniyor";
            var originalWrite = File.GetLastWriteTimeUtc(archiveFullPath);
            CopyWithProgress(archiveFullPath, temp, p => status?.Invoke($"Yedek alınıyor: {rel} %{p}"));
            File.SetLastWriteTimeUtc(temp, originalWrite);
            File.Move(temp, target, overwrite: true);

            var record = new BackupRecord(rel, backupName, DateTime.UtcNow, size, originalWrite);
            var all = Load();
            all.RemoveAll(r => string.Equals(r.RelativePath, rel, StringComparison.OrdinalIgnoreCase));
            all.Add(record);
            Save(all);
            return record;
        }
    }

    /// <summary>Puts the original archive back into the game folder. The backup is kept.</summary>
    public void Restore(BackupRecord record, Action<string>? status = null)
    {
        lock (_lock)
        {
            var source = Path.Combine(BackupFolder, record.BackupFile);
            var dest = Path.Combine(_gameFolder, record.RelativePath);
            var temp = dest + ".geriyukleniyor";
            CopyWithProgress(source, temp, p => status?.Invoke($"Geri yükleniyor: {record.RelativePath} %{p}"));
            // keep the original timestamp, so "is this archive still original?" can be answered without hashing GBs
            File.SetLastWriteTimeUtc(temp, record.OriginalWriteUtc ?? File.GetLastWriteTimeUtc(source));
            File.Move(temp, dest, overwrite: true);
            if (record.OriginalWriteUtc == null)
            {
                var all = Load();
                int i = all.FindIndex(r => r.BackupFile == record.BackupFile);
                if (i >= 0) { all[i] = all[i] with { OriginalWriteUtc = File.GetLastWriteTimeUtc(dest) }; Save(all); }
            }
        }
    }

    /// <summary>"orijinal", "değiştirilmiş" or "oyunda yok" for the archive this backup belongs to.</summary>
    public string State(BackupRecord record)
    {
        var current = new FileInfo(Path.Combine(_gameFolder, record.RelativePath));
        if (!current.Exists) return "oyunda yok";
        if (current.Length != record.Size) return "değiştirilmiş";
        var reference = record.OriginalWriteUtc ?? File.GetLastWriteTimeUtc(Path.Combine(BackupFolder, record.BackupFile));
        return Math.Abs((current.LastWriteTimeUtc - reference).TotalSeconds) < 2 ? "orijinal" : "değiştirilmiş";
    }

    public void Delete(BackupRecord record)
    {
        lock (_lock)
        {
            var file = Path.Combine(BackupFolder, record.BackupFile);
            if (File.Exists(file)) File.Delete(file);
            var all = Load();
            all.RemoveAll(r => r.BackupFile == record.BackupFile);
            Save(all);
        }
    }

    private List<BackupRecord> Load()
    {
        try
        {
            if (File.Exists(ManifestPath))
                return JsonSerializer.Deserialize<List<BackupRecord>>(File.ReadAllText(ManifestPath)) ?? new();
        }
        catch (JsonException) { }
        return new();
    }

    private void Save(List<BackupRecord> records) =>
        File.WriteAllText(ManifestPath, JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }));

    private static void CopyWithProgress(string source, string dest, Action<int> progress)
    {
        const int bufferSize = 8 * 1024 * 1024;
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.SequentialScan);
        using var output = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize);
        output.SetLength(input.Length);
        var buffer = new byte[bufferSize];
        long total = input.Length, copied = 0;
        int last = -1, read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            output.Write(buffer, 0, read);
            copied += read;
            int pct = total == 0 ? 100 : (int)(copied * 100 / total);
            if (pct != last) { progress(pct); last = pct; }
        }
    }
}
