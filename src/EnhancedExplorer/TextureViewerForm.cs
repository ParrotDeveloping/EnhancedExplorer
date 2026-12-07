using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using EnhancedExplorer.Core;

namespace EnhancedExplorer;

/// <summary>
/// Shows the textures of a ytd (or embedded in a ydr/ydd/yft) and exports them as PNG/DDS.
/// In edit mode (replace callback given) a texture can be replaced with a DDS or PNG/JPG/BMP image.
/// </summary>
internal sealed class TextureViewerForm : Form
{
    private IReadOnlyList<TextureInfo> _textures;
    private BrowserItem _item;
    private readonly Func<BrowserItem, string, byte[], Task<BrowserItem?>>? _replace;
    private readonly ListBox _listBox = new();
    private readonly PictureBox _picture = new();
    private readonly Panel _canvas = new();
    private readonly ToolStripComboBox _mipBox = new();
    private readonly ToolStripButton _fitButton = new("Sığdır") { CheckOnClick = true, Checked = true };
    private readonly ToolStripButton _alphaButton = new("Saydamlık") { CheckOnClick = true, Checked = true, ToolTipText = "Alfa kanalını göster / yok say" };
    private readonly ToolStripStatusLabel _info = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private TextureInfo? _current;
    private int _decodeVersion;

    public TextureViewerForm(BrowserItem item, IReadOnlyList<TextureInfo> textures,
        Func<BrowserItem, string, byte[], Task<BrowserItem?>>? replace = null)
    {
        _textures = textures;
        _item = item;
        _replace = replace;
        Text = $"{item.Name} — {textures.Count} doku";
        Width = 1100;
        Height = 720;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        BuildLayout();
        foreach (var t in textures) _listBox.Items.Add(t);
        if (textures.Count > 0) _listBox.SelectedIndex = 0;
    }

