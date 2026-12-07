using System.Windows.Forms.Integration;
using EnhancedExplorer.Core;
using W = System.Windows;
using WC = System.Windows.Controls;
using WI = System.Windows.Input;
using WM = System.Windows.Media;
using WM3 = System.Windows.Media.Media3D;
using WMI = System.Windows.Media.Imaging;

namespace EnhancedExplorer;

/// <summary>
/// 3D model viewer for ydr / ydd / yft: part list with check boxes on the left, an orbit-camera
/// viewport with grid and axes, info and options drawn over the view, textures from the model,
/// from matching .ytd files next to it, or added by hand. Uses WPF 3D (GPU) hosted in WinForms.
/// </summary>
internal sealed class ModelViewerForm : Form
{
    private sealed record TextureSource(string Label, Dictionary<string, TextureInfo> Map);

    private readonly ModelData _model;
    private readonly BrowserItem _item;
    private readonly IReadOnlyList<BrowserItem> _siblings;
    private readonly Func<BrowserItem, IReadOnlyList<BrowserItem>> _getChildren;
    private readonly Action? _showEmbeddedTextures;

    private readonly List<TextureSource> _sources = new();
    private readonly Dictionary<string, WM3.Material> _materials = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(int Part, ModelLod Lod), List<(ModelMesh Mesh, WM3.MeshGeometry3D Geo)>> _geometry = new();

    // WinForms side
    private readonly CheckBox _multi = new();
    private readonly CheckedListBox _parts = new();
    private readonly Label _bigCount = new();

    // WPF side
    private readonly WC.Viewport3D _viewport = new();
    private readonly WM3.PerspectiveCamera _camera = new() { FieldOfView = 45, UpDirection = new WM3.Vector3D(0, 0, 1) };
    private readonly WM3.ModelVisual3D _sceneVisual = new();
    private readonly WM3.ModelVisual3D _gridVisual = new();
    private readonly WM3.DirectionalLight _headLight = new(WM.Color.FromRgb(210, 210, 210), new WM3.Vector3D(-1, -1, -1));
    private readonly WC.TextBlock _stats = new();
    private readonly WC.StackPanel _options = new();
    private readonly WC.StackPanel _textures = new();
    private readonly WC.TextBlock _details = new();
    private readonly WC.Canvas _gizmo = new() { Width = 64, Height = 64 };

    private ModelLod _lod = ModelLod.High;
    private bool _showGeometry = true, _showTextures = true, _showGrid = true, _doubleSided = true;
    private WM3.Point3D _target;
    private double _yaw = -45, _pitch = 22, _distance = 5, _radius = 1;
    private W.Point? _dragStart;
    private bool _panning;
    private int _frames;
    private DateTime _fpsTime = DateTime.Now;
    private double _fps;

    private static readonly WM.Brush Yellow = new WM.SolidColorBrush(WM.Color.FromRgb(255, 214, 64));
    private static readonly WM.Brush White = WM.Brushes.WhiteSmoke;
    private static readonly WM.Brush Gray = new WM.SolidColorBrush(WM.Color.FromRgb(150, 150, 150));
    private static readonly WM.FontFamily Mono = new("Consolas");

