using CodeWalker.GameFiles;
using CodeWalker.Utils;

namespace EnhancedExplorer.Core;

/// <summary>
/// Replaces a texture's pixel bytes inside a resource (ytd, or textures embedded in ydr/ydd/yft)
/// without rebuilding the resource. The resource's internal layout, page sizes and flags stay
/// identical, so the result is recompressed into the original slot whenever possible.
/// Requires the new DDS to match the original exactly in format, width, height and mip count.
/// </summary>
public static class TexturePatcher
{
    /// <summary>Returns the new resource file bytes (with RSC7 header), or null with a reason when a pixel patch is not possible.</summary>
    public static byte[]? Patch(BrowserItem item, string textureName, byte[] dds, out string? reason)
    {
        reason = null;
        if (item.Entry is not RpfResourceFileEntry entry) { reason = "kaynak dosyası değil"; return null; }

        var original = Viewers.LoadTextures(item).FirstOrDefault(t => string.Equals(t.Name, textureName, StringComparison.OrdinalIgnoreCase));
        if (original == null) { reason = $"\"{textureName}\" dokusu bulunamadı"; return null; }

        Texture replacement;
        try { replacement = DDSIO.GetTexture(dds) ?? throw new InvalidDataException("DDS okunamadı"); }
        catch (Exception ex) { reason = "DDS okunamadı: " + ex.Message; return null; }

        var tex = original.Texture;
        if (replacement.Format != tex.Format || replacement.Width != tex.Width || replacement.Height != tex.Height || replacement.Levels != tex.Levels)
        {
            reason = $"yeni doku orijinalle aynı değil (orijinal: {tex.Width}×{tex.Height} {Fmt(tex.Format)} {tex.Levels} mip; " +
                     $"yeni: {replacement.Width}×{replacement.Height} {Fmt(replacement.Format)} {replacement.Levels} mip)";
            return null;
        }

        var oldData = tex.Data?.FullData;
        var newData = replacement.Data?.FullData;
        if (oldData == null || newData == null || newData.Length < oldData.Length)
        {
            reason = "doku verisinin uzunluğu orijinalle uyuşmuyor";
            return null;
        }

        // raw resource = system pages followed by graphics pages; pointers are 0x5xxxxxxx (system) / 0x6xxxxxxx (graphics)
        var raw = Viewers.ReadRaw(item);
        long pos = ResolvePointer(tex.DataPointer, entry.SystemSize);
        if (pos < 0 || pos + oldData.Length > raw.Length || !raw.AsSpan((int)pos, oldData.Length).SequenceEqual(oldData))
        {
            reason = "doku verisinin dosyadaki yeri doğrulanamadı";
            return null;
        }

        Buffer.BlockCopy(newData, 0, raw, (int)pos, oldData.Length);
        var compressed = InPlaceWriter.DeflateBest(raw);
        return ResourceBuilder.AddResourceHeader(entry, compressed); // same version and page flags as the original
    }

    private static long ResolvePointer(ulong pointer, int systemSize)
    {
        if ((pointer & 0xF0000000) == 0x50000000) return (long)(pointer & 0x0FFFFFFF);
        if ((pointer & 0xF0000000) == 0x60000000) return systemSize + (long)(pointer & 0x0FFFFFFF);
        return -1;
    }

    private static string Fmt(TextureFormat f) => f.ToString().Replace("D3DFMT_", "");
}
