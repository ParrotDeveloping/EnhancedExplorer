using EnhancedExplorer.Core;

namespace EnhancedExplorer;

// Edit mode: everything that writes into game archives. All writes go through ArchiveEditor,
// which backs up the original archive, keeps NG encryption, and verifies the result.
internal sealed partial class MainForm
{
    private ArchiveEditor? _editor;
    private readonly PillButton _editModeButton = new("", "Düzenleme modu") { ToolTipText = "Arşivlere dosya ekleme / değiştirme / silme" };
    private readonly List<ToolStripItem> _editToolbarItems = new();
    private readonly List<ToolStripItem> _editMenuItems = new();
    private bool _editWarningAccepted;

    private bool EditMode => _editModeButton.Checked;
    private ArchiveEditor Editor => _editor ??= new ArchiveEditor(_session!);

    // ---------------------------------------------------------------- UI setup

    /// <summary>
    /// Registers a toolbar/menu item that changes files. It stays clickable; when edit mode is off,
    /// clicking it offers to turn edit mode on (instead of silently doing nothing).
    /// </summary>
    private T EditOnly<T>(T item) where T : ToolStripItem
    {
        _editToolbarItems.Add(item);
        return item;
    }

    /// <summary>True if edit mode is on, or the user agrees to turn it on now.</summary>
    private bool EnsureEditMode(string what)
    {
        if (EditMode) return true;
        if (_session == null) return false;
        if (MessageBox.Show(this, $"\"{what}\" için düzenleme modu açık olmalı.\n\nDüzenleme modu açılsın mı?", "Düzenleme modu",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
        ToggleEditMode();
        return EditMode;
    }

    // ---------------------------------------------------------------- drag and drop (like Windows Explorer)

    private bool _draggingOut;

    private void SetupDragDrop()
    {
        _list.AllowDrop = true;
        _list.DragEnter += (_, e) => e.Effect = DropTarget(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        _list.DragOver += (_, e) =>
        {
            var target = DropTarget(e);
            e.Effect = target != null ? DragDropEffects.Copy : DragDropEffects.None;
            var p = _list.PointToClient(new Point(e.X, e.Y));
            int row = _list.HitTest(p).Item?.Index ?? -1;
            SetHoverRow(target != null && row >= 0 && row < _rows.Count && _rows[row].Item is { } it && IsFolderTarget(it) ? row : -1);
        };
        _list.DragLeave += (_, _) => SetHoverRow(-1);
        _list.DragDrop += async (_, e) =>
        {
            var target = DropTarget(e);
            SetHoverRow(-1);
            if (target != null && e.Data?.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
                await DropFilesAsync(target, paths);
        };
        _list.ItemDrag += (_, _) => StartDragOut();
    }

    private static bool IsFolderTarget(BrowserItem i) =>
        i.Kind is ItemKind.FileSystemFolder or ItemKind.ArchiveDirectory or ItemKind.Archive;

    /// <summary>Where dropped files would go: the folder row under the mouse, else the folder being shown.</summary>
    private BrowserItem? DropTarget(DragEventArgs e)
    {
        if (_session == null || e.Data?.GetDataPresent(DataFormats.FileDrop) != true) return null;
        var p = _list.PointToClient(new Point(e.X, e.Y));
        int row = _list.HitTest(p).Item?.Index ?? -1;
        if (row >= 0 && row < _rows.Count && _rows[row].Item is { } item && IsFolderTarget(item))
            return IsOwnDragTarget(item) ? null : item;
        // dragging from this list back onto the same folder does nothing
        return _current is { } cur && IsFolderTarget(cur) && !IsOwnDragTarget(cur) ? cur : null;
    }

    /// <summary>Puts files from disk into a folder or archive folder. Returns true when they were added.</summary>
    private async Task<bool> DropFilesAsync(BrowserItem target, string[] paths)
    {
        // OpenIV packages go to the converter / installer
        var package = paths.FirstOrDefault(p => Path.GetExtension(p).ToLowerInvariant() is ".oiv");
        if (package != null) { ShowConverter(package); return false; }

        var converted = await ConvertLegacyIfNeededAsync(paths);
        if (converted == null) return false;
        if (target.Kind == ItemKind.FileSystemFolder) return await CopyToDiskFolderAsync(target, converted);
        return await ImportPathsAsync(converted, target);
    }

    // ---------------------------------------------------------------- Legacy → Enhanced

    private void ShowConverter(string? input = null) => new ConverterForm(InstallPackageAsync, input).Show(this);

    /// <summary>Installs a converted package's files into the mods folder (called by the converter window).</summary>
    private async Task<ModInstaller.Result?> InstallPackageAsync(IReadOnlyList<OivTarget> targets, Action<string> status)
    {
        if (_session == null) return null;
        if (_busy) { MessageBox.Show(this, "Program şu an başka bir işlem yapıyor, biraz sonra tekrar deneyin.", "Kur"); return null; }
        if (!ModsFolder.IsLoaderInstalled(_session.GameFolder))
        {
            if (MessageBox.Show(this, "Kurulum mods klasörüne yapılır; bunun için mods yükleyicisi (ASI yükleyici + RageOpenV.asi) kurulu olmalı.\n\nŞimdi kurulsun mu?",
                    "Mods yükleyicisi", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return null;
            if (!await LoaderDownloadUi.EnsureAsync(this, ModsFolder.LoaderFiles, SetStatus)) return null;
            try { ModsFolder.InstallLoader(_session.GameFolder); UpdateModsStatus(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Mods yükleyicisi", MessageBoxButtons.OK, MessageBoxIcon.Error); return null; }
        }
        var session = _session;
        var editor = Editor;
        var progress = new Progress<string>(s => { SetStatus(s); status(s); });
        SetBusy(true, "Paket kuruluyor…");
        try
        {
            if (!NgEncryption.IsReady) status("İlk kurulum: şifreleme anahtarları hazırlanıyor (1–2 dakika)…");
            return await Task.Run(() => ModInstaller.Install(session, editor, targets, s => ((IProgress<string>)progress).Report(s)));
        }
        finally
        {
            SetBusy(false);
            if (_current != null) await ReloadAndNavigateAsync(_current.DisplayPath);
            SetStatus("Paket kurulumu bitti.");
        }
    }

    /// <summary>
    /// Legacy models/textures dropped or imported are offered for conversion first (Enhanced can't load them).
    /// Returns the paths to use (converted copies, or the originals), or null when cancelled.
    /// </summary>
    private async Task<string[]?> ConvertLegacyIfNeededAsync(string[] paths)
    {
        List<string> legacy;
        try { legacy = await Task.Run(() => ModConverter.FindLegacyFiles(paths)); }
        catch { return paths; }
        if (legacy.Count == 0) return paths;
        var list = string.Join("\n", legacy.Take(10).Select(Path.GetFileName)) + (legacy.Count > 10 ? "\n…" : "");
        var answer = MessageBox.Show(this,
            $"{legacy.Count} dosya GTA V Legacy biçiminde; Enhanced bunları okuyamaz:\n\n{list}\n\n" +
            "Önce Enhanced biçimine dönüştürülsün mü? (önerilen)\n\nEvet: dönüştürülmüş kopyalar eklenir (asıl dosyalarınız değişmez).\nHayır: olduğu gibi eklenir.",
            "Legacy dosyaları", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (answer == DialogResult.Cancel) return null;
        if (answer == DialogResult.No) return paths;

        var temp = Path.Combine(Path.GetTempPath(), "EnhancedExplorer", "donustur", DateTime.Now.Ticks.ToString());
        SetBusy(true, "Legacy dosyaları dönüştürülüyor…");
        try
        {
            var result = new List<string>();
            var errors = new List<string>();
            await Task.Run(() =>
            {
                foreach (var p in paths)
                {
                    var r = ModConverter.Convert(p, temp, copyOthers: true);
                    errors.AddRange(r.Errors);
                    result.Add(Path.Combine(temp, Path.GetFileName(p.TrimEnd('\\'))));
                }
            });
            if (errors.Count > 0)
            {
                MessageBox.Show(this, "Bazı dosyalar dönüştürülemedi, işlem yapılmadı:\n\n" + string.Join("\n", errors.Take(8)),
                    "Dönüştürme hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return null;
            }
            SetStatus($"{legacy.Count} Legacy dosyası Enhanced biçimine dönüştürüldü.");
            return result.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray();
        }
        finally { SetBusy(false); }
    }

    /// <summary>
    /// Drag items out (to Windows Explorer, the desktop, or another folder in this program).
    /// Archive files are extracted to a temp folder first; files on disk are dragged as they are.
    /// </summary>
    private void StartDragOut(IReadOnlyList<BrowserItem>? chosen = null, Control? source = null)
    {
        var items = chosen ?? SelectedItems();
        if (items.Count == 0 || _session == null || _busy) return;
        _dragSourceFolders = items.Select(i => Path.GetDirectoryName(i.DisplayPath) ?? "").Concat(items.Select(i => i.DisplayPath))
                                  .ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> paths;
        if (items.All(i => i.FileSystemPath != null && i.Entry == null))
            paths = items.Select(i => i.FileSystemPath!).ToList();
        else
        {
            long size = items.Sum(i => i.UncompressedSize ?? i.Size);
            if (size > 512L * 1024 * 1024 && MessageBox.Show(this,
                    $"Sürüklenen öğeler büyük ({FileTypes.FormatSize(size)}); önce çıkarılmaları gerekiyor. Devam edilsin mi?",
                    "Sürükle", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var dir = Path.Combine(Path.GetTempPath(), "EnhancedExplorer", "surukle", DateTime.Now.Ticks.ToString());
            Directory.CreateDirectory(dir);
            UseWaitCursor = true;
            try
            {
                var result = new Exporter(_session).Export(items, dir, null);
                if (result.Failures.Count > 0) SetStatus("Bazı öğeler çıkarılamadı: " + result.Failures[0]);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Sürükle", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
            finally { UseWaitCursor = false; }
            paths = Directory.GetFileSystemEntries(dir).ToList();
        }
        if (paths.Count == 0) return;
        _draggingOut = true;
        try { (source ?? _list).DoDragDrop(new DataObject(DataFormats.FileDrop, paths.ToArray()), DragDropEffects.Copy); }
        finally { _draggingOut = false; _dragSourceFolders = null; }
    }

    /// <summary>While dragging from this program: the source folder and dragged items (dropping onto them does nothing).</summary>
    private HashSet<string>? _dragSourceFolders;

    private bool IsOwnDragTarget(BrowserItem target) =>
        _draggingOut && _dragSourceFolders != null && _dragSourceFolders.Contains(target.DisplayPath);

    // ---------------------------------------------------------------- folder tree: right-click menu and drag-drop

    private TreeNode? _treeDropNode;

    private void SetupTree()
    {
        _tree.ContextMenuStrip = BuildContextMenu(fromTree: true);
        // right-click selects the node first (like Windows Explorer)
        _tree.NodeMouseClick += (_, e) => { if (e.Button == MouseButtons.Right && e.Node != null) _tree.SelectedNode = e.Node; };

        _tree.AllowDrop = true;
        _tree.ItemDrag += (_, e) =>
        {
            if (e.Item is TreeNode { Tag: BrowserItem item } && item.DisplayPath.Length > 0) StartDragOut(new[] { item }, _tree);
        };
        _tree.DragEnter += (_, e) => e.Effect = TreeDropTarget(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        _tree.DragOver += (_, e) =>
        {
            var node = TreeDropNode(e);
            e.Effect = node != null ? DragDropEffects.Copy : DragDropEffects.None;
            HighlightDropNode(node);
        };
        _tree.DragLeave += (_, _) => HighlightDropNode(null);
        _tree.DragDrop += async (_, e) =>
        {
            var target2 = TreeDropTarget(e);
            HighlightDropNode(null);
            if (target2 != null && e.Data?.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
                await DropFilesAsync(target2, paths);
        };
    }

    private TreeNode? TreeDropNode(DragEventArgs e)
    {
        if (_session == null || e.Data?.GetDataPresent(DataFormats.FileDrop) != true) return null;
        var node = _tree.GetNodeAt(_tree.PointToClient(new Point(e.X, e.Y)));
        if (node?.Tag is not BrowserItem item || !IsFolderTarget(item) || IsOwnDragTarget(item)) return null;
        return node;
    }

    private BrowserItem? TreeDropTarget(DragEventArgs e) => TreeDropNode(e)?.Tag as BrowserItem;

    private void HighlightDropNode(TreeNode? node)
    {
        if (_treeDropNode == node) return;
        if (_treeDropNode != null) { _treeDropNode.BackColor = Color.Empty; _treeDropNode.ForeColor = Color.Empty; }
        _treeDropNode = node;
        if (node != null) { node.BackColor = Theme.Selection; node.ForeColor = Theme.Text; }
    }

    // ---------------------------------------------------------------- loose files on disk (game folder, mods folder)

    /// <summary>A real file or folder on disk (not inside an archive), including top-level .rpf files.</summary>
    private static bool IsDiskItem(BrowserItem i) =>
        i.FileSystemPath != null && i.Entry == null && i.DisplayPath.Length > 0 &&
        i.Kind is ItemKind.FileSystemFile or ItemKind.FileSystemFolder or ItemKind.Archive;

    /// <summary>Original game file (outside the mods folder): changing it can break the game.</summary>
    private bool IsOriginalGamePath(string path) =>
        _session != null && path.StartsWith(_session.GameFolder, StringComparison.OrdinalIgnoreCase) && !ModsFolder.IsInMods(_session.GameFolder, path);

    private bool ConfirmOriginalChange(IEnumerable<string> paths, string what)
    {
        var originals = paths.Where(IsOriginalGamePath).ToList();
        if (originals.Count == 0) return true;
        return MessageBox.Show(this,
            $"Bu öğeler oyunun orijinal dosyaları (mods klasöründe değil):\n\n{string.Join("\n", originals.Take(10).Select(p => Path.GetRelativePath(_session!.GameFolder, p)))}\n\n" +
            $"{what} oyunu bozabilir; düzeltmek için Epic'te \"Doğrula\" gerekebilir. Modlar için mods klasörünü kullanın.\n\nYine de devam edilsin mi?",
            what + " — orijinal oyun dosyası", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private bool GameRunningBlocks()
    {
        if (!ArchiveEditor.IsGameRunning()) return false;
        MessageBox.Show(this, "GTA V Enhanced açıkken oyun klasöründeki dosyalar değiştirilemez. Önce oyunu kapatın.", "Oyun açık",
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return true;
    }

    private async Task<bool> CopyToDiskFolderAsync(BrowserItem folder, string[] paths)
    {
        if (!EnsureEditMode("Dosya ekleme") || GameRunningBlocks()) return false;
        var dest = folder.FileSystemPath!;
        var targets = paths.Select(p => Path.Combine(dest, Path.GetFileName(p.TrimEnd('\\')))).ToList();
        // adding new files (e.g. .asi plugins) is fine; overwriting original game files gets a warning
        if (!ConfirmOriginalChange(targets.Where(t => File.Exists(t) || Directory.Exists(t)), "Orijinal dosyanın üzerine yazmak")) return false;
        var existing = targets.Where(t => File.Exists(t) || Directory.Exists(t)).Select(Path.GetFileName).ToList();
        if (existing.Count > 0 && MessageBox.Show(this, $"Bu adlarda öğeler zaten var ve üzerine yazılacak:\n\n{string.Join("\n", existing.Take(15))}\n\nDevam edilsin mi?",
                "Üzerine yaz", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;

        SetBusy(true, "Kopyalanıyor…");
        int count = 0;
        bool ok = false;
        try
        {
            await Task.Run(() => { foreach (var p in paths) count += CopyPath(p, dest); });
            foreach (var t in targets) _session!.ForgetArchive(t);
            SetStatus($"{count} dosya kopyalandı → {folder.DisplayPath}");
            ok = true;
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Kopyalanamadı", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        finally { SetBusy(false); }
        if (_current != null) await ReloadAndNavigateAsync(_current.DisplayPath);
        return ok;
    }

    private static int CopyPath(string source, string destDir)
    {
        var name = Path.GetFileName(source.TrimEnd('\\'));
        if (Directory.Exists(source))
        {
            var sub = Path.Combine(destDir, name);
            Directory.CreateDirectory(sub);
            return Directory.GetFileSystemEntries(source).Sum(child => CopyPath(child, sub));
        }
        File.Copy(source, Path.Combine(destDir, name), true);
        return 1;
    }

    private async Task RenameOnDiskAsync(BrowserItem item)
    {
        var path = item.FileSystemPath!;
        var name = Prompt.Show(this, "Yeniden adlandır", $"\"{item.Name}\" için yeni ad:", item.Name);
        if (name == null || name == item.Name) return;
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { MessageBox.Show(this, "Bu ad geçersiz karakter içeriyor.", "Yeniden adlandır"); return; }
        if (GameRunningBlocks() || !ConfirmOriginalChange(new[] { path }, "Yeniden adlandırmak")) return;
        var target = Path.Combine(Path.GetDirectoryName(path)!, name);
        try
        {
            _session!.ForgetArchive(path);
            if (Directory.Exists(path)) Directory.Move(path, target); else File.Move(path, target);
            SetStatus($"Yeniden adlandırıldı: {item.Name} → {name}");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Yeniden adlandırılamadı", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        if (_current != null) await ReloadAndNavigateAsync(_current.DisplayPath);
    }

    private async Task DeleteOnDiskAsync(IReadOnlyList<BrowserItem> items, bool confirm = true)
    {
        var paths = items.Select(i => i.FileSystemPath!).ToList();
        var list = string.Join("\n", items.Take(15).Select(i => i.Name)) + (items.Count > 15 ? "\n…" : "");
        if (confirm && MessageBox.Show(this, $"{items.Count} öğe Geri Dönüşüm Kutusu'na taşınsın mı?\n\n{list}", "Sil",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        if (GameRunningBlocks() || !ConfirmOriginalChange(paths, "Silmek")) return;
        SetBusy(true, "Siliniyor…");
        try
        {
            await Task.Run(() =>
            {
                foreach (var p in paths)
                {
                    _session!.ForgetArchive(p);
                    if (Directory.Exists(p))
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(p, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    else if (File.Exists(p))
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(p, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
            });
            SetStatus($"{items.Count} öğe Geri Dönüşüm Kutusu'na taşındı.");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Silinemedi", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        finally { SetBusy(false); }
        if (_current != null) await ReloadAndNavigateAsync(_current.DisplayPath);
    }

    private void ToggleEditMode()
    {
        if (!EditMode)
        {
            if (_session == null) return;
            if (!_editWarningAccepted)
            {
                var answer = MessageBox.Show(this,
                    "Önerilen: önce \"ASI Yöneticisi\" ile mods yükleyicisini kurun. O zaman değişiklikler orijinal arşive değil, " +
                    "mods klasöründeki bir kopyaya yazılır ve boyut / düzen sınırı olmaz (model değiştirme, dosya ekleme dahil).\n\n" +
                    "Yükleyici yoksa: dosya değiştirmeler (metin, meta, doku) mümkünse arşivin düzeni korunarak \"yerinde\" yazılır; " +
                    "bu yöntem oyunda çalıştı. Dosya ekleme, silme, yeniden adlandırma ve yerine sığmayan değişiklikler " +
                    "arşivin düzenini değiştirir; bu yöntemle oyun açılışta çökmüştü, program böyle durumlarda ayrıca sorar.\n\n" +
                    "Düzenleme modu oyunun orijinal arşiv dosyalarını değiştirir.\n\n" +
                    "• Bir arşiv ilk kez değiştirilmeden önce orijinali otomatik yedeklenir, \"Yedekler…\" ile geri yüklenebilir. " +
                    "Yedek, arşivin boyutu kadar yer kaplar (örneğin update.rpf ≈ 3 GB).\n" +
                    "• İlk değişiklikte şifreleme anahtarları hesaplanır (yalnızca bir kez, 1–2 dakika).\n" +
                    "• Oyun açıkken değişiklik yapılamaz.\n" +
                    "• Değişiklikler yalnızca hikaye modu içindir. Değiştirilmiş dosyalarla GTA Online'a girmeyin.\n" +
                    "• Epic'te \"Doğrula\" ve oyun güncellemeleri değişikliklerin üzerine yazabilir.\n\n" +
                    "Düzenleme modu açılsın mı?",
                    "Düzenleme modu", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (answer != DialogResult.Yes) return;
                _editWarningAccepted = true;
            }
            _editModeButton.Checked = true;
        }
        else _editModeButton.Checked = false;

        _editModeButton.Text = EditMode ? "Düzenleme: AÇIK" : "Düzenleme modu";
        Text = EditMode ? "Enhanced Explorer — DÜZENLEME MODU" : "Enhanced Explorer";
        SetStatus(EditMode
            ? "Düzenleme modu açık. Görüntüleyicilerde kaydetme / doku değiştirme etkin (açık pencereleri yeniden açın)."
            : "Düzenleme modu kapalı (salt okunur).");
    }

    // ---------------------------------------------------------------- the one place edits run

    /// <summary>
    /// Runs an edit in the background with status updates, shows errors, then reloads the view.
    /// The edit is first tried without allowing layout changes (the archive keeps its original
    /// layout, the way that works in game). If it can only be done by restructuring the archive,
    /// the user is warned and asked; the default answer is No. Returns true on success.
    /// </summary>
    private async Task<bool> RunEditAsync(string what, Func<ArchiveEditor, Action<string>, bool, WriteSafety?> edit,
        bool requireEditMode = true, Func<string?>? extraWarning = null, IReadOnlyList<BrowserItem>? targets = null)
    {
        if (_session == null || _busy) return false;
        if (requireEditMode && !EnsureEditMode(what)) return false;

        var location = _current?.DisplayPath ?? string.Empty;
        var editor = Editor;
        var progress = new Progress<string>(SetStatus);
        void Status(string s) => ((IProgress<string>)progress).Report(s);

        _redirectToMods = false;
        if (targets is { Count: > 0 })
        {
            var decision = await DecideModsRedirectAsync(targets, Status);
            if (decision == null) return false;
            _redirectToMods = decision.Value;
            if (_redirectToMods && !location.StartsWith(ModsFolder.FolderName + "\\", StringComparison.OrdinalIgnoreCase)
                && _current is { } cur && editor.IsOriginalArchiveItem(cur))
                location = ModsFolder.ModDisplayPathFor(location);
        }

        bool ok = false, allowLayout = false;
        WriteSafety? safety = null;
        while (true)
        {
            SetBusy(true, what + "…");
            if (!NgEncryption.IsReady) SetStatus(what + "… (ilk düzenleme: şifreleme anahtarları hazırlanıyor, 1–2 dakika sürebilir)");
            LayoutChangeRequiredException? layout = null;
            try
            {
                bool allow = allowLayout;
                safety = await Task.Run(() => edit(editor, Status, allow));
                ok = true;
            }
            catch (LayoutChangeRequiredException ex) { layout = ex; }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, what + " başarısız", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { SetBusy(false); }

            if (layout == null || allowLayout) break;
            var answer = MessageBox.Show(this,
                layout.Message + (extraWarning?.Invoke() is { } extra ? "\n\n" + extra : "") +
                "\n\nYine de bu şekilde yazılsın mı? (Orijinal arşiv yedekte durur; oyun açılmazsa \"Yedekler…\" ile geri yükleyin.)",
                what + " — oyunda çökme riski", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) break;
            allowLayout = true;
        }

        bool redirected = _redirectToMods;
        _redirectToMods = false;
        await ReloadAndNavigateAsync(location);
        SetStatus(ok
            ? $"{what} — kaydedildi" + (redirected ? " (mods klasöründeki kopyaya; orijinal arşiv değişmedi)." : safety is { } s ? $": {s.Describe()}." : ".")
            : what + " — yapılmadı.");
        return ok;
    }

    // ---------------------------------------------------------------- mods folder

    private bool _redirectToMods;

    /// <summary>While an edit runs with mods redirection on, maps an item to the same item in its mods copy.</summary>
    private BrowserItem M(BrowserItem item)
    {
        if (!_redirectToMods || !Editor.IsOriginalArchiveItem(item)) return item;
        return _session!.Resolve(ModsFolder.ModDisplayPathFor(item.DisplayPath))
               ?? throw new EditException("mods kopyasında bulunamadı: " + item.DisplayPath);
    }

    /// <summary>
    /// For items in original archives, when the mods loader is installed: edit a copy in the mods
    /// folder instead (asked once per archive; afterwards the existing copy is always used).
    /// Returns true = use mods copies, false = edit the originals, null = cancelled.
    /// </summary>
    private async Task<bool?> DecideModsRedirectAsync(IReadOnlyList<BrowserItem> targets, Action<string> status)
    {
        var game = _session!.GameFolder;
        if (!ModsFolder.IsLoaderInstalled(game)) return false;
        var roots = targets.Where(Editor.IsOriginalArchiveItem).Select(ArchiveEditor.RootArchivePath).OfType<string>()
                           .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (roots.Count == 0) return false;

        var missing = roots.Where(r => !File.Exists(ModsFolder.ModPathFor(game, r))).ToList();
        if (missing.Count > 0)
        {
            long bytes = missing.Sum(r => new FileInfo(r).Length);
            var names = string.Join("\n", missing.Select(r => "• " + Path.GetRelativePath(game, r)));
            var answer = MessageBox.Show(this,
                $"Bu dosya oyunun orijinal arşivinde:\n{names}\n\n" +
                $"Arşiv mods klasörüne kopyalanıp ({FileTypes.FormatSize(bytes)}) değişiklik kopyaya yazılsın mı?\n\n" +
                "Evet (önerilen): orijinal dosyalar hiç değişmez. Mods yükleyicisi oyunda kopyayı okur; " +
                "dosya ekleme, büyük dosyalar ve model değiştirme de bu şekilde çalışır. Modu kaldırmak için kopyayı silmek yeter.\n" +
                "Hayır: orijinal arşivde düzenlenir (eski yöntem).",
                "mods klasörü", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) return null;
            if (answer == DialogResult.No) return false;

            if (ArchiveEditor.IsGameRunning())
            {
                MessageBox.Show(this, "Oyun açıkken kopyalanamaz. Önce oyunu kapatın.", "mods klasörü", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
            SetBusy(true, "mods klasörüne kopyalanıyor…");
            try { await Task.Run(() => { foreach (var r in missing) ModsFolder.EnsureCopy(game, r, status); }); }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Kopyalanamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return null;
            }
            finally { SetBusy(false); }
        }
        return true;
    }

    private void ShowAsiManager()
    {
        if (_session == null) return;
        using (var form = new AsiManagerForm(_session.GameFolder)) form.ShowDialog(this);
        UpdateModsStatus();
        if (_current != null && _current.Kind == ItemKind.FileSystemFolder) _ = RefreshAsync();
    }

    /// <summary>The folder being shown, if files can be put into it (an archive folder or a folder on disk).</summary>
    private BrowserItem? CurrentEditableFolder =>
        _current is { Kind: ItemKind.Archive or ItemKind.ArchiveDirectory or ItemKind.FileSystemFolder } ? _current : null;

    private BrowserItem? RequireEditableFolder(string what)
    {
        var folder = CurrentEditableFolder;
        if (folder == null)
        {
            MessageBox.Show(this, "Önce soldan bir klasör ya da .rpf arşivi açın.", what, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return null;
        }
        return EnsureEditMode(what) ? folder : null;
    }

    // ---------------------------------------------------------------- operations

    private async Task ImportFilesAsync(BrowserItem? into = null)
    {
        var dest = into != null ? (EnsureEditMode("Dosya ekleme") ? into : null) : RequireEditableFolder("Dosya ekleme");
        if (dest == null) return;
        using var dialog = new OpenFileDialog { Multiselect = true, Title = $"\"{dest.Name}\" içine eklenecek dosyalar" };
        if (dialog.ShowDialog(this) == DialogResult.OK) await DropFilesAsync(dest, dialog.FileNames);
    }

    private async Task ImportFolderAsync()
    {
        var dest = RequireEditableFolder("Klasör ekleme");
        if (dest == null) return;
        using var dialog = new FolderBrowserDialog { Description = $"\"{dest.Name}\" içine eklenecek klasör (içindekilerle birlikte)", UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) await DropFilesAsync(dest, new[] { dialog.SelectedPath });
    }

    private async Task<bool> ImportPathsAsync(string[] paths, BrowserItem dest)
    {
        if (!EnsureEditMode("Arşive dosya ekleme")) return false;
        var children = dest == _current ? _children : await LoadChildrenAsync(dest);
        var existing = children.Where(c => paths.Any(p => string.Equals(Path.GetFileName(p.TrimEnd('\\')), c.Name, StringComparison.OrdinalIgnoreCase)))
                                .Select(c => c.Name).ToList();
        if (existing.Count > 0 && MessageBox.Show(this,
                $"Bu adlarda öğeler zaten var ve değiştirilecek:\n\n{string.Join("\n", existing.Take(15))}{(existing.Count > 15 ? "\n…" : "")}\n\nDevam edilsin mi?",
                "Üzerine yaz", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;

        int added = 0;
        if (!await RunEditAsync($"{dest.Name} içine ekleniyor", (ed, st, allow) => { added = ed.Import(M(dest), paths, st, allow); return WriteSafety.LayoutChanged; }, targets: [dest]))
            return false;
        SetStatus($"{added} dosya eklendi → {dest.DisplayPath}");
        return true;
    }

    private async Task NewFolderAsync(BrowserItem? into = null)
    {
        var dest = into != null ? (EnsureEditMode("Yeni klasör") ? into : null) : RequireEditableFolder("Yeni klasör");
        if (dest == null) return;
        var name = Prompt.Show(this, "Yeni klasör", "Klasör adı:", "yeni_klasor");
        if (string.IsNullOrWhiteSpace(name)) return;
        if (dest.Kind == ItemKind.FileSystemFolder)
        {
            try { Directory.CreateDirectory(Path.Combine(dest.FileSystemPath!, name)); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Klasör oluşturulamadı", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            await ReloadAndNavigateAsync(dest.DisplayPath);
            return;
        }
        await RunEditAsync("Klasör oluşturuluyor", (ed, st, allow) => { ed.CreateFolder(M(dest), name, st, allow); return WriteSafety.LayoutChanged; }, targets: [dest]);
    }

    private async Task RenameSelectedAsync(IReadOnlyList<BrowserItem>? chosen = null)
    {
        var items = chosen ?? SelectedItems();
        if (items.Count != 1)
        {
            if (items.Count == 0) SetStatus("Yeniden adlandırmak için bir öğe seçin.");
            return;
        }
        var item = items[0];
        if (!IsArchiveItem(item) && !IsDiskItem(item))
        {
            MessageBox.Show(this, "Bu öğe yeniden adlandırılamaz.", "Yeniden adlandır", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!EnsureEditMode("Yeniden adlandırma")) return;
        if (IsDiskItem(item)) { await RenameOnDiskAsync(item); return; }
        var name = Prompt.Show(this, "Yeniden adlandır", $"\"{item.Name}\" için yeni ad:", item.Name);
        if (name != null && name != item.Name)
            await RunEditAsync("Yeniden adlandırılıyor", (ed, st, allow) => { ed.Rename(M(item), name, st, allow); return WriteSafety.LayoutChanged; }, targets: [item]);
    }

    private async Task DeleteSelectedAsync(IReadOnlyList<BrowserItem>? chosen = null, bool confirm = true)
    {
        var selected = chosen ?? SelectedItems();
        if (selected.Count == 0) { SetStatus("Silmek için öğe seçin."); return; }
        if (!EnsureEditMode("Silme")) return;
        var disk = selected.Where(IsDiskItem).ToList();
        if (disk.Count > 0) { await DeleteOnDiskAsync(disk, confirm); return; }
        var items = selected.Where(IsArchiveItem).ToList();
        if (items.Count == 0) return;
        var list = string.Join("\n", items.Take(15).Select(i => i.Name)) + (items.Count > 15 ? "\n…" : "");
        if (confirm && MessageBox.Show(this, $"{items.Count} öğe arşivden silinsin mi?\n\n{list}\n\n(Orijinal arşiv yedekte durur, \"Yedekler…\" ile geri dönülebilir.)",
                "Sil", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        await RunEditAsync($"{items.Count} öğe siliniyor", (ed, st, allow) => { ed.Delete(items.Select(M).ToList(), st, allow); return WriteSafety.LayoutChanged; }, targets: items);
    }

    private async Task ReplaceSelectedFromFileAsync()
    {
        var items = SelectedItems();
        if (items.Count != 1 || items[0].Kind != ItemKind.ArchiveFile)
        {
            SetStatus("Değiştirmek için arşiv içinden bir dosya seçin.");
            return;
        }
        if (!EnsureEditMode("Dosyayı değiştirme")) return;
        var item = items[0];
        using var dialog = new OpenFileDialog { Title = $"\"{item.Name}\" yerine konacak dosya", FileName = item.Name };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var source = (await ConvertLegacyIfNeededAsync(new[] { dialog.FileName }))?.FirstOrDefault();
        if (source == null) return;
        var data = File.ReadAllBytes(source);
        bool hasRsc7 = data.Length >= 4 && BitConverter.ToUInt32(data, 0) == 0x37435352;
        if (item.IsResource && !hasRsc7)
        {
            MessageBox.Show(this, $"{item.Name} bir kaynak dosyası (model/doku). Seçtiğiniz dosya bu biçimde değil (RSC7 başlığı yok).\n\n" +
                                  "Bu programdan, OpenIV'den veya CodeWalker'dan dışa aktarılmış bir dosya kullanın.",
                "Değiştir", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await RunEditAsync($"{item.Name} değiştiriliyor", (ed, st, allow) => ed.ReplaceFile(M(item), data, st, allow), targets: [item]);
    }

    // ---------------------------------------------------------------- viewer callbacks

    private async Task<bool> SaveTextFromViewerAsync(BrowserItem item, TextContent original, string edited)
    {
        byte[] data;
        try
        {
            data = ArchiveEditor.TextToFileData(original, edited);
            // plain text: keep the exact original length (the game checks sizes against its own cache)
            if (original.Format == null && item.UncompressedSize is long len && data.Length != len)
            {
                var fitted = ArchiveEditor.FitTextToLength(edited, (int)len);
                if (fitted != null) data = fitted;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Kaydedilemedi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        // the item shown in the viewer may be stale after an earlier save; look it up again
        var fresh = _session?.Resolve(item.DisplayPath) ?? item;
        return await RunEditAsync($"{item.Name} kaydediliyor", (ed, st, allow) => ed.ReplaceFile(M(fresh), data, st, allow),
            targets: [fresh],
            extraWarning: () => "İpucu: program metni otomatik olarak orijinal uzunluğa getirmeye çalışır (boşluk ekleyerek ya da girintileri kısaltarak). " +
                                "Bu mesajı görüyorsanız metin çok uzadı; bir şeyler silip tekrar deneyin.");
    }

    /// <summary>Replaces a texture in a .ytd. Returns the freshly read .ytd item, or null on failure.</summary>
    private async Task<BrowserItem?> ReplaceTextureFromViewerAsync(BrowserItem ytd, string textureName, byte[] dds)
    {
        var fresh = _session?.Resolve(ytd.DisplayPath) ?? ytd;
        string? pixelFailure = null;
        byte[]? data = null;
        bool toMods = false;
        bool ok = await RunEditAsync($"{textureName} dokusu değiştiriliyor", (ed, st, allow) =>
        {
            st("Doku hazırlanıyor…");
            var target = M(fresh);
            toMods = !ReferenceEquals(target, fresh);
            data ??= ArchiveEditor.ReplaceTexture(target, textureName, dds, out pixelFailure);
            return ed.ReplaceFile(target, data, st, allow);
        }, targets: [fresh], extraWarning: () => pixelFailure != null
            ? $"Doku yerinde değiştirilemedi: {pixelFailure}.\nOrijinalle aynı biçim, boyut ve mip sayısında bir DDS verirseniz doku arşiv düzeni korunarak değiştirilebilir."
            : "Yeni doku orijinalden daha az sıkışıyor (daha ayrıntılı bir görüntü), bu yüzden eski yerine sığmıyor.");
        return ok ? _session?.Resolve(toMods ? ModsFolder.ModDisplayPathFor(ytd.DisplayPath) : ytd.DisplayPath) : null;
    }

    // ---------------------------------------------------------------- backups

    private void ShowBackups()
    {
        if (_session == null) return;
        using var form = new BackupsForm(Editor, async record =>
            await RunEditAsync($"{record.RelativePath} geri yükleniyor", (ed, st, _) => { ed.Restore(record, st); return null; }, requireEditMode: false));
        form.ShowDialog(this);
    }

    private static bool IsArchiveItem(BrowserItem item) =>
        item.Kind is ItemKind.ArchiveFile or ItemKind.ArchiveDirectory || (item.Kind == ItemKind.Archive && item.Entry != null);
}
