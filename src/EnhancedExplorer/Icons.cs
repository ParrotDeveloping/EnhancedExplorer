using System.Drawing.Drawing2D;
using EnhancedExplorer.Core;

namespace EnhancedExplorer;

/// <summary>Small icons drawn in code, so the app ships with no image assets.</summary>
internal static class Icons
{
    public const int Folder = 0, Archive = 1, File = 2, Resource = 3, ArchiveFolder = 4, ModsFolder = 5, UpdateFolder = 6,
        DataFolder = 7, Application = 8, Library = 9, Text = 10, Texture = 11, Model = 12, Game = 13, Settings = 14;

    public static ImageList Create(int size)
    {
        var list = new ImageList { ImageSize = new Size(size, size), ColorDepth = ColorDepth.Depth32Bit };
        list.Images.Add(Draw(size, g => FolderShape(g, size, Color.FromArgb(242, 196, 82))));      // Folder
        list.Images.Add(Draw(size, g => ArchiveShape(g, size)));                                    // Archive (.rpf)
        list.Images.Add(Draw(size, g => PageShape(g, size, Color.FromArgb(150, 160, 175), null)));  // File
        list.Images.Add(Draw(size, g => PageShape(g, size, Color.FromArgb(70, 140, 220), null)));   // Resource
        list.Images.Add(Draw(size, g => FolderShape(g, size, Color.FromArgb(214, 176, 100))));      // ArchiveFolder
        list.Images.Add(Draw(size, g => FolderShape(g, size, Color.FromArgb(140, 110, 230))));      // ModsFolder
        list.Images.Add(Draw(size, g => FolderShape(g, size, Color.FromArgb(56, 150, 236))));       // UpdateFolder
        list.Images.Add(Draw(size, g => FolderShape(g, size, Color.FromArgb(70, 180, 170))));       // DataFolder (x64)
        list.Images.Add(Draw(size, g => WindowShape(g, size)));                                     // Application
        list.Images.Add(Draw(size, g => GearPage(g, size, Color.FromArgb(160, 168, 184))));         // Library (.dll/.asi)
        list.Images.Add(Draw(size, g => PageShape(g, size, Color.FromArgb(220, 220, 226), Color.FromArgb(110, 110, 120)))); // Text
        list.Images.Add(Draw(size, g => TextureShape(g, size)));                                    // Texture
        list.Images.Add(Draw(size, g => CubeShape(g, size)));                                       // Model
        list.Images.Add(Draw(size, g => GameShape(g, size)));                                       // Game (root)
        list.Images.Add(Draw(size, g => GearPage(g, size, Color.FromArgb(120, 190, 140))));         // Settings (.ini/.cfg)
        return list;
    }

    public static int For(BrowserItem item)
    {
        switch (item.Kind)
        {
            case ItemKind.FileSystemFolder:
                if (item.DisplayPath.Length == 0) return Game;
                return item.Name.ToLowerInvariant() switch
                {
                    "mods" => ModsFolder,
                    "update" => UpdateFolder,
                    "x64" => DataFolder,
                    _ => Folder,
                };
            case ItemKind.ArchiveDirectory: return ArchiveFolder;
            case ItemKind.Archive: return Archive;
        }
        return item.Extension switch
        {
            "exe" => Application,
            "dll" or "asi" => Library,
            "ini" or "cfg" or "json" => Settings,
            "txt" or "xml" or "meta" or "dat" or "log" or "ymt" or "gxt2" or "rel" => Text,
            "ytd" => Texture,
            "yft" or "ydr" or "ydd" or "ybn" or "ymap" or "ytyp" => Model,
            _ => item.IsResource ? Resource : File,
        };
    }