    private void BuildLayout()
    {
        var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 2, 6, 2) };
        _mipBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _mipBox.ToolTipText = "Mip seviyesi (küçültülmüş kopyalar)";
        _mipBox.SelectedIndexChanged += async (_, _) => await ShowCurrentAsync();
        _fitButton.CheckedChanged += (_, _) => ApplyZoom();
        _alphaButton.CheckedChanged += async (_, _) => await ShowCurrentAsync();
        var pngButton = new ToolStripButton("PNG kaydet…");
        pngButton.Click += (_, _) => SaveCurrent(png: true);
        var ddsButton = new ToolStripButton("DDS kaydet…");
        ddsButton.Click += (_, _) => SaveCurrent(png: false);
        var allButton = new ToolStripButton("Tümünü dışa aktar…") { ToolTipText = "Bütün dokuları bir klasöre DDS ve PNG olarak kaydet" };
        allButton.Click += async (_, _) => await ExportAllAsync();
        toolbar.Items.AddRange(new ToolStripItem[]
        {
            new ToolStripLabel("Mip:"), _mipBox, _fitButton, _alphaButton, new ToolStripSeparator(),
            pngButton, ddsButton, allButton,
        });
        if (_replace != null)
        {
            var replaceButton = new ToolStripButton("🖌 Dokuyu değiştir…") { ToolTipText = "Seçili dokuyu bir DDS veya PNG/JPG/BMP görüntüsüyle değiştir ve arşive kaydet" };
            replaceButton.Click += async (_, _) => await ReplaceCurrentAsync();
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(replaceButton);
        }

        _listBox.Dock = DockStyle.Fill;
        _listBox.IntegralHeight = false;
        _listBox.BorderStyle = BorderStyle.None;
        _listBox.SelectedIndexChanged += async (_, _) => await SelectTextureAsync();

        _canvas.Dock = DockStyle.Fill;
        _canvas.AutoScroll = true;
        _canvas.BackColor = Color.FromArgb(45, 45, 48);
        _canvas.Resize += (_, _) => ApplyZoom();
        _picture.SizeMode = PictureBoxSizeMode.Zoom;
        _picture.BackColor = Color.Transparent;
        _picture.Paint += PaintCheckerUnderImage;
        _canvas.Controls.Add(_picture);

        var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
        split.Panel1.Controls.Add(_listBox);
        split.Panel2.Controls.Add(_canvas);
        Load += (_, _) => split.SplitterDistance = LogicalToDeviceUnits(260);

        var status = new StatusStrip();
        status.Items.Add(_info);

        Controls.Add(split);
        Controls.Add(toolbar);
        Controls.Add(status);
    }

    private async Task SelectTextureAsync()
    {
        if (_listBox.SelectedItem is not TextureInfo tex) return;
        _current = tex;
        _mipBox.Items.Clear();
        for (int m = 0; m < tex.Levels; m++)
            _mipBox.Items.Add($"{m}  ({Math.Max(1, tex.Width >> m)}×{Math.Max(1, tex.Height >> m)})");
        _mipBox.SelectedIndex = 0; // triggers ShowCurrentAsync
        if (tex.Levels == 0) await ShowCurrentAsync();
    }

    private async Task ShowCurrentAsync()
    {
        var tex = _current;
        if (tex == null) return;
        int mip = Math.Max(0, _mipBox.SelectedIndex);
        bool alpha = _alphaButton.Checked;
        int version = ++_decodeVersion;
        _info.Text = $"{tex.Name} çözülüyor…";
        try
        {
            var bmp = await Task.Run(() => ToBitmap(tex, mip, alpha));
            if (version != _decodeVersion) { bmp.Dispose(); return; } // a newer selection won
            var old = _picture.Image;
            _picture.Image = bmp;
            old?.Dispose();
            ApplyZoom();
            _info.Text = $"{tex.Name}   {tex.Width}×{tex.Height}   {tex.Format}   {tex.Levels} mip   (gösterilen: mip {mip}, {bmp.Width}×{bmp.Height})";
        }
        catch (Exception ex)
        {
            _info.Text = $"{tex.Name}: çözülemedi — {ex.Message}";
        }
    }

    private static Bitmap ToBitmap(TextureInfo tex, int mip, bool alpha)
    {
        var pixels = Viewers.DecodePixels(tex, mip, out int w, out int h);
        if (!alpha)
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, bmp.PixelFormat);
        try
        {
            int rowBytes = w * 4;
            for (int y = 0; y < h && (y + 1) * rowBytes <= pixels.Length; y++)
                Marshal.Copy(pixels, y * rowBytes, data.Scan0 + y * data.Stride, rowBytes);
        }
        finally { bmp.UnlockBits(data); }
        return bmp;
    }

    private void ApplyZoom()
    {
        var img = _picture.Image;
        if (img == null) return;
        var area = _canvas.ClientSize;
        Size size;
        if (_fitButton.Checked)
        {
            double scale = Math.Min((double)area.Width / img.Width, (double)area.Height / img.Height);
            scale = Math.Min(scale, 4); // don't blow tiny textures up into a blur
            size = new Size(Math.Max(1, (int)(img.Width * scale)), Math.Max(1, (int)(img.Height * scale)));
        }
        else size = img.Size;
        _picture.Size = size;
        _picture.Location = new Point(Math.Max(0, (area.Width - size.Width) / 2), Math.Max(0, (area.Height - size.Height) / 2));
    }

    // Checkerboard behind the image so transparent pixels are visible.
    private void PaintCheckerUnderImage(object? sender, PaintEventArgs e)
    {
        if (_picture.Image == null) return;
        int cell = LogicalToDeviceUnits(8);
        using var light = new SolidBrush(Color.FromArgb(200, 200, 200));
        using var dark = new SolidBrush(Color.FromArgb(150, 150, 150));
        var r = _picture.ClientRectangle;
        var state = e.Graphics.Save();
        for (int y = 0; y < r.Height; y += cell)
            for (int x = 0; x < r.Width; x += cell)
                e.Graphics.FillRectangle(((x / cell + y / cell) % 2 == 0) ? light : dark, x, y, cell, cell);
        e.Graphics.Restore(state);
        e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        e.Graphics.DrawImage(_picture.Image, r);
    }

    private void SaveCurrent(bool png)
    {
        if (_current == null) return;
        using var dialog = new SaveFileDialog
        {
            FileName = _current.Name + (png ? ".png" : ".dds"),
            Filter = png ? "PNG resmi|*.png" : "DDS dokusu|*.dds",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            if (png)
            {
                using var bmp = ToBitmap(_current, 0, alpha: true);
                bmp.Save(dialog.FileName, ImageFormat.Png);
            }
            else File.WriteAllBytes(dialog.FileName, Viewers.GetDds(_current));
            _info.Text = "Kaydedildi: " + dialog.FileName;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Kaydedilemedi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task ExportAllAsync()
    {
        using var dialog = new FolderBrowserDialog { Description = "Dokular hangi klasöre kaydedilsin?", UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var dest = dialog.SelectedPath;
        UseWaitCursor = true;
        var failures = new List<string>();
        await Task.Run(() =>
        {
            foreach (var t in _textures)
            {
                try
                {
                    var safe = string.Concat(t.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                    File.WriteAllBytes(Path.Combine(dest, safe + ".dds"), Viewers.GetDds(t));
                    using var bmp = ToBitmap(t, 0, alpha: true);
                    bmp.Save(Path.Combine(dest, safe + ".png"), ImageFormat.Png);
                }
                catch (Exception ex) { failures.Add($"{t.Name}: {ex.Message}"); }
            }
        });
        UseWaitCursor = false;
        var msg = $"{_textures.Count - failures.Count} doku DDS + PNG olarak kaydedildi:\n{dest}";
        if (failures.Count > 0) msg += $"\n\n{failures.Count} hata:\n" + string.Join("\n", failures.Take(10));
        MessageBox.Show(this, msg, "Dışa aktarma", MessageBoxButtons.OK, failures.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }

    private async Task ReplaceCurrentAsync()
    {
        if (_replace == null || _current == null) return;
        var tex = _current;
        using var dialog = new OpenFileDialog
        {
            Title = $"\"{tex.Name}\" yerine konacak görüntü",
            Filter = "Görüntüler (DDS, PNG, JPG, BMP)|*.dds;*.png;*.jpg;*.jpeg;*.bmp|Tüm dosyalar|*.*",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        byte[] dds;
        int w, h;
        string note;
        try
        {
            if (Path.GetExtension(dialog.FileName).Equals(".dds", StringComparison.OrdinalIgnoreCase))
            {
                dds = File.ReadAllBytes(dialog.FileName);
                (w, h) = ReadDdsSize(dds);
                var t = CodeWalker.Utils.DDSIO.GetTexture(dds);
                bool exact = t != null && t.Format == tex.Texture.Format && t.Width == tex.Width && t.Height == tex.Height && t.Levels == tex.Levels;
                note = exact
                    ? "DDS orijinalle aynı biçim, boyut ve mip sayısında: doku arşiv düzeni korunarak (yerinde) değiştirilecek."
                    : $"DDS orijinalden farklı (orijinal: {tex.Width}×{tex.Height} {tex.Format} {tex.Levels} mip). " +
                      "Doku yerinde değiştirilemez; arşivin düzeni değişmek zorunda kalabilir (oyunda çökme riski, program ayrıca soracak).";
            }
            else
            {
                using var src = new Bitmap(dialog.FileName);
                w = src.Width; h = src.Height;
                dds = DdsWriter.FromBgra(ToBgra(src), w, h);
                note = $"Görüntü sıkıştırılmamış dokuya çevrilecek. Orijinal {tex.Format} olduğu için doku yerinde değiştirilemez; " +
                       "arşivin düzeni değişmek zorunda kalır (oyunda çökme riski, program ayrıca soracak).\n" +
                       $"En güvenli yol: görüntüyü Paint.NET/GIMP ile {tex.Width}×{tex.Height}, {tex.Format}, {tex.Levels} mip DDS olarak kaydedip onu seçmek.";
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Görüntü okunamadı: " + ex.Message, "Dokuyu değiştir", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var warnings = new List<string>();
        if (w != tex.Width || h != tex.Height) warnings.Add($"Boyut farklı: yeni {w}×{h}, orijinal {tex.Width}×{tex.Height}.");
        if (!IsPowerOfTwo(w) || !IsPowerOfTwo(h)) warnings.Add("Boyutlar 2'nin kuvveti değil (256, 512, 1024…). Oyunda sorun çıkarabilir.");
        var message = $"\"{tex.Name}\" dokusu {Path.GetFileName(dialog.FileName)} ile değiştirilsin mi?\n\n{note}" +
                      (warnings.Count > 0 ? "\n\nUyarı:\n• " + string.Join("\n• ", warnings) : "");
        if (MessageBox.Show(this, message, "Dokuyu değiştir", MessageBoxButtons.YesNo,
                warnings.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question) != DialogResult.Yes) return;

        UseWaitCursor = true;
        Enabled = false;
        try
        {
            var fresh = await _replace(_item, tex.Name, dds);
            if (fresh == null) return; // the main window already showed the error
            _item = fresh;
            _textures = await Task.Run(() => Viewers.LoadTextures(fresh));
            _listBox.Items.Clear();
            foreach (var t in _textures) _listBox.Items.Add(t);
            var again = _textures.FirstOrDefault(t => t.Name == tex.Name);
            _listBox.SelectedItem = again ?? (_textures.Count > 0 ? _textures[0] : null);
            Text = $"{_item.Name} — {_textures.Count} doku";
        }
        finally
        {
            Enabled = true;
            UseWaitCursor = false;
        }
    }

    private static bool IsPowerOfTwo(int v) => v > 0 && (v & (v - 1)) == 0;

    private static (int w, int h) ReadDdsSize(byte[] dds)
    {
        if (dds.Length < 128 || BitConverter.ToUInt32(dds, 0) != 0x20534444) throw new InvalidDataException("Geçerli bir DDS dosyası değil.");
        return (BitConverter.ToInt32(dds, 16), BitConverter.ToInt32(dds, 12));
    }

    private static byte[] ToBgra(Bitmap src)
    {
        using var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height));
        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = bmp.Width * 4;
            var result = new byte[rowBytes * bmp.Height];
            for (int y = 0; y < bmp.Height; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, result, y * rowBytes, rowBytes);
            return result;
        }
        finally { bmp.UnlockBits(data); }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Close();
        base.OnKeyDown(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _picture.Image?.Dispose();
        base.OnFormClosed(e);
    }
}
