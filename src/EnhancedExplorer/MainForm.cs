using EnhancedExplorer.Core;

namespace EnhancedExplorer;

/// <summary>
/// Explorer window: folder/archive tree on the left, contents on the right (grouped by type).
/// Browsing, viewing and export never modify the game; editing lives in MainForm.Edit.cs
/// and only works while "Düzenleme modu" is on.
/// </summary>
internal sealed partial class MainForm : Form
{
    private const string PlaceholderTag = "__placeholder__";
    private const string AppVersion = "0.8.0";

    private readonly AppSettings _settings = AppSettings.Load();
    private GameSession? _session;

    private readonly TreeView _tree = new();
    private readonly ListView _list = new();
    private readonly BreadcrumbBar _address = new();
    private readonly SearchBox _searchBox = new();
    private TextBox _search => _searchBox.Box;
    private readonly RoundIconButton _backButton = new("", "Geri (Alt+Sol)");
    private readonly RoundIconButton _forwardButton = new("", "İleri (Alt+Sağ)");
    private readonly ToolStripStatusLabel _status = new();
    private readonly ToolStripStatusLabel _count = new();
    private readonly ToolStripStatusLabel _selection = new();
    private readonly ToolStripStatusLabel _modsLabel = new();
    private readonly ToolStripButton _exportButton = new();
    private ImageList _icons = null!;

    private IReadOnlyList<BrowserItem> _children = Array.Empty<BrowserItem>();
    private List<BrowserItem> _visible = new();
    private List<ListRow> _rows = new();
    private readonly HashSet<string> _collapsedGroups = new(StringComparer.OrdinalIgnoreCase);
    private BrowserItem? _current;
    private int _sortColumn;
    private bool _sortDescending;
    private bool _busy;
    private int _hoverRow = -1;

    private readonly List<string> _history = new();
    private int _historyIndex = -1;
    private bool _navigatingHistory;

    /// <summary>A list row: either a group header ("Klasör (7)") or an item.</summary>
    private sealed record ListRow(BrowserItem? Item, string? Group = null, int Count = 0, bool Collapsed = false)
    {
        public bool IsHeader => Item == null;
    }