    public ModelViewerForm(ModelData model, BrowserItem item, IReadOnlyList<BrowserItem> siblings,
        Func<BrowserItem, IReadOnlyList<BrowserItem>> getChildren, Action? showEmbeddedTextures)
    {
        _model = model;
        _item = item;
        _siblings = siblings;
        _getChildren = getChildren;
        _showEmbeddedTextures = showEmbeddedTextures;

        Text = $"{item.Name} — Model görüntüleyici";
        Width = 1280;
        Height = 780;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5f);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); if (e.KeyCode == Keys.R) ResetCamera(); };

        BuildLeftPanel();
        BuildViewport();
        Shown += async (_, _) => await LoadTexturesAsync();
        FormClosed += (_, _) => WM.CompositionTarget.Rendering -= OnRendering;
    }

    // ---------------------------------------------------------------- left panel

    private void BuildLeftPanel()
    {
        var left = new Panel { Dock = DockStyle.Left, Width = LogicalToDeviceUnits(230), BackColor = Theme.Back };
        _multi.Text = "Çoklu görüntüleme";
        _multi.Checked = true;
        _multi.Dock = DockStyle.Top;
        _multi.Height = LogicalToDeviceUnits(34);
        _multi.Padding = new Padding(LogicalToDeviceUnits(8), 0, 0, 0);
        _multi.Font = new Font("Segoe UI", 11f);
        _multi.BackColor = Theme.Panel;
        _multi.CheckedChanged += (_, _) => { if (!_multi.Checked) KeepOnlySelected(); RebuildScene(); };

        _parts.Dock = DockStyle.Fill;
        _parts.BorderStyle = BorderStyle.None;
        _parts.BackColor = Theme.Back;
        _parts.ForeColor = Theme.Text;
        _parts.CheckOnClick = true;
        _parts.IntegralHeight = false;
        _parts.Font = new Font("Segoe UI", 10f);
        foreach (var p in _model.Parts) _parts.Items.Add(p.Name, true);
        _parts.ItemCheck += (_, e) => BeginInvoke(() => { if (!_multi.Checked && e.NewValue == CheckState.Checked) KeepOnly(e.Index); RebuildScene(); });
        _parts.SelectedIndexChanged += (_, _) => { if (!_multi.Checked && _parts.SelectedIndex >= 0) { KeepOnly(_parts.SelectedIndex); RebuildScene(); } };

        _bigCount.Dock = DockStyle.Bottom;
        _bigCount.Height = LogicalToDeviceUnits(90);
        _bigCount.TextAlign = ContentAlignment.MiddleRight;
        _bigCount.Font = new Font("Segoe UI Light", 48f);
        _bigCount.ForeColor = Theme.Line;
        _bigCount.Padding = new Padding(0, 0, LogicalToDeviceUnits(12), 0);

        Button flat(string text, Action click)
        {
            var b = new Button { Text = text, Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(34), FlatStyle = FlatStyle.Flat, BackColor = Theme.Panel, ForeColor = Theme.Text };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Theme.Hover;
            b.Click += (_, _) => click();
            return b;
        }
        var none = flat("Hiçbirini seçme", () => SetAll(false));
        var all = flat("Tümünü seç", () => SetAll(true));

        left.Controls.Add(_parts);
        left.Controls.Add(_bigCount);
        left.Controls.Add(all);
        left.Controls.Add(none);
        left.Controls.Add(_multi);
        Controls.Add(left);
    }

    private void SetAll(bool on)
    {
        for (int i = 0; i < _parts.Items.Count; i++) _parts.SetItemChecked(i, on);
        RebuildScene();
    }

    private void KeepOnly(int index)
    {
        for (int i = 0; i < _parts.Items.Count; i++)
            if (i != index && _parts.GetItemChecked(i)) _parts.SetItemChecked(i, false);
        if (!_parts.GetItemChecked(index)) _parts.SetItemChecked(index, true);
    }

    private void KeepOnlySelected() => KeepOnly(Math.Max(0, _parts.SelectedIndex >= 0 ? _parts.SelectedIndex : _parts.CheckedIndices.Cast<int>().FirstOrDefault()));

    // ---------------------------------------------------------------- viewport

    private void BuildViewport()
    {
        var root = new WC.Grid
        {
            Background = new WM.LinearGradientBrush(WM.Color.FromRgb(118, 128, 142), WM.Color.FromRgb(28, 30, 34), 90),
            ClipToBounds = true,
        };
        _viewport.Camera = _camera;
        _viewport.Children.Add(new WM3.ModelVisual3D
        {
            Content = new WM3.Model3DGroup { Children = { new WM3.AmbientLight(WM.Color.FromRgb(90, 90, 90)), _headLight } },
        });
        _viewport.Children.Add(_gridVisual);
        _viewport.Children.Add(_sceneVisual);
        root.Children.Add(_viewport);

        // --- overlay: stats (top left)
        var topLeft = new WC.StackPanel { Margin = new W.Thickness(12, 8, 0, 0), HorizontalAlignment = W.HorizontalAlignment.Left, VerticalAlignment = W.VerticalAlignment.Top };
        _stats.FontFamily = Mono; _stats.FontSize = 12.5; _stats.Foreground = Yellow;
        topLeft.Children.Add(_stats);
        var more = Link("[ Ayrıntılar ]", () => _details.Visibility = _details.Visibility == W.Visibility.Visible ? W.Visibility.Collapsed : W.Visibility.Visible);
        more.Margin = new W.Thickness(0, 4, 0, 0);
        topLeft.Children.Add(more);
        _details.FontFamily = Mono; _details.FontSize = 11.5; _details.Foreground = White; _details.Visibility = W.Visibility.Collapsed;
        _details.Background = new WM.SolidColorBrush(WM.Color.FromArgb(150, 0, 0, 0));
        _details.Padding = new W.Thickness(6);
        _details.Margin = new W.Thickness(0, 6, 0, 0);
        topLeft.Children.Add(_details);
        root.Children.Add(topLeft);

        // --- overlay: options (top right)
        var topRight = new WC.StackPanel { Margin = new W.Thickness(0, 8, 12, 0), HorizontalAlignment = W.HorizontalAlignment.Right, VerticalAlignment = W.VerticalAlignment.Top };
        var help = Link("Yardım için tıklayın", ShowHelp);
        help.HorizontalAlignment = W.HorizontalAlignment.Right;
        help.Foreground = Gray;
        topRight.Children.Add(help);
        _options.Margin = new W.Thickness(0, 12, 0, 0);
        topRight.Children.Add(_options);
        root.Children.Add(topRight);

        // --- overlay: textures (bottom right)
        _textures.Margin = new W.Thickness(0, 0, 12, 10);
        _textures.HorizontalAlignment = W.HorizontalAlignment.Right;
        _textures.VerticalAlignment = W.VerticalAlignment.Bottom;
        root.Children.Add(_textures);

        // --- overlay: axis gizmo (bottom left)
        _gizmo.Margin = new W.Thickness(10, 0, 0, 8);
        _gizmo.HorizontalAlignment = W.HorizontalAlignment.Left;
        _gizmo.VerticalAlignment = W.VerticalAlignment.Bottom;
        root.Children.Add(_gizmo);

        root.MouseDown += OnMouseDown;
        root.MouseMove += OnMouseMove;
        root.MouseUp += (_, _) => { _dragStart = null; root.ReleaseMouseCapture(); };
        root.MouseWheel += (_, e) => { _distance *= Math.Pow(0.88, e.Delta / 120.0); _distance = Math.Clamp(_distance, _radius * 0.05, _radius * 60); UpdateCamera(); };

        var host = new ElementHost { Dock = DockStyle.Fill, Child = root };
        Controls.Add(host);
        host.BringToFront();

        WM.CompositionTarget.Rendering += OnRendering;
        BuildOptions();
        BuildTextureOverlay();
        RebuildScene();
        ResetCamera();
    }

    private WC.TextBlock Link(string text, Action click)
    {
        var t = new WC.TextBlock { Text = text, FontFamily = Mono, FontSize = 12.5, Foreground = White, Cursor = WI.Cursors.Hand };
        t.MouseEnter += (_, _) => t.TextDecorations = W.TextDecorations.Underline;
        t.MouseLeave += (_, _) => t.TextDecorations = null;
        t.MouseLeftButtonDown += (_, e) => { e.Handled = true; click(); };
        return t;
    }

    private void BuildOptions()
    {
        _options.Children.Clear();
        WC.TextBlock option(string label, string value, Action click)
        {
            var t = new WC.TextBlock { FontFamily = Mono, FontSize = 12.5, HorizontalAlignment = W.HorizontalAlignment.Right, Cursor = WI.Cursors.Hand };
            t.Inlines.Add(new W.Documents.Run(label + ": ") { Foreground = Yellow });
            t.Inlines.Add(new W.Documents.Run(value) { Foreground = White });
            t.MouseLeftButtonDown += (_, e) => { e.Handled = true; click(); BuildOptions(); };
            return t;
        }
        string onOff(bool b) => b ? "Açık" : "Kapalı";
        _options.Children.Add(option("Kamera modu", "Çevresinde", ResetCamera));
        _options.Children.Add(option("Izgara", onOff(_showGrid), () => { _showGrid = !_showGrid; BuildGrid(); }));
        _options.Children.Add(new WC.TextBlock { Height = 10 });
        _options.Children.Add(option("Geometri", onOff(_showGeometry), () => { _showGeometry = !_showGeometry; RebuildScene(); }));
        _options.Children.Add(option("Dokular", onOff(_showTextures), () => { _showTextures = !_showTextures; RebuildScene(); }));
        _options.Children.Add(option("Arka yüzler", onOff(_doubleSided), () => { _doubleSided = !_doubleSided; RebuildScene(); }));
        _options.Children.Add(option("Ayrıntı düzeyi", LodName(_lod), () => { _lod = (ModelLod)(((int)_lod + 1) % 4); RebuildScene(); }));
    }

    private static string LodName(ModelLod lod) => lod switch
    {
        ModelLod.High => "Yüksek", ModelLod.Medium => "Orta", ModelLod.Low => "Düşük", _ => "Çok düşük",
    };

    private void BuildTextureOverlay()
    {
        _textures.Children.Clear();
        var title = new WC.TextBlock { Text = "Kullanılan dokular:", FontFamily = Mono, FontSize = 12.5, Foreground = Yellow, HorizontalAlignment = W.HorizontalAlignment.Right };
        _textures.Children.Add(title);
        var add = Link("[+] Doku ekle", ShowAddTextureMenu);
        add.HorizontalAlignment = W.HorizontalAlignment.Right;
        _textures.Children.Add(add);
        foreach (var s in _sources)
            _textures.Children.Add(new WC.TextBlock { Text = s.Label, FontFamily = Mono, FontSize = 12.5, Foreground = Yellow, HorizontalAlignment = W.HorizontalAlignment.Right, ToolTip = $"{s.Map.Count} doku" });
        int missing = _model.TextureNames.Count(n => !_sources.Any(s => s.Map.ContainsKey(n)));
        if (missing > 0)
            _textures.Children.Add(new WC.TextBlock { Text = $"({missing} doku bulunamadı)", FontFamily = Mono, FontSize = 11.5, Foreground = Gray, HorizontalAlignment = W.HorizontalAlignment.Right });
        if (_model.EmbeddedTextures.Count > 0)
        {
            var view = Link("[ Gömülü dokuları gör ]", () => _showEmbeddedTextures?.Invoke());
            view.HorizontalAlignment = W.HorizontalAlignment.Right;
            _textures.Children.Add(view);
            var export = Link("[ Gömülü dokuları dışa aktar ]", ExportEmbedded);
            export.HorizontalAlignment = W.HorizontalAlignment.Right;
            _textures.Children.Add(export);
        }
    }

    // ---------------------------------------------------------------- scene

    private void RebuildScene()
    {
        var group = new WM3.Model3DGroup();
        int polys = 0, verts = 0;
        var details = new System.Text.StringBuilder();
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;

        for (int i = 0; i < _model.Parts.Count; i++)
        {
            if (i >= _parts.Items.Count || !_parts.GetItemChecked(i)) continue;
            var meshes = GetGeometry(i, _lod);
            details.AppendLine(_model.Parts[i].Name);
            foreach (var (mesh, geo) in meshes)
            {
                polys += mesh.TriangleCount;
                verts += mesh.VertexCount;
                var b = geo.Bounds;
                if (!b.IsEmpty)
                {
                    minX = Math.Min(minX, b.X); minY = Math.Min(minY, b.Y); minZ = Math.Min(minZ, b.Z);
                    maxX = Math.Max(maxX, b.X + b.SizeX); maxY = Math.Max(maxY, b.Y + b.SizeY); maxZ = Math.Max(maxZ, b.Z + b.SizeZ);
                }
                details.AppendLine($"  {mesh.TriangleCount,6} üçgen  {mesh.DiffuseTexture ?? "(doku yok)"}");
                if (!_showGeometry) continue;
                var material = MaterialFor(mesh.DiffuseTexture);
                group.Children.Add(new WM3.GeometryModel3D(geo, material) { BackMaterial = _doubleSided ? material : null });
            }
        }
        _sceneVisual.Content = group;
        _bigCount.Text = _parts.CheckedItems.Count.ToString();
        _stats.Tag = (polys, verts);
        _details.Text = details.ToString().TrimEnd();
        UpdateStats();

        if (minX <= maxX)
        {
            var newTarget = new WM3.Point3D((minX + maxX) / 2, (minY + maxY) / 2, (minZ + maxZ) / 2);
            var newRadius = Math.Max(0.1, Math.Sqrt(Math.Pow(maxX - minX, 2) + Math.Pow(maxY - minY, 2) + Math.Pow(maxZ - minZ, 2)) / 2);
            bool first = _radius == 1 && _distance == 5;
            if (first || Math.Abs(newRadius - _radius) / _radius > 0.5)
            {
                _target = newTarget;
                _radius = newRadius;
                if (first) ResetCamera();
            }
        }
        BuildGrid();
    }

    private List<(ModelMesh, WM3.MeshGeometry3D)> GetGeometry(int part, ModelLod lod)
    {
        if (_geometry.TryGetValue((part, lod), out var cached)) return cached;
        var list = new List<(ModelMesh, WM3.MeshGeometry3D)>();
        foreach (var mesh in _model.Parts[part].Meshes(lod))
        {
            var geo = new WM3.MeshGeometry3D();
            int n = mesh.VertexCount;
            var pos = new WM3.Point3DCollection(n);
            var nrm = new WM3.Vector3DCollection(n);
            var uv = new WM.PointCollection(n);
            for (int v = 0; v < n; v++)
            {
                pos.Add(new WM3.Point3D(mesh.Positions[v * 3], mesh.Positions[v * 3 + 1], mesh.Positions[v * 3 + 2]));
                nrm.Add(new WM3.Vector3D(mesh.Normals[v * 3], mesh.Normals[v * 3 + 1], mesh.Normals[v * 3 + 2]));
                uv.Add(new W.Point(mesh.TexCoords[v * 2], mesh.TexCoords[v * 2 + 1]));
            }
            // GTA's model space is right-handed with Z up like WPF's, so the index order is used as is
            var idx = new WM.Int32Collection(mesh.Indices);
            geo.Positions = pos; geo.Normals = nrm; geo.TextureCoordinates = uv; geo.TriangleIndices = idx;
            geo.Freeze();
            list.Add((mesh, geo));
        }
        _geometry[(part, lod)] = list;
        return list;
    }

    private static readonly WM3.Material Untextured = Freeze(new WM3.MaterialGroup
    {
        Children = { new WM3.DiffuseMaterial(new WM.SolidColorBrush(WM.Color.FromRgb(255, 140, 0))), new WM3.SpecularMaterial(new WM.SolidColorBrush(WM.Color.FromRgb(60, 60, 60)), 20) },
    });

    private static WM3.Material Freeze(WM3.Material m) { m.Freeze(); return m; }

    private WM3.Material MaterialFor(string? texture)
    {
        if (!_showTextures || texture == null) return Untextured;
        return _materials.TryGetValue(texture, out var m) ? m : Untextured;
    }

    // ---------------------------------------------------------------- textures

    private async Task LoadTexturesAsync()
    {
        if (_model.EmbeddedTextures.Count > 0)
            _sources.Add(new TextureSource(_item.Name, new Dictionary<string, TextureInfo>(_model.EmbeddedTextures, StringComparer.OrdinalIgnoreCase)));

        // matching .ytd files next to the model (or in a folder named like it, as for ped components)
        var used = new HashSet<string>(_model.TextureNames, StringComparer.OrdinalIgnoreCase);
        var baseName = Path.GetFileNameWithoutExtension(_item.Name);
        var baseNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { baseName, baseName.Replace("_hi", ""), baseName.Replace("_hi", "") + "+hi" };
        var candidates = new List<BrowserItem>();
        await Task.Run(() =>
        {
            foreach (var s in _siblings)
            {
                if (s.Extension == "ytd" && s.Kind is ItemKind.ArchiveFile or ItemKind.FileSystemFile)
                {
                    var n = Path.GetFileNameWithoutExtension(s.Name);
                    if (baseNames.Contains(n) || used.Contains(n)) candidates.Add(s);
                }
                else if (s.Kind == ItemKind.ArchiveDirectory && baseNames.Contains(s.Name))
                {
                    try
                    {
                        candidates.AddRange(_getChildren(s).Where(c => c.Extension == "ytd" && used.Contains(Path.GetFileNameWithoutExtension(c.Name))));
                    }
                    catch { /* folder unreadable: skip */ }
                }
            }
        });
        foreach (var ytd in candidates.Take(40)) await AddTextureSourceAsync(ytd.Name, () => Viewers.LoadTextures(ytd), rebuild: false);
        await BuildMaterialsAsync();
    }

    private async Task AddTextureSourceAsync(string label, Func<IReadOnlyList<TextureInfo>> load, bool rebuild = true)
    {
        try
        {
            var list = await Task.Run(load);
            var map = new Dictionary<string, TextureInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in list) map[t.Name] = t;
            _sources.RemoveAll(s => s.Label == label);
            _sources.Add(new TextureSource(label, map));
        }
        catch (Exception ex)
        {
            if (rebuild) MessageBox.Show(this, ex.Message, "Doku yüklenemedi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        if (rebuild) await BuildMaterialsAsync();
    }

    /// <summary>Decodes every texture the model uses (from the first source that has it) into WPF materials.</summary>
    private async Task BuildMaterialsAsync()
    {
        var wanted = _model.TextureNames
            .Where(n => !_materials.ContainsKey(n))
            .Select(n => (Name: n, Tex: _sources.Select(s => s.Map.GetValueOrDefault(n)).FirstOrDefault(t => t != null)))
            .Where(x => x.Tex != null).ToList();
        var made = await Task.Run(() =>
        {
            var result = new List<(string, WM3.Material)>();
            foreach (var (name, tex) in wanted)
            {
                try
                {
                    int mip = 0;
                    while (mip < tex!.Levels - 1 && (tex.Width >> mip) > 1024) mip++;
                    var px = Viewers.DecodePixels(tex, mip, out int w, out int h);
                    var bmp = WMI.BitmapSource.Create(w, h, 96, 96, WM.PixelFormats.Bgra32, null, px, w * 4);
                    bmp.Freeze();
                    var brush = new WM.ImageBrush(bmp) { TileMode = WM.TileMode.Tile, ViewportUnits = WM.BrushMappingMode.Absolute, Viewport = new W.Rect(0, 0, 1, 1) };
                    brush.Freeze();
                    var mat = new WM3.DiffuseMaterial(brush);
                    mat.Freeze();
                    result.Add((name, mat));
                }
                catch { /* undecodable format: stays orange */ }
            }
            return result;
        });
        foreach (var (name, mat) in made) _materials[name] = mat;
        BuildTextureOverlay();
        RebuildScene();
    }

    private void ShowAddTextureMenu()
    {
        var menu = new ContextMenuStrip { Renderer = Theme.CreateRenderer() };
        var ytds = _siblings.Where(s => s.Extension == "ytd" && s.Kind is ItemKind.ArchiveFile or ItemKind.FileSystemFile).Take(200).ToList();
        if (ytds.Count > 0)
        {
            var header = new ToolStripMenuItem("Bu klasördeki .ytd dosyaları") { Enabled = false };
            menu.Items.Add(header);
            foreach (var y in ytds)
            {
                var item = y;
                menu.Items.Add(item.Name, null, async (_, _) => await AddTextureSourceAsync(item.Name, () => Viewers.LoadTextures(item)));
            }
            menu.Items.Add(new ToolStripSeparator());
        }
        menu.Items.Add("Bilgisayardan .ytd seç…", null, async (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "Doku sözlüğü (*.ytd)|*.ytd", Title = "Doku sözlüğü seç" };
            if (dialog.ShowDialog(this) == DialogResult.OK)
                await AddTextureSourceAsync(Path.GetFileName(dialog.FileName), () => Viewers.LoadTexturesFromFile(dialog.FileName));
        });
        menu.Show(Cursor.Position);
    }

    private void ExportEmbedded()
    {
        using var dialog = new FolderBrowserDialog { Description = "Gömülü dokular nereye çıkarılsın? (DDS)", UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        int n = 0;
        foreach (var t in _model.EmbeddedTextures.Values)
        {
            try { File.WriteAllBytes(Path.Combine(dialog.SelectedPath, t.Name + ".dds"), Viewers.GetDds(t)); n++; }
            catch { /* skip */ }
        }
        MessageBox.Show(this, $"{n} doku çıkarıldı:\n{dialog.SelectedPath}", "Dışa aktar", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ---------------------------------------------------------------- grid, camera, input

    private void BuildGrid()
    {
        if (!_showGrid) { _gridVisual.Content = null; return; }
        double extent = Math.Max(10, Math.Ceiling(_radius * 8 / 5) * 5);
        double step = extent > 60 ? 5 : 1;
        double w = Math.Max(0.004, _radius * 0.004);
        var grid = new WM3.MeshGeometry3D();
        var axisX = new WM3.MeshGeometry3D();
        var axisY = new WM3.MeshGeometry3D();
        for (double v = -extent; v <= extent + 1e-6; v += step)
        {
            if (Math.Abs(v) < 1e-6) continue;
            AddQuad(grid, new WM3.Point3D(-extent, v, 0), new WM3.Point3D(extent, v, 0), w);
            AddQuad(grid, new WM3.Point3D(v, -extent, 0), new WM3.Point3D(v, extent, 0), w);
        }
        AddQuad(axisX, new WM3.Point3D(-extent * 3, 0, 0), new WM3.Point3D(extent * 3, 0, 0), w * 1.5);
        AddQuad(axisY, new WM3.Point3D(0, -extent * 3, 0), new WM3.Point3D(0, extent * 3, 0), w * 1.5);
        var group = new WM3.Model3DGroup();
        group.Children.Add(Line(grid, WM.Color.FromArgb(150, 30, 33, 38)));
        group.Children.Add(Line(axisX, WM.Color.FromRgb(200, 40, 40)));
        group.Children.Add(Line(axisY, WM.Color.FromRgb(40, 170, 60)));
        _gridVisual.Content = group;
    }

    private static WM3.GeometryModel3D Line(WM3.MeshGeometry3D geo, WM.Color color)
    {
        var m = new WM3.MaterialGroup { Children = { new WM3.DiffuseMaterial(new WM.SolidColorBrush(WM.Color.FromArgb(color.A, 0, 0, 0))), new WM3.EmissiveMaterial(new WM.SolidColorBrush(color)) } };
        geo.Freeze();
        return new WM3.GeometryModel3D(geo, m) { BackMaterial = m };
    }

    private static void AddQuad(WM3.MeshGeometry3D mesh, WM3.Point3D a, WM3.Point3D b, double width)
    {
        var dir = b - a;
        var side = WM3.Vector3D.CrossProduct(dir, new WM3.Vector3D(0, 0, 1));
        side.Normalize();
        side *= width / 2;
        int i = mesh.Positions.Count;
        mesh.Positions.Add(a - side); mesh.Positions.Add(a + side); mesh.Positions.Add(b + side); mesh.Positions.Add(b - side);
        mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i + 1); mesh.TriangleIndices.Add(i + 2);
        mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i + 2); mesh.TriangleIndices.Add(i + 3);
    }

    private void ResetCamera()
    {
        _yaw = -50;
        _pitch = 20;
        _distance = _radius * 3.2;
        UpdateCamera();
    }

    private void UpdateCamera()
    {
        double y = _yaw * Math.PI / 180, p = _pitch * Math.PI / 180;
        var offset = new WM3.Vector3D(Math.Cos(p) * Math.Cos(y), Math.Cos(p) * Math.Sin(y), Math.Sin(p)) * _distance;
        _camera.Position = _target + offset;
        _camera.LookDirection = -offset;
        _camera.NearPlaneDistance = Math.Max(0.005, _distance * 0.01);
        _camera.FarPlaneDistance = _distance * 200 + _radius * 50;
        _headLight.Direction = -offset + new WM3.Vector3D(0, 0, -_distance * 0.5);
        DrawGizmo();
    }

    private void OnMouseDown(object sender, WI.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && e.ChangedButton == WI.MouseButton.Left) { ResetCamera(); return; }
        _dragStart = e.GetPosition((W.IInputElement)sender);
        _panning = e.ChangedButton != WI.MouseButton.Left;
        ((W.UIElement)sender).CaptureMouse();
    }

    private void OnMouseMove(object sender, WI.MouseEventArgs e)
    {
        if (_dragStart is not W.Point start) return;
        var pos = e.GetPosition((W.IInputElement)sender);
        var d = pos - start;
        _dragStart = pos;
        if (_panning)
        {
            var look = _camera.LookDirection; look.Normalize();
            var right = WM3.Vector3D.CrossProduct(look, new WM3.Vector3D(0, 0, 1)); right.Normalize();
            var up = WM3.Vector3D.CrossProduct(right, look);
            double scale = _distance * 0.0018;
            _target += (-right * d.X + up * d.Y) * scale;
        }
        else
        {
            _yaw -= d.X * 0.4;
            _pitch = Math.Clamp(_pitch + d.Y * 0.4, -89, 89);
        }
        UpdateCamera();
    }

    private void DrawGizmo()
    {
        _gizmo.Children.Clear();
        var look = _camera.LookDirection; look.Normalize();
        var right = WM3.Vector3D.CrossProduct(look, new WM3.Vector3D(0, 0, 1)); right.Normalize();
        var up = WM3.Vector3D.CrossProduct(right, look);
        void axis(WM3.Vector3D a, WM.Color c, string label)
        {
            double x = WM3.Vector3D.DotProduct(a, right) * 22, y = -WM3.Vector3D.DotProduct(a, up) * 22;
            var brush = new WM.SolidColorBrush(c);
            _gizmo.Children.Add(new W.Shapes.Line { X1 = 32, Y1 = 32, X2 = 32 + x, Y2 = 32 + y, Stroke = brush, StrokeThickness = 2 });
            var t = new WC.TextBlock { Text = label, Foreground = brush, FontFamily = Mono, FontSize = 11 };
            WC.Canvas.SetLeft(t, 32 + x * 1.25 - 3); WC.Canvas.SetTop(t, 32 + y * 1.25 - 8);
            _gizmo.Children.Add(t);
        }
        axis(new WM3.Vector3D(1, 0, 0), WM.Color.FromRgb(230, 60, 60), "x");
        axis(new WM3.Vector3D(0, 1, 0), WM.Color.FromRgb(60, 200, 80), "y");
        axis(new WM3.Vector3D(0, 0, 1), WM.Color.FromRgb(70, 120, 255), "z");
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        _frames++;
        var now = DateTime.Now;
        if ((now - _fpsTime).TotalSeconds >= 0.5)
        {
            _fps = _frames / (now - _fpsTime).TotalSeconds;
            _frames = 0;
            _fpsTime = now;
            UpdateStats();
        }
    }

    private void UpdateStats()
    {
        var (polys, verts) = _stats.Tag is ValueTuple<int, int> t ? t : (0, 0);
        _stats.Text = $"FPS: {_fps:0.00}\nÇokgen: {polys:N0}\nKöşe: {verts:N0}";
    }

    private void ShowHelp() => MessageBox.Show(this,
        "Sol tık + sürükle: modelin etrafında döndür\n" +
        "Sağ / orta tık + sürükle: kaydır\n" +
        "Fare tekerleği: yakınlaştır / uzaklaştır\n" +
        "Çift tık veya R: kamerayı sıfırla\n" +
        "Esc: kapat\n\n" +
        "Sağ üstteki ayarlara tıklayarak ızgara, geometri, dokular, arka yüzler ve ayrıntı düzeyi değiştirilir.\n" +
        "Dokular modelin içinden ve yanındaki aynı adlı .ytd dosyalarından otomatik yüklenir; \"[+] Doku ekle\" ile başka bir .ytd eklenebilir.\n" +
        "Dokusu bulunamayan parçalar turuncu görünür.",
        "Model görüntüleyici", MessageBoxButtons.OK, MessageBoxIcon.Information);
}
