using System.IO.Compression;
using CodeWalker.GameFiles;

namespace EnhancedExplorer.Core;

/// <summary>How much of the archive's original layout a write keeps.</summary>
public enum WriteSafety
{
    /// <summary>Only the file's own bytes change. Header, archive size and trailing data are identical.
    /// Verified in game (29.11.2026).</summary>
    OriginalLayout,
    /// <summary>Same slot and same archive size, but the file's 16-byte table entry changes (new size).
    /// Crashed the game when story mode loaded the file (29.11.2026): the game appears to take entry
    /// data from the shipped rpf.cache instead of the archive's own table.</summary>
    EntryPatched,
    /// <summary>The archive is restructured (CodeWalker rewrite: grows, header rebuilt, trailing data
    /// overwritten). This made the game crash at startup in testing.</summary>
    LayoutChanged,
}

public static class WriteSafetyText
{
    public static string Describe(this WriteSafety s) => s switch
    {
        WriteSafety.OriginalLayout => "arşiv düzeni birebir korundu (oyunda doğrulanmış yöntem)",
        WriteSafety.EntryPatched => "dosya yerinde yazıldı ama boyut girdisi değişti (bu yöntemle oyun hikaye modunda çöktü)",
        _ => "arşiv düzeni değişti (bu yöntemle oyun çökmüştü)",
    };
}

/// <summary>A prepared in-place write: what will be stored and whether the table entry must change.</summary>
public sealed class InPlacePlan
{
    internal RpfFileEntry Entry { get; init; } = null!;
    internal byte[] Stored { get; init; } = Array.Empty<byte>();
    internal byte[] ExpectedContent { get; init; } = Array.Empty<byte>();
    internal uint NewFileSize { get; init; }
    internal uint NewUncompressedSize { get; init; }
    internal uint NewSystemFlags { get; init; }
    internal uint NewGraphicsFlags { get; init; }
    public WriteSafety Safety { get; init; }
    public int SlotCapacity { get; init; }
    public int StoredLength => Stored.Length;
}