    public MainForm()
    {
        Text = "Enhanced Explorer";
        Width = 1240;
        Height = 780;
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);
        BuildLayout();
        Shown += async (_, _) =>
        {
            _ = UpdateUi.CheckAsync(this, _settings, manual: false); // background, at most once a day
            await StartAsync();
        };
        KeyDown += OnFormKeyDown;
    }

    // ---------------------------------------------------------------- layout

    private Image G(string glyph, Color? color = null) => Theme.Glyph(glyph, LogicalToDeviceUnits(16), color ?? Theme.Text);

    private void BuildLayout()
    {
        int iconSize = LogicalToDeviceUnits(16);
        _icons = Icons.Create(iconSize);
        var renderer = Theme.CreateRenderer();

        // --- navigation bar: back / forward, path, edit mode, search
        var nav = new Panel { Dock = DockStyle.Top, Height = LogicalToDeviceUnits(44), BackColor = Theme.Panel, Padding = new Padding(LogicalToDeviceUnits(8)) };
        _backButton.Enabled = _forwardButton.Enabled = false;
        _backButton.Click += async (_, _) => await GoHistoryAsync(-1);
        _forwardButton.Click += async (_, _) => await GoHistoryAsync(+1);
        _address.Font = new Font("Segoe UI", 9.5f);
        _address.RootIcon = _icons.Images[Icons.Game];
        _address.Navigate += async path => await NavigateToAsync(path);
        _editModeButton.Font = new Font("Segoe UI", 9.5f);
        _editModeButton.Click += (_, _) => ToggleEditMode();
        _search.Font = new Font("Segoe UI", 9.5f);
        _search.TextChanged += (_, _) => ApplyFilter();
        nav.Controls.AddRange(new Control[] { _backButton, _forwardButton, _address, _editModeButton, _searchBox });
        nav.Resize += (_, _) => LayoutNav(nav);

        // --- menu
        var menu = new MenuStrip { Renderer = renderer, BackColor = Theme.Panel, ForeColor = Theme.Text, Padding = new Padding(LogicalToDeviceUnits(4), 2, 0, 2) };
        BuildMenu(menu);

        // --- toolbar
        var toolbar = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden, Renderer = renderer, BackColor = Theme.Panel, ForeColor = Theme.Text,
            Padding = new Padding(LogicalToDeviceUnits(6), 2, LogicalToDeviceUnits(6), 4),
            ImageScalingSize = new Size(iconSize, iconSize),
        };
        BuildToolbar(toolbar);

        // --- tree
        _tree.Dock = DockStyle.Fill;
        _tree.ImageList = _icons;
        _tree.HideSelection = false;
        _tree.BorderStyle = BorderStyle.None;
        _tree.ShowLines = false;
        _tree.FullRowSelect = true;
        _tree.ItemHeight = LogicalToDeviceUnits(22);
        _tree.BackColor = Theme.Back;
        _tree.ForeColor = Theme.Text;
        Theme.ApplyExplorerStyle(_tree);
        _tree.BeforeExpand += OnTreeBeforeExpand;
        _tree.AfterSelect += async (_, e) => { if (!_reloading && e.Node?.Tag is BrowserItem item) await ShowFolderAsync(item); };

        // --- list (virtual, owner drawn, grouped)
        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.VirtualMode = true;
        _list.OwnerDraw = true;
        _list.BorderStyle = BorderStyle.None;
        _list.BackColor = Theme.Back;
        _list.ForeColor = Theme.Text;
        _list.SmallImageList = new ImageList { ImageSize = new Size(1, LogicalToDeviceUnits(22)) }; // row height
        Theme.ApplyExplorerStyle(_list);
        _list.Columns.Add("Ad", LogicalToDeviceUnits(340));
        _list.Columns.Add("Tür", LogicalToDeviceUnits(210));
        _list.Columns.Add("Boyut", LogicalToDeviceUnits(95), HorizontalAlignment.Right);
        _list.Columns.Add("Açık boyut", LogicalToDeviceUnits(95), HorizontalAlignment.Right);
        _list.Columns.Add("Öznitelikler", LogicalToDeviceUnits(170));
        _list.RetrieveVirtualItem += OnRetrieveVirtualItem;
        _list.DrawColumnHeader += OnDrawColumnHeader;
        _list.DrawItem += OnDrawItem;
        _list.DrawSubItem += OnDrawSubItem;
        _list.MouseDown += OnListMouseDown;
        _list.MouseMove += OnListMouseMove;
        _list.MouseLeave += (_, _) => SetHoverRow(-1);
        _list.ItemActivate += async (_, _) => await OpenSelectedAsync();
        _list.ColumnClick += (_, e) => SortBy(e.Column);
        _list.SelectedIndexChanged += (_, _) => UpdateSelectionStatus();
        _list.VirtualItemsSelectionRangeChanged += (_, _) => UpdateSelectionStatus();

        _list.ContextMenuStrip = BuildContextMenu(fromTree: false);
        SetupDragDrop();
        SetupTree();

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            FixedPanel = FixedPanel.Panel1,
            BackColor = Theme.Line,
            SplitterWidth = LogicalToDeviceUnits(4),
        };
        split.Panel1.BackColor = Theme.Back;
        split.Panel2.BackColor = Theme.Back;
        // must be set once the form has its real size, otherwise WinForms rejects the value
        Load += (_, _) => split.SplitterDistance = LogicalToDeviceUnits(290);
        split.Panel1.Controls.Add(_tree);
        split.Panel2.Controls.Add(_list);

        // --- status bar
        var statusStrip = new StatusStrip { Renderer = renderer, BackColor = Theme.Panel, SizingGrip = false };
        _status.Spring = true;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _count.BorderSides = ToolStripStatusLabelBorderSides.Right;
        _selection.BorderSides = ToolStripStatusLabelBorderSides.Right;
        _selection.Text = "Seçili öğe yok";
        _modsLabel.BorderSides = ToolStripStatusLabelBorderSides.Left;
        var game = new ToolStripStatusLabel("GTA V Enhanced") { BorderSides = ToolStripStatusLabelBorderSides.Left };
        var version = new ToolStripStatusLabel("Enhanced Explorer " + AppVersion) { BorderSides = ToolStripStatusLabelBorderSides.Left };
        statusStrip.Items.AddRange(new ToolStripItem[] { _count, _selection, _status, _modsLabel, game, version });

        Controls.Add(split);
        Controls.Add(toolbar);
        Controls.Add(menu);
        Controls.Add(nav);
        Controls.Add(statusStrip);
        MainMenuStrip = menu;
    }

    private void LayoutNav(Panel nav)
    {
        int h = nav.ClientSize.Height - nav.Padding.Vertical;
        int y = nav.Padding.Top, x = nav.Padding.Left, gap = LogicalToDeviceUnits(6);
        _backButton.SetBounds(x, y, h, h); x += h + gap / 2;
        _forwardButton.SetBounds(x, y, h, h); x += h + gap * 2;
        int searchW = LogicalToDeviceUnits(240), editW = LogicalToDeviceUnits(150);
        int right = nav.ClientSize.Width - nav.Padding.Right;
        _searchBox.SetBounds(right - searchW, y, searchW, h);
        _editModeButton.SetBounds(right - searchW - gap - editW, y, editW, h);
        _address.SetBounds(x, y, Math.Max(50, right - searchW - editW - gap * 2 - x), h);
    }

    private void BuildMenu(MenuStrip menu)
    {
        var file = new ToolStripMenuItem("Dosya");
        file.DropDownItems.Add(new ToolStripMenuItem("Oyun klasörünü aç…", G(""), async (_, _) => await ChooseFolderAsync()) { ShortcutKeys = Keys.Control | Keys.O });
        file.DropDownItems.Add(new ToolStripMenuItem("Dışa aktar…", G(""), async (_, _) => await ExportSelectedAsync()) { ShortcutKeyDisplayString = "Ctrl+E" });
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("Oyun klasörünü Windows Gezgini'nde aç", G(""), (_, _) => OpenInExplorer(_session?.GameFolder)));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("Çıkış", null, (_, _) => Close()));

        var edit = new ToolStripMenuItem("Düzen");
        edit.DropDownItems.Add(new ToolStripMenuItem("Düzenleme modu", G(""), (_, _) => ToggleEditMode()));
        edit.DropDownItems.Add(new ToolStripSeparator());
        edit.DropDownItems.Add(EditOnly(new ToolStripMenuItem("Dosya ekle…", G(""), async (_, _) => await ImportFilesAsync())));
        edit.DropDownItems.Add(EditOnly(new ToolStripMenuItem("Klasör ekle…", G(""), async (_, _) => await ImportFolderAsync())));
        edit.DropDownItems.Add(EditOnly(new ToolStripMenuItem("Yeni klasör…", G(""), async (_, _) => await NewFolderAsync())));
        edit.DropDownItems.Add(EditOnly(new ToolStripMenuItem("Yeniden adlandır", G(""), async (_, _) => await RenameSelectedAsync()) { ShortcutKeyDisplayString = "F2" }));
        edit.DropDownItems.Add(EditOnly(new ToolStripMenuItem("Sil", G(""), async (_, _) => await DeleteSelectedAsync()) { ShortcutKeyDisplayString = "Del" }));
        edit.DropDownItems.Add(new ToolStripSeparator());
        edit.DropDownItems.Add(new ToolStripMenuItem("Tümünü seç", null, (_, _) => SelectAllRows()) { ShortcutKeyDisplayString = "Ctrl+A" });
        edit.DropDownItems.Add(new ToolStripMenuItem("Yolu kopyala", G(""), (_, _) => CopySelectedPaths()));

        var view = new ToolStripMenuItem("Görünüm");
        var group = new ToolStripMenuItem("Türe göre grupla") { Checked = _settings.GroupByType, CheckOnClick = true };
        group.CheckedChanged += (_, _) => { _settings.GroupByType = group.Checked; _settings.Save(); ApplyFilter(); };
        view.DropDownItems.Add(group);
        view.DropDownItems.Add(new ToolStripMenuItem("Yenile", G(""), async (_, _) => await RefreshAsync()) { ShortcutKeys = Keys.F5 });
        view.DropDownItems.Add(new ToolStripSeparator());
        var theme = new ToolStripMenuItem("Tema", G(""));
        foreach (var (mode, label) in new[] { (ThemeMode.Dark, "Koyu"), (ThemeMode.Light, "Açık"), (ThemeMode.System, "Windows ayarını kullan") })
        {
            var item = new ToolStripMenuItem(label) { Checked = _settings.Theme == mode };
            item.Click += (_, _) => ChangeTheme(mode);
            theme.DropDownItems.Add(item);
        }
        view.DropDownItems.Add(theme);

        var tools = new ToolStripMenuItem("Araçlar");
        tools.DropDownItems.Add(new ToolStripMenuItem("Legacy → Enhanced dönüştürücü…", G(""), (_, _) => ShowConverter()));
        tools.DropDownItems.Add(new ToolStripMenuItem("ASI Yöneticisi…", G(""), (_, _) => ShowAsiManager()));
        tools.DropDownItems.Add(new ToolStripMenuItem("mods klasörünü aç", G(""), (_, _) =>
        {
            if (_session == null) return;
            Directory.CreateDirectory(ModsFolder.Root(_session.GameFolder));
            OpenInExplorer(ModsFolder.Root(_session.GameFolder));
        }));
        tools.DropDownItems.Add(new ToolStripMenuItem("Yedekler…", G(""), (_, _) => ShowBackups()));

        var help = new ToolStripMenuItem("Yardım");
        help.DropDownItems.Add(new ToolStripMenuItem("Güncellemeleri denetle", G(""), async (_, _) => await UpdateUi.CheckAsync(this, _settings, manual: true)));
        help.DropDownItems.Add(new ToolStripMenuItem("Hakkında", G(""), (_, _) => MessageBox.Show(this,
            $"Enhanced Explorer {AppVersion}\nGTA V Enhanced için arşiv gezgini ve mod aracı.\n\n" +
            "CodeWalker (MIT) • RageOpenV (GPL-3.0) • Ultimate ASI Loader (MIT)\n\n" +
            "Modlar yalnızca hikaye modu içindir; GTA Online'da kullanmayın.",
            "Hakkında", MessageBoxButtons.OK, MessageBoxIcon.Information)));

        menu.Items.AddRange(new ToolStripItem[] { file, edit, view, tools, help });
    }

    private void BuildToolbar(ToolStrip toolbar)
    {
        ToolStripButton Btn(string glyph, string tip, Func<Task> action)
        {
            var b = new ToolStripButton(G(glyph)) { ToolTipText = tip, DisplayStyle = ToolStripItemDisplayStyle.Image, Margin = new Padding(1, 0, 1, 0) };
            b.Click += async (_, _) => await action();
            return b;
        }

        var open = Btn("", "Oyun klasörünü aç (Ctrl+O)", ChooseFolderAsync);
        var up = Btn("", "Üst klasör (Backspace)", () => { GoUp(); return Task.CompletedTask; });
        var refresh = Btn("", "Yenile (F5)", RefreshAsync);
        var view = Btn("", "Aç / görüntüle (Enter)", OpenSelectedAsync);
        var asText = Btn("", "Metin / hex olarak görüntüle", async () =>
        {
            if (SelectedItems().FirstOrDefault() is { CanExpand: false } item) await OpenViewerAsync(item, textOnly: true);
        });
        _exportButton.Image = G("");
        _exportButton.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
        _exportButton.Text = "Dışa aktar";
        _exportButton.ToolTipText = "Seçili dosyaları/klasörleri diske çıkar (Ctrl+E)";
        _exportButton.Enabled = false;
        _exportButton.Click += async (_, _) => await ExportSelectedAsync();

        var newFolder = EditOnly(Btn("", "Yeni klasör (düzenleme modu)", () => NewFolderAsync()));
        var importFiles = EditOnly(Btn("", "Dosya ekle — aynı ad varsa değiştirir; sürükle-bırak da olur (düzenleme modu)", () => ImportFilesAsync()));
        var importFolder = EditOnly(Btn("", "Klasör ekle (düzenleme modu)", ImportFolderAsync));
        var replace = EditOnly(Btn("", "Dosyadan değiştir (düzenleme modu)", ReplaceSelectedFromFileAsync));
        var rename = EditOnly(Btn("", "Yeniden adlandır — F2 (düzenleme modu)", () => RenameSelectedAsync()));
        var delete = EditOnly(Btn("", "Sil — Del (düzenleme modu)", () => DeleteSelectedAsync()));

        var asi = new ToolStripButton("ASI Yöneticisi", G("", Theme.Accent)) { Alignment = ToolStripItemAlignment.Right, ToolTipText = "mods klasörü yükleyicisini kur / kaldır" };
        asi.Click += (_, _) => ShowAsiManager();
        var backups = new ToolStripButton("Yedekler", G("")) { Alignment = ToolStripItemAlignment.Right, ToolTipText = "Orijinal arşiv yedekleri ve geri yükleme" };
        backups.Click += (_, _) => ShowBackups();
        var converter = new ToolStripButton("Dönüştürücü", G("", Theme.Accent)) { Alignment = ToolStripItemAlignment.Right, ToolTipText = "Legacy modlarını Enhanced biçimine dönüştür (ve .oiv paketlerini kur)" };
        converter.Click += (_, _) => ShowConverter();

        toolbar.Items.AddRange(new ToolStripItem[]
        {
            open, new ToolStripSeparator(), up, refresh, new ToolStripSeparator(), view, asText, _exportButton,
            new ToolStripSeparator(), newFolder, importFiles, importFolder, replace, rename, delete,
            asi, backups, converter,
        });
    }

    /// <summary>Copies the selected game archive (e.g. x64e.rpf) to mods\ with the same path, then opens the copy.</summary>
    private async Task CopySelectedToModsAsync(BrowserItem? chosen = null)
    {
        if (_session == null || _busy) return;
        var item = (chosen != null ? new List<BrowserItem> { chosen } : SelectedItems()).FirstOrDefault(i => i.Kind == ItemKind.Archive && i.Entry == null && i.FileSystemPath != null);
        if (item == null) return;
        var game = _session.GameFolder;
        var target = ModsFolder.ModPathFor(game, item.FileSystemPath!);
        var modsDisplay = ModsFolder.ModDisplayPathFor(item.DisplayPath);
        if (!File.Exists(target))
        {
            long size = new FileInfo(item.FileSystemPath!).Length;
            if (MessageBox.Show(this,
                    $"{item.DisplayPath} ({FileTypes.FormatSize(size)}) mods klasörüne kopyalansın mı?\n\n→ mods\\{item.DisplayPath}\n\n" +
                    "Sonra bu kopyayı düzenleyebilirsiniz; oyun mods yükleyicisi kuruluyken kopyayı okur. Orijinal dosya değişmez.",
                    "mods klasörüne kopyala", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (ArchiveEditor.IsGameRunning())
            {
                MessageBox.Show(this, "Oyun açıkken kopyalanamaz. Önce oyunu kapatın.", "mods klasörüne kopyala", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var progress = new Progress<string>(SetStatus);
            SetBusy(true, "mods klasörüne kopyalanıyor…");
            try { await Task.Run(() => ModsFolder.EnsureCopy(game, item.FileSystemPath!, s => ((IProgress<string>)progress).Report(s))); }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Kopyalanamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            finally { SetBusy(false); }
        }
        if (!ModsFolder.IsLoaderInstalled(game))
            SetStatus("Kopya hazır. Oyunun kopyayı okuması için ASI Yöneticisi'nden mods yükleyicisini kurun.");
        await ReloadAndNavigateAsync(modsDisplay);
        if (ModsFolder.IsLoaderInstalled(game)) SetStatus($"Kopya hazır: mods\\{item.DisplayPath}. Düzenleme modunda dosya ekleyip değiştirebilirsiniz.");
    }

    private void OpenInExplorer(string? path)
    {
        if (path != null && Directory.Exists(path)) System.Diagnostics.Process.Start("explorer.exe", $"\"{path}\"");
    }

    private void ChangeTheme(ThemeMode mode)
    {
        if (mode == _settings.Theme) return;
        _settings.Theme = mode;
        _settings.Save();
        if (MessageBox.Show(this, "Tema, program yeniden başlatılınca uygulanır. Şimdi yeniden başlatılsın mı?", "Tema",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            Application.Restart();
    }

    // ---------------------------------------------------------------- game loading

    // "--game <folder>" opens that folder for this run only (not saved to settings)
    private static string? CommandLineGameFolder()
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.FindIndex(args, a => a.Equals("--game", StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private bool _persistFolder = true;

    private async Task StartAsync()
    {
        var fromArgs = CommandLineGameFolder();
        if (fromArgs != null)
        {
            _persistFolder = false;
            await LoadGameAsync(fromArgs);
            await OpenFromCommandLineAsync();
            return;
        }
        var folder = GameLocator.IsEnhancedFolder(_settings.GameFolder) ? _settings.GameFolder : GameLocator.FindGameFolder();
        if (folder != null) { await LoadGameAsync(folder); await OpenFromCommandLineAsync(); }
        else
        {
            SetStatus("GTA V Enhanced otomatik bulunamadı. \"Oyun klasörünü aç\" ile seçin.");
            await ChooseFolderAsync();
        }
    }

    /// <summary>"--open &lt;path in the game&gt;" opens that folder, or the file's folder and the file itself.</summary>
    private async Task OpenFromCommandLineAsync()
    {
        var args = Environment.GetCommandLineArgs();
        // "--convert <file or folder>" opens the Legacy → Enhanced converter with it
        int c = Array.FindIndex(args, a => a.Equals("--convert", StringComparison.OrdinalIgnoreCase));
        if (c >= 0 && c + 1 < args.Length) { ShowConverter(args[c + 1]); return; }
        int i = Array.FindIndex(args, a => a.Equals("--open", StringComparison.OrdinalIgnoreCase));
        if (i < 0 || i + 1 >= args.Length || _session == null) return;
        var path = args[i + 1].Trim('\\');
        var item = await Task.Run(() => _session.Resolve(path));
        if (item == null) { SetStatus("Bulunamadı: " + path); return; }
        if (item.CanExpand) { await NavigateToAsync(path); return; }
        await NavigateToAsync(Path.GetDirectoryName(path) ?? string.Empty);
        await OpenViewerAsync(_children.FirstOrDefault(c => c.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase)) ?? item, textOnly: false);
    }

    private async Task ChooseFolderAsync()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = $"GTA V Enhanced klasörünü seçin ({GameLocator.EnhancedExeName} dosyasının olduğu klasör)",
            UseDescriptionForTitle = true,
            InitialDirectory = _settings.GameFolder ?? string.Empty,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (!GameLocator.IsEnhancedFolder(dialog.SelectedPath))
        {
            MessageBox.Show(this, $"Bu klasörde {GameLocator.EnhancedExeName} yok.\n\n{dialog.SelectedPath}",
                "Yanlış klasör", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _persistFolder = true; // a folder the user picked by hand is remembered
        await LoadGameAsync(dialog.SelectedPath);
    }

    private async Task LoadGameAsync(string folder)
    {
        SetBusy(true, "Şifre anahtarları GTA5_Enhanced.exe içinden okunuyor…");
        try
        {
            _session = await Task.Run(() => GameSession.Open(folder));
            if (_persistFolder)
            {
                _settings.GameFolder = _session.GameFolder;
                _settings.Save();
            }
            _editor = null;
            _history.Clear();
            _historyIndex = -1;

            ResetTree();
            UpdateModsStatus();
            SetStatus($"Hazır. {_session.GameFolder}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Oyun açılamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetStatus("Oyun açılamadı.");
        }
        finally { SetBusy(false); }
    }

    private void UpdateModsStatus()
    {
        if (_session == null) { _modsLabel.Text = string.Empty; return; }
        bool loader = ModsFolder.IsLoaderInstalled(_session.GameFolder);
        _modsLabel.Text = loader ? "mods: etkin" : "mods: yükleyici yok";
        _modsLabel.ForeColor = loader ? Theme.Success : Theme.SubText;
    }

    // ---------------------------------------------------------------- tree

    private TreeNode ResetTree()
    {
        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        var rootNode = CreateNode(_session!.Root);
        rootNode.Text = "GTA V Enhanced";
        rootNode.ToolTipText = _session.GameFolder;
        _tree.Nodes.Add(rootNode);
        _tree.EndUpdate();
        _tree.SelectedNode = rootNode;
        rootNode.Expand();
        return rootNode;
    }

    /// <summary>
    /// Rebuilds the tree from the session and re-opens the given path. Used after edits, so every
    /// item shown is freshly read (edits replace archive entries, a restore replaces whole archives).
    /// </summary>
    private bool _reloading;

    private async Task ReloadAndNavigateAsync(string displayPath)
    {
        if (_session == null) return;
        _reloading = true; // intermediate selections must not load lists (they would race the final one)
        try
        {
            var node = ResetTree();
            node = await WalkToAsync(node, displayPath);
            _tree.SelectedNode = node;
            await ShowFolderAsync((BrowserItem)node.Tag!);
        }
        finally { _reloading = false; }
        UpdateModsStatus();
    }

    /// <summary>Opens a display path in the tree without rebuilding it ("" = game folder).</summary>
    private async Task NavigateToAsync(string displayPath)
    {
        if (_session == null || _tree.Nodes.Count == 0) return;
        _reloading = true;
        TreeNode node;
        try { node = await WalkToAsync(_tree.Nodes[0], displayPath); }
        finally { _reloading = false; }
        var reached = ((BrowserItem)node.Tag!).DisplayPath;
        if (!string.Equals(reached, displayPath.Trim('\\'), StringComparison.OrdinalIgnoreCase))
            SetStatus("Yol bulunamadı: " + displayPath);
        if (_tree.SelectedNode == node) await ShowFolderAsync((BrowserItem)node.Tag!);
        else _tree.SelectedNode = node;
    }

    private async Task<TreeNode> WalkToAsync(TreeNode node, string displayPath)
    {
        foreach (var segment in displayPath.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!await PopulateNodeAsync(node)) break;
            node.Expand();
            var next = node.Nodes.Cast<TreeNode>().FirstOrDefault(n => n.Tag is BrowserItem b && string.Equals(b.Name, segment, StringComparison.OrdinalIgnoreCase));
            if (next == null) break;
            node = next;
        }
        return node;
    }

    private static TreeNode CreateNode(BrowserItem item)
    {
        int icon = Icons.For(item);
        var node = new TreeNode(item.Name, icon, icon) { Tag = item };
        if (item.CanExpand) node.Nodes.Add(new TreeNode("Yükleniyor…") { Tag = PlaceholderTag });
        return node;
    }

    private static bool NeedsPopulate(TreeNode node) =>
        node.Nodes.Count == 1 && Equals(node.Nodes[0].Tag, PlaceholderTag);

    private async void OnTreeBeforeExpand(object? sender, TreeViewCancelEventArgs e)
    {
        if (e.Node == null || !NeedsPopulate(e.Node)) return;
        e.Cancel = true;
        if (await PopulateNodeAsync(e.Node)) e.Node.Expand();
    }

    /// <summary>Loads a node's child folders/archives. Returns false on error.</summary>
    private async Task<bool> PopulateNodeAsync(TreeNode node)
    {
        if (!NeedsPopulate(node)) return true;
        var item = (BrowserItem)node.Tag!;
        try
        {
            var children = await LoadChildrenAsync(item);
            _tree.BeginUpdate();
            node.Nodes.Clear();
            foreach (var child in children.Where(c => c.CanExpand)) node.Nodes.Add(CreateNode(child));
            _tree.EndUpdate();
            return true;
        }
        catch (Exception ex)
        {
            ShowError(item, ex);
            return false;
        }
    }

    private async Task<IReadOnlyList<BrowserItem>> LoadChildrenAsync(BrowserItem item)
    {
        var session = _session!;
        bool slow = item.Kind == ItemKind.Archive && item.Archive == null;
        if (slow) SetStatus($"Arşiv açılıyor: {item.DisplayPath}…");
        var result = await Task.Run(() => session.GetChildren(item));
        if (slow) SetStatus("Hazır.");
        return result;
    }

    // ---------------------------------------------------------------- list

    private async Task ShowFolderAsync(BrowserItem item)
    {
        if (_session == null) return;
        try
        {
            _current = item;
            _address.SetPath("GTA V Enhanced", item.DisplayPath);
            PushHistory(item.DisplayPath);
            _children = await LoadChildrenAsync(item);
            if (_current != item) return; // user moved on while loading
            _search.Text = string.Empty;
            ApplyFilter();
            _exportButton.Enabled = true;
        }
        catch (Exception ex)
        {
            ShowError(item, ex);
        }
    }

    private async Task RefreshAsync()
    {
        if (_current == null) return;
        await ReloadAndNavigateAsync(_current.DisplayPath);
    }

    private void ApplyFilter()
    {
        var term = _search.Text.Trim();
        IEnumerable<BrowserItem> items = term.Length == 0
            ? _children
            : _children.Where(c => c.Name.Contains(term, StringComparison.OrdinalIgnoreCase));
        _visible = Sort(items).ToList();
        RebuildRows();
        _count.Text = term.Length == 0 ? $"{_visible.Count} öğe" : $"{_visible.Count} / {_children.Count} öğe";
        UpdateSelectionStatus();
    }

    private static bool IsFolderLike(BrowserItem i) => i.Kind is ItemKind.FileSystemFolder or ItemKind.ArchiveDirectory;

    private static (int Order, string Name) GroupOf(BrowserItem i) => i.Kind switch
    {
        ItemKind.FileSystemFolder or ItemKind.ArchiveDirectory => (0, "Klasör"),
        ItemKind.Archive => (1, "RPF arşivi"),
        _ => (2, i.TypeName),
    };

    private void RebuildRows()
    {
        var rows = new List<ListRow>();
        if (_settings.GroupByType)
        {
            foreach (var g in _visible.GroupBy(GroupOf).OrderBy(g => g.Key.Order).ThenBy(g => g.Key.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                bool collapsed = _collapsedGroups.Contains(g.Key.Name);
                var list = g.ToList();
                rows.Add(new ListRow(null, g.Key.Name, list.Count, collapsed));
                if (!collapsed) rows.AddRange(list.Select(i => new ListRow(i)));
            }
        }
        else rows.AddRange(_visible.Select(i => new ListRow(i)));

        _list.SelectedIndices.Clear();
        _list.VirtualListSize = 0;          // shrink first: the ListView may ask for rows while we swap lists
        _rows = rows;
        _list.VirtualListSize = _rows.Count;
        _hoverRow = -1;
        _list.Invalidate();
    }

    private IEnumerable<BrowserItem> Sort(IEnumerable<BrowserItem> items)
    {
        // containers always first, like Windows Explorer
        var ordered = items.OrderBy(i => i.CanExpand && i.Kind != ItemKind.Archive ? 0 : 1);
        Func<BrowserItem, object> key = _sortColumn switch
        {
            1 => i => i.TypeName,
            2 => i => i.Size,
            3 => i => i.UncompressedSize ?? i.Size,
            _ => i => i.Name.ToLowerInvariant(),
        };
        return _sortDescending ? ordered.ThenByDescending(key) : ordered.ThenBy(key);
    }

    private void SortBy(int column)
    {
        if (_sortColumn == column) _sortDescending = !_sortDescending;
        else { _sortColumn = column; _sortDescending = false; }
        ApplyFilter();
    }

    private static string Attributes(BrowserItem item)
    {
        var info = new List<string>();
        if (item.IsEncrypted) info.Add("şifreli");
        if (item.IsResource) info.Add($"kaynak v{item.ResourceVersion}");
        return string.Join(", ", info);
    }

    private void OnRetrieveVirtualItem(object? sender, RetrieveVirtualItemEventArgs e)
    {
        if (e.ItemIndex < 0 || e.ItemIndex >= _rows.Count)
        {
            e.Item = new ListViewItem(new[] { "", "", "", "", "" }); // stale request during a refresh
            return;
        }
        var row = _rows[e.ItemIndex];
        if (row.IsHeader)
        {
            e.Item = new ListViewItem(new[] { row.Group!, "", "", "", "" });
            return;
        }
        var item = row.Item!;
        bool isFolder = IsFolderLike(item);
        e.Item = new ListViewItem(new[]
        {
            item.Name,
            item.TypeName,
            isFolder ? string.Empty : FileTypes.FormatSize(item.Size),
            item.UncompressedSize is long u && !isFolder ? FileTypes.FormatSize(u) : string.Empty,
            Attributes(item),
        });
    }

    // --- owner drawing

    private void OnDrawColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
    {
        var g = e.Graphics!;
        using (var b = new SolidBrush(Theme.Back)) g.FillRectangle(b, e.Bounds);
        using (var p = new Pen(Theme.Line))
        {
            g.DrawLine(p, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
            g.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }
        var text = e.Header!.Text + (e.ColumnIndex == _sortColumn ? (_sortDescending ? "  ▾" : "  ▴") : "");
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
        var r = Rectangle.Inflate(e.Bounds, -LogicalToDeviceUnits(6), 0);
        TextRenderer.DrawText(g, text, _list.Font, r, Theme.SubText, flags);
    }

    private void OnDrawItem(object? sender, DrawListViewItemEventArgs e)
    {
        if (e.ItemIndex < 0 || e.ItemIndex >= _rows.Count) return;
        var row = _rows[e.ItemIndex];
        var g = e.Graphics!;
        var bounds = new Rectangle(0, e.Bounds.Top, _list.ClientSize.Width, e.Bounds.Height);
        if (row.IsHeader)
        {
            using (var b = new SolidBrush(Theme.Back)) g.FillRectangle(b, bounds);
            using var font = new Font(_list.Font.FontFamily, _list.Font.Size + 1.5f);
            var text = $"{row.Group} ({row.Count})";
            int x = LogicalToDeviceUnits(10);
            var size = TextRenderer.MeasureText(g, text, font);
            var color = e.ItemIndex == _hoverRow ? Theme.Blend(Theme.Accent, Theme.Text, 0.35f) : Theme.Accent;
            TextRenderer.DrawText(g, text, font, new Point(x, bounds.Top + (bounds.Height - size.Height) / 2), color);
            int lineY = bounds.Top + bounds.Height / 2;
            int chevronX = bounds.Right - LogicalToDeviceUnits(26);
            using (var p = new Pen(Theme.Blend(Theme.Accent, Theme.Back, 0.55f)))
                g.DrawLine(p, x + size.Width + LogicalToDeviceUnits(6), lineY, chevronX - LogicalToDeviceUnits(8), lineY);
            int cs = LogicalToDeviceUnits(12);
            using var chevron = Theme.Glyph(row.Collapsed ? "" : "", cs, Theme.Accent);
            g.DrawImage(chevron, chevronX, bounds.Top + (bounds.Height - cs) / 2);
            return;
        }
        Color back = Theme.Back;
        if (e.Item!.Selected) back = _list.Focused ? Theme.Selection : Theme.SelectionInactive;
        else if (e.ItemIndex == _hoverRow) back = Theme.Hover;
        using (var b = new SolidBrush(back)) g.FillRectangle(b, bounds);
    }

    private void OnDrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        if (e.ItemIndex < 0 || e.ItemIndex >= _rows.Count) return;
        var row = _rows[e.ItemIndex];
        if (row.IsHeader) return; // drawn as one piece in OnDrawItem
        var g = e.Graphics!;
        var r = e.Bounds;
        int pad = LogicalToDeviceUnits(6);
        var color = e.ColumnIndex == 0 ? Theme.Text : Theme.SubText;
        if (e.ColumnIndex == 0)
        {
            int indent = _settings.GroupByType ? LogicalToDeviceUnits(14) : pad;
            var img = _icons.Images[Icons.For(row.Item!)];
            g.DrawImage(img, r.Left + indent, r.Top + (r.Height - img.Height) / 2);
            r = new Rectangle(r.Left + indent + img.Width + pad, r.Top, r.Width - indent - img.Width - pad, r.Height);
        }
        else r = Rectangle.Inflate(r, -pad, 0);
        var align = _list.Columns[e.ColumnIndex].TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
        TextRenderer.DrawText(g, e.SubItem!.Text, _list.Font, r, color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | align);
    }

    private void OnListMouseDown(object? sender, MouseEventArgs e)
    {
        var hit = _list.HitTest(e.Location);
        int index = hit.Item?.Index ?? -1;
        // right-click on an unselected row selects it first, so the menu acts on what was clicked
        if (e.Button == MouseButtons.Right && index >= 0 && index < _rows.Count && !_rows[index].IsHeader && !_list.SelectedIndices.Contains(index))
        {
            _list.SelectedIndices.Clear();
            _list.SelectedIndices.Add(index);
            _list.FocusedItem = _list.Items[index];
            return;
        }
        if (e.Button != MouseButtons.Left || index < 0 || index >= _rows.Count || !_rows[index].IsHeader) return;
        var group = _rows[index].Group!;
        if (!_collapsedGroups.Remove(group)) _collapsedGroups.Add(group);
        BeginInvoke(() =>
        {
            int top = _list.TopItem?.Index ?? 0;
            RebuildRows();
            if (_rows.Count > 0) _list.EnsureVisible(Math.Min(top, _rows.Count - 1));
        });
    }

    private void OnListMouseMove(object? sender, MouseEventArgs e) =>
        SetHoverRow(_list.HitTest(e.Location).Item?.Index ?? -1);

    private void SetHoverRow(int index)
    {
        if (index == _hoverRow) return;
        int old = _hoverRow;
        _hoverRow = index;
        if (old >= 0 && old < _rows.Count) _list.RedrawItems(old, old, true);
        if (index >= 0 && index < _rows.Count) _list.RedrawItems(index, index, true);
    }

    private List<BrowserItem> SelectedItems() =>
        _list.SelectedIndices.Cast<int>().Where(i => i < _rows.Count && !_rows[i].IsHeader).Select(i => _rows[i].Item!).ToList();

    private void SelectAllRows()
    {
        _list.BeginUpdate();
        for (int i = 0; i < _rows.Count; i++) if (!_rows[i].IsHeader) _list.SelectedIndices.Add(i);
        _list.EndUpdate();
    }

    private void UpdateSelectionStatus()
    {
        var items = SelectedItems();
        _selection.Text = items.Count switch
        {
            0 => "Seçili öğe yok",
            1 => $"Seçili: {items[0].Name}",
            _ => $"{items.Count} öğe seçili ({FileTypes.FormatSize(items.Sum(i => i.Size))})",
        };
    }

    // ---------------------------------------------------------------- navigation

    private void PushHistory(string path)
    {
        if (_navigatingHistory) return;
        if (_historyIndex >= 0 && string.Equals(_history[_historyIndex], path, StringComparison.OrdinalIgnoreCase)) return;
        if (_historyIndex < _history.Count - 1) _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
        _history.Add(path);
        _historyIndex = _history.Count - 1;
        UpdateHistoryButtons();
    }

    private void UpdateHistoryButtons()
    {
        _backButton.Enabled = _historyIndex > 0;
        _forwardButton.Enabled = _historyIndex >= 0 && _historyIndex < _history.Count - 1;
    }

    private async Task GoHistoryAsync(int delta)
    {
        int target = _historyIndex + delta;
        if (target < 0 || target >= _history.Count) return;
        _historyIndex = target;
        UpdateHistoryButtons();
        _navigatingHistory = true;
        try { await NavigateToAsync(_history[target]); }
        finally { _navigatingHistory = false; }
    }

    private async Task OpenSelectedAsync()
    {
        var item = SelectedItems().FirstOrDefault();
        if (item == null) return;
        if (!item.CanExpand)
        {
            await OpenViewerAsync(item, textOnly: false);
            return;
        }

        var parentNode = _tree.SelectedNode;
        if (parentNode == null) return;
        if (!await PopulateNodeAsync(parentNode)) return;
        parentNode.Expand();
        var target = parentNode.Nodes.Cast<TreeNode>()
            .FirstOrDefault(n => n.Tag is BrowserItem b && string.Equals(b.DisplayPath, item.DisplayPath, StringComparison.OrdinalIgnoreCase));
        if (target != null) _tree.SelectedNode = target;
    }

    private void GoUp()
    {
        if (_tree.SelectedNode?.Parent is TreeNode parent) _tree.SelectedNode = parent;
    }

    private async void OnFormKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.F) { _search.Focus(); e.Handled = true; }
        else if (e.Control && e.KeyCode == Keys.E) { e.Handled = true; await ExportSelectedAsync(); }
        else if (e.Alt && e.KeyCode == Keys.Left) { e.Handled = true; await GoHistoryAsync(-1); }
        else if (e.Alt && e.KeyCode == Keys.Right) { e.Handled = true; await GoHistoryAsync(+1); }
        else if (e.KeyCode == Keys.Back && !(ActiveControl is TextBoxBase) && !_search.Focused) { e.Handled = true; GoUp(); }
        else if (e.KeyCode == Keys.F2 && _list.Focused) { e.Handled = true; await RenameSelectedAsync(); }
        else if (e.KeyCode == Keys.Delete && _list.Focused) { e.Handled = true; await DeleteSelectedAsync(); }
        else if (e.KeyCode is Keys.F2 or Keys.Delete && _tree.Focused && _tree.SelectedNode?.Tag is BrowserItem node && node.DisplayPath.Length > 0)
        {
            e.Handled = true;
            if (e.KeyCode == Keys.F2) await RenameSelectedAsync(new[] { node }); else await DeleteSelectedAsync(new[] { node });
        }
        else if (e.Control && e.KeyCode == Keys.A && _list.Focused) { e.Handled = true; SelectAllRows(); }
        else if ((_list.Focused || _tree.Focused) && (e.Control && e.KeyCode is Keys.C or Keys.X or Keys.V || e.Alt && e.KeyCode == Keys.Enter))
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            var (items, folder) = MenuContext(fromTree: _tree.Focused);
            if (e.Alt) ShowProperties(items.FirstOrDefault() ?? folder);
            else if (e.KeyCode == Keys.C) await CopyToClipboardAsync(items, cut: false);
            else if (e.KeyCode == Keys.X) await CopyToClipboardAsync(items, cut: true);
            else await PasteAsync(_list.Focused ? CurrentEditableFolder : folder);
        }
    }

    private void CopySelectedPaths()
    {
        var paths = SelectedItems().Select(i => i.DisplayPath).ToList();
        if (paths.Count > 0) Clipboard.SetText(string.Join(Environment.NewLine, paths));
    }

    // ---------------------------------------------------------------- viewers

    private const long MaxViewBytes = 256L * 1024 * 1024;

    /// <summary>Opens a file in the texture viewer (ytd/ydr/ydd/yft) or the text/hex viewer.</summary>
    private async Task OpenViewerAsync(BrowserItem item, bool textOnly, bool texturesOnly = false)
    {
        if (_busy) return;
        if ((item.UncompressedSize ?? item.Size) > MaxViewBytes)
        {
            MessageBox.Show(this, $"{item.Name} görüntülemek için çok büyük ({FileTypes.FormatSize(item.UncompressedSize ?? item.Size)}). Dışa aktarabilirsiniz.",
                "Görüntüle", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        SetBusy(true, $"Açılıyor: {item.DisplayPath}…");
        try
        {
            if (!textOnly && !texturesOnly && ModelLoader.CanLoad(item))
            {
                ModelData? model = null;
                try { model = await Task.Run(() => ModelLoader.Load(item)); }
                catch (Exception ex) { SetStatus($"{item.Name}: 3D model açılamadı ({ex.Message}), dokular gösteriliyor"); }
                if (model != null)
                {
                    var session = _session!;
                    var siblings = _children.ToList();
                    new ModelViewerForm(model, item, siblings, b => session.GetChildren(b),
                        () => _ = OpenViewerAsync(item, textOnly: false, texturesOnly: true)).Show(this);
                    SetStatus($"{item.Name}: {model.Parts.Count} parça");
                    return;
                }
            }

            if (!textOnly && Viewers.HasTextures(item))
            {
                var textures = await Task.Run(() => Viewers.LoadTextures(item));
                if (textures.Count > 0)
                {
                    Func<BrowserItem, string, byte[], Task<BrowserItem?>>? replace =
                        EditMode && item.Extension == "ytd" && item.Kind == ItemKind.ArchiveFile ? ReplaceTextureFromViewerAsync : null;
                    new TextureViewerForm(item, textures, replace).Show(this);
                    SetStatus($"{item.Name}: {textures.Count} doku");
                    return;
                }
                SetStatus($"{item.Name}: gömülü doku yok, XML olarak gösteriliyor");
            }

            var (raw, text) = await Task.Run(() =>
            {
                var bytes = Viewers.ReadRaw(item);
                TextContent? content = null;
                try { content = Viewers.TryGetText(item, bytes); }
                catch (Exception) { /* conversion failed: fall back to hex */ }
                return (bytes, content);
            });
            Func<string, Task<bool>>? save = EditMode && item.Kind == ItemKind.ArchiveFile && text is { CanSaveBack: true }
                ? edited => SaveTextFromViewerAsync(item, text, edited)
                : null;
            new TextViewerForm(item, raw, text, save).Show(this);
            if (!Viewers.HasTextures(item) || textOnly) SetStatus($"{item.Name}: {(text != null ? text.Description : "ikili dosya, hex")}");
        }
        catch (Exception ex)
        {
            ShowError(item, ex);
        }
        finally { SetBusy(false); }
    }

    // ---------------------------------------------------------------- export

    private async Task ExportSelectedAsync()
    {
        var items = SelectedItems();
        if (items.Count == 0 && _current != null && _current.Kind != ItemKind.FileSystemFolder)
            items.Add(_current); // nothing selected: export the folder/archive being viewed
        if (items.Count == 0)
        {
            MessageBox.Show(this, "Dışa aktarmak için listeden dosya ya da klasör seçin.", "Dışa aktar",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        await ExportAsync(items);
    }

    private async Task ExportAsync(IReadOnlyList<BrowserItem> items)
    {
        if (_session == null || _busy) return;
        using var dialog = new FolderBrowserDialog
        {
            Description = items.Count == 1 ? $"\"{items[0].Name}\" nereye çıkarılsın?" : $"{items.Count} öğe nereye çıkarılsın?",
            UseDescriptionForTitle = true,
            InitialDirectory = _settings.LastExportFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var dest = dialog.SelectedPath;
        if (dest.StartsWith(_session.GameFolder, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "Oyun klasörünün içine çıkarmayın; başka bir klasör seçin.", "Dışa aktar",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _settings.LastExportFolder = dest;
        _settings.Save();

        SetBusy(true, "Dışa aktarılıyor…");
        var progress = new Progress<string>(p => SetStatus("Dışa aktarılıyor: " + p));
        try
        {
            var exporter = new Exporter(_session);
            var result = await Task.Run(() => exporter.Export(items, dest, progress));
            var summary = $"{result.FilesWritten} dosya ({FileTypes.FormatSize(result.BytesWritten)}) çıkarıldı:\n{dest}";
            SetStatus($"{result.FilesWritten} dosya çıkarıldı → {dest}");
            if (result.Failures.Count > 0)
            {
                summary += $"\n\n{result.Failures.Count} hata:\n" + string.Join("\n", result.Failures.Take(10));
                MessageBox.Show(this, summary, "Dışa aktarma tamamlandı (hatalarla)", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else if (MessageBox.Show(this, summary + "\n\nKlasör açılsın mı?", "Dışa aktarma tamamlandı",
                         MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            {
                System.Diagnostics.Process.Start("explorer.exe", $"\"{dest}\"");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Dışa aktarma hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { SetBusy(false); }
    }

    // ---------------------------------------------------------------- helpers

    private void SetStatus(string text) => _status.Text = text;

    private void SetBusy(bool busy, string? text = null)
    {
        _busy = busy;
        UseWaitCursor = busy;
        if (text != null) SetStatus(text);
    }

    private void ShowError(BrowserItem item, Exception ex)
    {
        SetStatus("Hata: " + item.DisplayPath);
        MessageBox.Show(this, ex.Message, "Açılamadı: " + item.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
