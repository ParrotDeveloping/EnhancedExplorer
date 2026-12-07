using System.Text;
using CodeWalker.GameFiles;
using CodeWalker.Utils;

namespace EnhancedExplorer.Core;

public enum ViewerKind { Texture, Text, Hex }

/// <summary>One texture inside a texture dictionary (ytd) or embedded in a model (ydr/ydd/yft).</summary>
public sealed record TextureInfo(string Name, int Width, int Height, int Levels, string Format, Texture Texture)
{
    public override string ToString() => Name;
}

/// <summary>
/// Result of turning a file into readable text. <see cref="Format"/> is null for plain text files,
/// otherwise the binary format the XML must be converted back to when saving into the archive.
/// </summary>
public sealed record TextContent(string Text, string Description, string SaveExtension, MetaFormat? Format = null)
{
    // Model formats lose their embedded textures in the XML view, so they are view-only.
    private static readonly HashSet<MetaFormat> ViewOnly = new()
    {
        MetaFormat.Ydr, MetaFormat.Ydd, MetaFormat.Yft, MetaFormat.Ypt, MetaFormat.Ytd,
        MetaFormat.Awc, MetaFormat.Fxc, MetaFormat.Yld, MetaFormat.Yed,
    };

    public bool CanSaveBack => Format == null || !ViewOnly.Contains(Format.Value);
}

/// <summary>Reads file contents for the viewers. Never writes to the game.</summary>
public static class Viewers
{
    // Formats that carry their own texture dictionary.
    private static readonly HashSet<string> TextureExts = new(StringComparer.OrdinalIgnoreCase) { "ytd", "ydr", "ydd", "yft" };

    // Formats CodeWalker can convert to XML without writing side files (awc/fxc would write wav/cso files).
    private static readonly HashSet<string> XmlExts = new(StringComparer.OrdinalIgnoreCase)
    {
        "ymt", "ymf", "ymap", "ytyp", "pso", "cut", "rel", "ynd", "ynv", "ycd", "ybn",
        "ydr", "ydd", "yft", "ypt", "yld", "yed", "ywr", "yvr", "ypdb", "yfd", "mrf",
    };

    /// <summary>The viewer a double-click should open first.</summary>
    public static ViewerKind Suggest(BrowserItem item) =>
        item.Kind == ItemKind.ArchiveFile && TextureExts.Contains(item.Extension) ? ViewerKind.Texture : ViewerKind.Text;

    public static bool HasTextures(BrowserItem item) =>
        item.Kind is ItemKind.ArchiveFile or ItemKind.FileSystemFile && TextureExts.Contains(item.Extension);

    /// <summary>
    /// Loads a resource file: from its archive, or a loose file on disk (e.g. a mod in the mods folder or
    /// a converted file). Loose files are read in the "raw" RSC7 form that OpenIV/CodeWalker export.
    /// </summary>
    public static T LoadResource<T>(BrowserItem item) where T : class, PackedFile, new()
    {
        if (item.Entry != null)
            return RpfFile.GetFile<T>(item.Entry, ReadRaw(item)) ?? throw new InvalidDataException("Dosya okunamadı.");
        var path = item.FileSystemPath ?? throw new InvalidOperationException("Bu öğe bir dosya değil.");
        var data = File.ReadAllBytes(path);
        if (data.Length < 16 || BitConverter.ToUInt32(data, 0) != 0x37435352)
            throw new InvalidDataException("Bu dosya bir kaynak dosyası değil (RSC7 başlığı yok).");
        var file = new T();
        RpfFile.LoadResourceFile(file, data, BitConverter.ToUInt32(data, 4));
        return file;
    }

    /// <summary>Decrypted, decompressed bytes of a file (archive entry or loose file).</summary>
    public static byte[] ReadRaw(BrowserItem item)
    {
        if (item.Kind == ItemKind.FileSystemFile)
            return File.ReadAllBytes(item.FileSystemPath!);
        var entry = item.Entry ?? throw new InvalidOperationException("Bu öğe bir dosya değil.");
        return entry.File.ExtractFile(entry) ?? throw new IOException($"Çıkarılamadı: {entry.Path}\n{entry.File.LastError}");
    }

    // ------------------------------------------------------------------ textures