/// <summary>
/// Writes a file into the slot it already occupies, keeping its encryption, so the archive never
/// grows and nothing else in it moves. GTA V Enhanced accepted an archive edited this way, while it
/// crashed on archives whose layout had been rebuilt.
/// </summary>
public static class InPlaceWriter
{
    /// <summary>
    /// Plans writing <paramref name="fileBytes"/> (raw content for normal files, an RSC7 file for
    /// resources) over <paramref name="entry"/>. Returns null when it cannot be done in place
    /// (does not fit the slot, or an unsupported case).
    /// </summary>
    /// <param name="exactSize">Store the exact compressed size instead of padding to the old size
    /// (forces <see cref="WriteSafety.EntryPatched"/>; used to test that case in game).</param>
    public static InPlacePlan? Plan(RpfFileEntry entry, byte[] fileBytes, bool exactSize = false)
    {
        int capacity = SlotCapacity(entry);

        if (entry is RpfBinaryFileEntry bin)
        {
            if (bin.NameLower.EndsWith(".rpf")) return null; // nested archives are restructured, never patched
            bool compressed = bin.FileSize > 0;
            byte[] body = compressed ? DeflateBest(fileBytes) : fileBytes;
            uint newUncompressed = (uint)fileBytes.Length;
            uint newFileSize;
            if (compressed)
            {
                if (body.Length > capacity) return null;
                bool padToOld = !exactSize && body.Length <= bin.FileSize;
                int storedLen = padToOld ? (int)bin.FileSize : body.Length;
                var padded = new byte[storedLen];               // zero padding after the deflate stream
                Buffer.BlockCopy(body, 0, padded, 0, body.Length);
                body = padded;
                newFileSize = (uint)storedLen;
            }
            else
            {
                if (body.Length > capacity) return null;
                newFileSize = 0;
            }

            if (bin.IsEncrypted)
            {
                NgEncryption.EnsureReady();
                body = bin.File.IsAESEncrypted
                    ? GTACrypto.EncryptAES((byte[])body.Clone())
                    : GTACrypto.EncryptNG((byte[])body.Clone(), bin.Name, newUncompressed);
            }

            bool sameEntry = newFileSize == bin.FileSize && newUncompressed == bin.FileUncompressedSize;
            return new InPlacePlan
            {
                Entry = bin, Stored = body, ExpectedContent = fileBytes, SlotCapacity = capacity,
                NewFileSize = newFileSize, NewUncompressedSize = newUncompressed,
                Safety = sameEntry ? WriteSafety.OriginalLayout : WriteSafety.EntryPatched,
            };
        }

        if (entry is RpfResourceFileEntry res)
        {
            if (res.IsEncrypted) return null;                        // .ysc scripts: not handled here
            if (fileBytes.Length < 16 || BitConverter.ToUInt32(fileBytes, 0) != 0x37435352) return null; // needs "RSC7"
            if (res.FileSize >= 0xFFFFFF) return null; // huge-resource size encoding
            if (fileBytes.Length > capacity)
            {
                // CodeWalker compresses at the default level; try the strongest setting before giving up
                var better = new byte[16];
                Buffer.BlockCopy(fileBytes, 0, better, 0, 16);
                var body = DeflateBest(DecompressResource(fileBytes));
                fileBytes = better.Concat(body).ToArray();
                if (fileBytes.Length > capacity) return null;
            }
            if (fileBytes.Length >= 0xFFFFFF) return null;
            uint sys = BitConverter.ToUInt32(fileBytes, 8), gfx = BitConverter.ToUInt32(fileBytes, 12);
            var content = DecompressResource(fileBytes);
            bool sameFlags = sys == res.SystemFlags.Value && gfx == res.GraphicsFlags.Value;
            if (!exactSize && sameFlags && fileBytes.Length < res.FileSize)
            {
                // pad with zeros after the deflate stream so the table entry stays byte-identical
                var padded = new byte[res.FileSize];
                Buffer.BlockCopy(fileBytes, 0, padded, 0, fileBytes.Length);
                fileBytes = padded;
            }
            bool sameEntry = fileBytes.Length == res.FileSize && sameFlags;
            return new InPlacePlan
            {
                Entry = res, Stored = fileBytes, ExpectedContent = content, SlotCapacity = capacity,
                NewFileSize = (uint)fileBytes.Length, NewSystemFlags = sys, NewGraphicsFlags = gfx,
                Safety = sameEntry ? WriteSafety.OriginalLayout : WriteSafety.EntryPatched,
            };
        }
        return null;
    }

