namespace EnhancedExplorer.Core;

/// <summary>
/// Builds an uncompressed 32-bit DDS (A8R8G8B8 / DXGI B8G8R8A8) with a full mip chain from BGRA pixels.
/// Used to replace textures with PNG images: no DXT encoder needed, the game reads this format natively.
/// The trade-off is size: about 4x a DXT5 texture of the same dimensions.
/// </summary>
public static class DdsWriter
{
    public static byte[] FromBgra(byte[] bgra, int width, int height, bool generateMips = true)
    {
        if (bgra.Length < width * height * 4) throw new ArgumentException("Piksel verisi boyuta uymuyor.");

        var levels = new List<(byte[] data, int w, int h)> { (bgra, width, height) };
        if (generateMips)
        {
            while (levels[^1].w > 1 || levels[^1].h > 1)
                levels.Add(Downsample(levels[^1].data, levels[^1].w, levels[^1].h));
        }

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(0x20534444u);           // "DDS "
        bw.Write(124u);                  // header size
        bw.Write(0x1u | 0x2u | 0x4u | 0x8u | 0x1000u | (levels.Count > 1 ? 0x20000u : 0u)); // CAPS|HEIGHT|WIDTH|PITCH|PIXELFORMAT|MIPMAPCOUNT
        bw.Write((uint)height);
        bw.Write((uint)width);
        bw.Write((uint)(width * 4));     // pitch
        bw.Write(0u);                    // depth
        bw.Write((uint)levels.Count);    // mip count
        for (int i = 0; i < 11; i++) bw.Write(0u);
        // pixel format
        bw.Write(32u);                   // size
        bw.Write(0x40u | 0x1u);          // RGB | ALPHAPIXELS
        bw.Write(0u);                    // fourCC
        bw.Write(32u);                   // bits per pixel
        bw.Write(0x00FF0000u);           // R mask
        bw.Write(0x0000FF00u);           // G mask
        bw.Write(0x000000FFu);           // B mask
        bw.Write(0xFF000000u);           // A mask
        bw.Write(0x1000u | (levels.Count > 1 ? 0x400000u | 0x8u : 0u)); // caps: TEXTURE | MIPMAP | COMPLEX
        bw.Write(0u); bw.Write(0u); bw.Write(0u); bw.Write(0u);         // caps2..4, reserved2
        foreach (var (data, w, h) in levels) bw.Write(data, 0, w * h * 4);
        return ms.ToArray();
    }

    // 2x2 box filter (handles odd sizes by clamping).
    private static (byte[] data, int w, int h) Downsample(byte[] src, int w, int h)
    {
        int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
        var dst = new byte[nw * nh * 4];
        for (int y = 0; y < nh; y++)
        {
            int y0 = Math.Min(y * 2, h - 1), y1 = Math.Min(y * 2 + 1, h - 1);
            for (int x = 0; x < nw; x++)
            {
                int x0 = Math.Min(x * 2, w - 1), x1 = Math.Min(x * 2 + 1, w - 1);
                for (int c = 0; c < 4; c++)
                {
                    int sum = src[(y0 * w + x0) * 4 + c] + src[(y0 * w + x1) * 4 + c]
                            + src[(y1 * w + x0) * 4 + c] + src[(y1 * w + x1) * 4 + c];
                    dst[(y * nw + x) * 4 + c] = (byte)((sum + 2) / 4);
                }
            }
        }
        return (dst, nw, nh);
    }
}