    /// <summary>Lists the textures of a ytd, or the embedded textures of a ydr/ydd/yft.</summary>
    public static IReadOnlyList<TextureInfo> LoadTextures(BrowserItem item)
    {
        var dicts = new List<TextureDictionary?>();

        switch (item.Extension)
        {
            case "ytd":
                dicts.Add(LoadResource<YtdFile>(item).TextureDict);
                break;
            case "ydr":
                dicts.Add(LoadResource<YdrFile>(item).Drawable?.ShaderGroup?.TextureDictionary);
                break;
            case "ydd":
                var ydd = LoadResource<YddFile>(item);
                if (ydd.Drawables != null) dicts.AddRange(ydd.Drawables.Select(d => d?.ShaderGroup?.TextureDictionary));
                break;
            case "yft":
                dicts.Add(LoadResource<YftFile>(item).Fragment?.Drawable?.ShaderGroup?.TextureDictionary);
                break;
        }

        var result = new List<TextureInfo>();
        foreach (var dict in dicts)
        {
            // (ResourcePointerList64 does not implement enumeration; use its backing array)
            var items = dict?.Textures?.data_items;
            if (items == null) continue;
            foreach (var tex in items)
            {
                if (tex == null) continue;
                result.Add(new TextureInfo(tex.Name ?? $"0x{tex.NameHash:X8}", tex.Width, tex.Height,
                    Math.Max((int)tex.Levels, 1), tex.Format.ToString().Replace("D3DFMT_", ""), tex));
            }
        }
        return result.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Loads a .ytd from disk (exported "raw" RSC7 file, as OpenIV/CodeWalker/this program write it).</summary>
    public static IReadOnlyList<TextureInfo> LoadTexturesFromFile(string path)
    {
        var data = File.ReadAllBytes(path);
        if (data.Length < 16 || BitConverter.ToUInt32(data, 0) != 0x37435352)
            throw new InvalidDataException("Bu dosya bir kaynak dosyası değil (RSC7 başlığı yok).");
        var ytd = new YtdFile();
        RpfFile.LoadResourceFile(ytd, data, BitConverter.ToUInt32(data, 4));
        var items = ytd.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
        return items.Where(t => t != null).Select(tex => new TextureInfo(tex.Name ?? $"0x{tex.NameHash:X8}", tex.Width, tex.Height,
            Math.Max((int)tex.Levels, 1), tex.Format.ToString().Replace("D3DFMT_", ""), tex)).ToList();
    }

    /// <summary>Decodes a mip level to 32-bit BGRA pixels (the layout System.Drawing expects).</summary>
    public static byte[] DecodePixels(TextureInfo tex, int mip, out int width, out int height)
    {
        mip = Math.Clamp(mip, 0, tex.Levels - 1);
        width = Math.Max(1, tex.Width >> mip);
        height = Math.Max(1, tex.Height >> mip);
        return DDSIO.GetPixels(tex.Texture, mip) ?? throw new InvalidDataException("Doku çözülemedi.");
    }

    /// <summary>The texture as a standard .dds file (opens in Photoshop/Paint.NET/GIMP).</summary>
    public static byte[] GetDds(TextureInfo tex) => DDSIO.GetDDSFile(tex.Texture);

    // ------------------------------------------------------------------ text

    /// <summary>
    /// Turns a file into readable text: plain text as-is, binary meta formats (RBF, PSO, ymt, ymap ...)
    /// converted to XML. Returns null when the file is plain binary (show it in the hex viewer instead).
    /// </summary>
    public static TextContent? TryGetText(BrowserItem item, byte[] raw)
    {
        var ext = item.Extension;
        bool isRbf = StartsWith(raw, "RBF0");
        bool isPso;
        using (var ms = new MemoryStream(raw)) isPso = raw.Length > 8 && PsoFile.IsPSO(ms);

        if (item.Entry != null && XmlExts.Contains(ext))
        {
            var xml = MetaXml.GetXml(item.Entry, raw, out _, string.Empty);
            if (!string.IsNullOrEmpty(xml))
            {
                var format = isPso ? MetaFormat.PSO : isRbf ? MetaFormat.RBF : XmlMeta.GetXMLFormat(item.Name.ToLowerInvariant() + ".xml", out _);
                return new TextContent(xml, $"{ext.ToUpperInvariant()} → XML (dönüştürüldü)", ".xml", format);
            }
        }

        if (isRbf)
        {
            var rbf = new RbfFile();
            rbf.Load(raw);
            return new TextContent(RbfXml.GetXml(rbf), "İkili RBF → XML (dönüştürüldü)", ".xml", MetaFormat.RBF);
        }

        if (isPso)
        {
            var pso = new PsoFile();
            pso.Load(raw);
            return new TextContent(PsoXml.GetXml(pso), "İkili PSO → XML (dönüştürüldü)", ".xml", MetaFormat.PSO);
        }

        if (LooksLikeText(raw))
        {
            var text = Encoding.UTF8.GetString(raw);
            if (text.Length > 0 && text[0] == '﻿') text = text[1..];
            return new TextContent(text, "Metin", "." + (ext.Length > 0 ? ext : "txt"));
        }
        return null;
    }

    private static bool StartsWith(byte[] data, string magic) =>
        data.Length >= magic.Length && Encoding.ASCII.GetString(data, 0, magic.Length) == magic;

    private static bool LooksLikeText(byte[] data)
    {
        int n = Math.Min(data.Length, 8192), bad = 0;
        for (int i = 0; i < n; i++)
        {
            byte b = data[i];
            if (b == 0) return false;
            if (b < 9 || (b > 13 && b < 32)) bad++;
        }
        return n == 0 || bad * 100 / n < 2;
    }

    // ------------------------------------------------------------------ hex

    /// <summary>Classic hex dump: offset, 16 bytes, ASCII. Stops after <paramref name="maxBytes"/>.</summary>
    public static string HexDump(byte[] data, int maxBytes = 1 << 20)
    {
        int len = Math.Min(data.Length, maxBytes);
        var sb = new StringBuilder(len / 16 * 78 + 128);
        for (int off = 0; off < len; off += 16)
        {
            sb.Append(off.ToString("X8")).Append("  ");
            for (int i = 0; i < 16; i++)
            {
                if (off + i < len) sb.Append(data[off + i].ToString("X2")).Append(' ');
                else sb.Append("   ");
                if (i == 7) sb.Append(' ');
            }
            sb.Append(' ');
            for (int i = 0; i < 16 && off + i < len; i++)
            {
                byte b = data[off + i];
                sb.Append(b >= 32 && b < 127 ? (char)b : '.');
            }
            sb.AppendLine();
        }
        if (data.Length > len)
            sb.AppendLine($"… ({FileTypes.FormatSize(data.Length)} dosyanın ilk {FileTypes.FormatSize(len)} kısmı gösteriliyor)");
        return sb.ToString();
    }
}