    /// <summary>Writes the plan to disk and verifies it by re-reading the archive. Never changes the archive size.</summary>
    public static void Apply(InPlacePlan plan, string gameFolder)
    {
        var entry = plan.Entry;
        var archive = entry.File;
        var root = archive; while (root.Parent != null) root = root.Parent;
        long rootLength = new FileInfo(root.FilePath).Length;
        long dataOffset = archive.StartPos + (long)entry.FileOffset * 512;

        using (var fs = new FileStream(root.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            fs.Position = dataOffset;
            fs.Write(plan.Stored, 0, plan.Stored.Length);

            if (plan.Safety == WriteSafety.EntryPatched)
            {
                // update the in-memory entry, then rewrite just the (re-encrypted) entries table
                switch (entry)
                {
                    case RpfBinaryFileEntry b:
                        b.FileSize = plan.NewFileSize;
                        b.FileUncompressedSize = plan.NewUncompressedSize;
                        break;
                    case RpfResourceFileEntry r:
                        r.FileSize = plan.NewFileSize;
                        r.SystemFlags = plan.NewSystemFlags;
                        r.GraphicsFlags = plan.NewGraphicsFlags;
                        break;
                }
                PatchEntryTable(fs, archive, entry);
            }
        }

        if (new FileInfo(root.FilePath).Length != rootLength)
            throw new EditException("Arşiv boyutu değişti — yerinde yazmada bu olmamalıydı.");

        // fresh read from disk, like the game's first read
        var fresh = new RpfFile(root.FilePath, Path.GetRelativePath(gameFolder, root.FilePath));
        var errors = new List<string>();
        fresh.ScanStructure(null, e => errors.Add(e));
        if (fresh.LastException != null || errors.Count > 0)
            throw new EditException("Yazdıktan sonra arşiv okunamadı: " + (fresh.LastException?.Message ?? errors[0]));
        var freshEntry = FindEntry(fresh, entry.Path) ?? throw new EditException("Dosya yazdıktan sonra bulunamadı.");
        var back = freshEntry.File.ExtractFile(freshEntry) ?? throw new EditException("Dosya yazdıktan sonra çıkarılamadı.");
        if (!back.AsSpan().SequenceEqual(plan.ExpectedContent))
            throw new EditException("Diskten geri okunan içerik beklenenle aynı değil.");
    }

    // The entries table is 16 bytes per entry; NG/AES encrypt it in independent 16-byte blocks, so only
    // the changed entry's block differs afterwards. The names table is not touched.
    private static void PatchEntryTable(FileStream fs, RpfFile archive, RpfFileEntry changed)
    {
        int count = (int)archive.EntryCount;
        long tableOffset = archive.StartPos + 16;
        var table = new byte[count * 16];
        fs.Position = tableOffset;
        fs.ReadExactly(table);

        uint keySize = (uint)(archive.Parent == null ? fs.Length : archive.FileSize);
        byte[] plain = archive.Encryption switch
        {
            RpfEncryption.AES => GTACrypto.DecryptAES(table),
            RpfEncryption.OPEN or RpfEncryption.NONE => table,
            _ => GTACrypto.DecryptNG(table, archive.Name, keySize),
        };

        int index = archive.AllEntries.IndexOf(changed);
        if (index < 0) throw new EditException("Dosyanın tablo girdisi bulunamadı.");
        var serialized = new byte[16];
        using (var ms = new MemoryStream(serialized)) changed.Write(new DataWriter(ms));
        Buffer.BlockCopy(serialized, 0, plain, index * 16, 16);   // only this entry changes

        NgEncryption.EnsureReady();
        byte[] enc = archive.Encryption switch
        {
            RpfEncryption.AES => GTACrypto.EncryptAES(plain),
            RpfEncryption.OPEN or RpfEncryption.NONE => plain,
            _ => GTACrypto.EncryptNG(plain, archive.Name, keySize),
        };
        fs.Position = tableOffset;
        fs.Write(enc, 0, enc.Length);
    }

    /// <summary>Bytes available to this file without touching any other entry (or data past the last entry).</summary>
    public static int SlotCapacity(RpfFileEntry entry)
    {
        long start = entry.FileOffset;
        long next = long.MaxValue;
        foreach (var e in entry.File.AllEntries.OfType<RpfFileEntry>())
            if (e.FileOffset > start && e.FileOffset < next) next = e.FileOffset;
        long ownBlocks = (entry.GetFileSize() + 511) / 512;
        long blocks = next == long.MaxValue ? ownBlocks : next - start; // last entry: stay inside its own blocks
        return (int)Math.Min(blocks * 512, int.MaxValue);
    }

    private static RpfFileEntry? FindEntry(RpfFile rpf, string path)
    {
        var stack = new Stack<RpfFile>(); stack.Push(rpf);
        while (stack.Count > 0)
        {
            var f = stack.Pop();
            var hit = f.AllEntries?.OfType<RpfFileEntry>().FirstOrDefault(e => e.Path == path);
            if (hit != null) return hit;
            if (f.Children != null) foreach (var c in f.Children) stack.Push(c);
        }
        return null;
    }

    public static byte[] DeflateBest(byte[] data)
    {
        byte[]? best = null;
        foreach (var level in new[] { CompressionLevel.SmallestSize, CompressionLevel.Optimal })
        {
            using var ms = new MemoryStream();
            using (var ds = new DeflateStream(ms, level, leaveOpen: true)) ds.Write(data, 0, data.Length);
            var c = ms.ToArray();
            if (best == null || c.Length < best.Length) best = c;
        }
        return best!;
    }

    private static byte[] DecompressResource(byte[] rsc7)
    {
        using var input = new MemoryStream(rsc7, 16, rsc7.Length - 16);
        using var ds = new DeflateStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        ds.CopyTo(output);
        return output.ToArray();
    }
}