    private static Bitmap Draw(int size, Action<Graphics> paint)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        paint(g);
        return bmp;
    }

    private static void FolderShape(Graphics g, int s, Color c)
    {
        float u = s / 16f;
        using var dark = new SolidBrush(ControlPaint.Dark(c, 0.15f));
        using var fill = new SolidBrush(c);
        using var top = new SolidBrush(ControlPaint.Light(c, 0.35f));
        g.FillRectangle(dark, 1 * u, 2.5f * u, 6 * u, 3 * u);
        g.FillRectangle(fill, 1 * u, 4.5f * u, 14 * u, 9.5f * u);
        g.FillRectangle(top, 1 * u, 4.5f * u, 14 * u, 1.2f * u);
    }

    private static void ArchiveShape(Graphics g, int s)
    {
        float u = s / 16f;
        using var back = new SolidBrush(Color.FromArgb(40, 110, 200));
        using var fill = new SolidBrush(Color.FromArgb(70, 150, 240));
        using var line = new Pen(Color.FromArgb(220, 235, 250), Math.Max(1, u * 0.9f));
        g.FillRectangle(back, 4.5f * u, 1 * u, 9.5f * u, 12 * u);
        g.FillRectangle(fill, 2 * u, 3 * u, 9.5f * u, 12 * u);
        for (int i = 0; i < 3; i++) g.DrawLine(line, 4 * u, (6.5f + i * 2.5f) * u, 9.5f * u, (6.5f + i * 2.5f) * u);
    }

    private static void PageShape(Graphics g, int s, Color c, Color? lines)
    {
        float u = s / 16f;
        using var fill = new SolidBrush(c);
        using var line = new Pen(lines ?? Color.FromArgb(220, 255, 255, 255), Math.Max(1, u));
        g.FillRectangle(fill, 3 * u, 1 * u, 10 * u, 14 * u);
        for (int i = 0; i < 3; i++) g.DrawLine(line, 5 * u, (5 + i * 3) * u, 11 * u, (5 + i * 3) * u);
    }

    private static void WindowShape(Graphics g, int s)
    {
        float u = s / 16f;
        using var frame = new SolidBrush(Color.FromArgb(70, 120, 190));
        using var body = new SolidBrush(Color.FromArgb(225, 232, 242));
        g.FillRectangle(frame, 1 * u, 2 * u, 14 * u, 12 * u);
        g.FillRectangle(body, 2 * u, 5 * u, 12 * u, 8 * u);
    }

    private static void GearPage(Graphics g, int s, Color c)
    {
        float u = s / 16f;
        using var fill = new SolidBrush(c);
        using var hole = new SolidBrush(Color.FromArgb(245, 245, 245));
        g.FillRectangle(fill, 3 * u, 1 * u, 10 * u, 14 * u);
        g.FillEllipse(hole, 5.5f * u, 5.5f * u, 5 * u, 5 * u);
        g.FillEllipse(fill, 7 * u, 7 * u, 2 * u, 2 * u);
    }

    private static void TextureShape(Graphics g, int s)
    {
        float u = s / 16f;
        using var sky = new SolidBrush(Color.FromArgb(90, 170, 230));
        using var hill = new SolidBrush(Color.FromArgb(80, 180, 100));
        using var sun = new SolidBrush(Color.FromArgb(250, 210, 80));
        g.FillRectangle(sky, 1 * u, 2 * u, 14 * u, 12 * u);
        g.FillEllipse(sun, 9.5f * u, 3.5f * u, 3.5f * u, 3.5f * u);
        g.FillPolygon(hill, new[] { new PointF(1 * u, 14 * u), new PointF(6 * u, 7 * u), new PointF(11 * u, 14 * u) });
    }

    private static void CubeShape(Graphics g, int s)
    {
        float u = s / 16f;
        using var top = new SolidBrush(Color.FromArgb(250, 170, 90));
        using var left = new SolidBrush(Color.FromArgb(220, 120, 50));
        using var right = new SolidBrush(Color.FromArgb(180, 90, 35));
        g.FillPolygon(top, new[] { new PointF(8 * u, 1 * u), new PointF(15 * u, 4.5f * u), new PointF(8 * u, 8 * u), new PointF(1 * u, 4.5f * u) });
        g.FillPolygon(left, new[] { new PointF(1 * u, 4.5f * u), new PointF(8 * u, 8 * u), new PointF(8 * u, 15 * u), new PointF(1 * u, 11.5f * u) });
        g.FillPolygon(right, new[] { new PointF(15 * u, 4.5f * u), new PointF(8 * u, 8 * u), new PointF(8 * u, 15 * u), new PointF(15 * u, 11.5f * u) });
    }

    private static void GameShape(Graphics g, int s)
    {
        float u = s / 16f;
        using var bg = new SolidBrush(Color.FromArgb(30, 140, 90));
        using var fg = new SolidBrush(Color.White);
        using var path = Theme.RoundRect(new RectangleF(1 * u, 1 * u, 14 * u, 14 * u), 3 * u);
        g.FillPath(bg, path);
        using var font = new Font("Segoe UI", 7.5f * u, FontStyle.Bold, GraphicsUnit.Pixel);
        var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("V", font, fg, new RectangleF(0, 0.5f * u, s, s), fmt);
    }
}
