using System.Collections.Specialized;
using EnhancedExplorer.Core;

namespace EnhancedExplorer;

// Windows Explorer-style right-click menu (list and tree): open, cut / copy / paste, delete, rename,
// New ▸ folder / text document, properties. Copy and paste go through the Windows clipboard, so files
// can be copied between this program and Windows Explorer in both directions.
internal sealed partial class MainForm
{
    /// <summary>Items cut with Ctrl+X: deleted from their old place after a successful paste.</summary>
    private List<BrowserItem>? _cutItems;
    private StringCollection? _cutPaths;

    /// <summary>What a menu acts on: the clicked items, and the folder that Paste / New go into.</summary>
    private (List<BrowserItem> Items, BrowserItem? Folder) MenuContext(bool fromTree)
    {
        if (fromTree)
        {
            if (_tree.SelectedNode?.Tag is not BrowserItem node) return (new(), null);
            return (node.DisplayPath.Length == 0 ? new() : new() { node }, IsFolderTarget(node) ? node : null);
        }
        var items = SelectedItems();
        // right-click on one folder: paste goes into it (like Explorer); otherwise into the folder shown
        var folder = items.Count == 1 && IsFolderTarget(items[0]) ? items[0] : CurrentEditableFolder;
        return (items, folder);
    }

    private ContextMenuStrip BuildContextMenu(bool fromTree)
    {
        var menu = new ContextMenuStrip { Renderer = Theme.CreateRenderer(), ShowImageMargin = true };
        List<BrowserItem> items = new();
        BrowserItem? folder = null;

        ToolStripMenuItem Item(string text, string glyph, Func<Task> action, string? keys = null)
        {
            var mi = new ToolStripMenuItem(text, G(glyph), async (_, _) => await action());
            if (keys != null) mi.ShortcutKeyDisplayString = keys;
            return mi;
        }

        var open = Item("Aç", "", async () =>
        {
            if (items.Count == 0) return;
            if (fromTree) await NavigateToAsync(items[0].DisplayPath);
            else await OpenItemAsync(items[0]);
        });
        open.Font = new Font(open.Font, FontStyle.Bold);
        var asText = Item("Metin / hex olarak görüntüle", "", async () => { if (items.FirstOrDefault() is { CanExpand: false } i) await OpenViewerAsync(i, textOnly: true); });
        var textures = Item("Dokuları görüntüle", "", async () => { if (items.FirstOrDefault() is { } i) await OpenViewerAsync(i, textOnly: false, texturesOnly: true); });
        var showInExplorer = Item("Windows Gezgini'nde göster", "", () =>
        {
            var p = items.FirstOrDefault()?.FileSystemPath ?? folder?.FileSystemPath ?? _session?.GameFolder;
            if (p != null) System.Diagnostics.Process.Start("explorer.exe", Directory.Exists(p) ? $"\"{p}\"" : $"/select,\"{p}\"");
            return Task.CompletedTask;
        });

        var cut = Item("Kes", "", () => CopyToClipboardAsync(items, cut: true), "Ctrl+X");
        var copy = Item("Kopyala", "", () => CopyToClipboardAsync(items, cut: false), "Ctrl+C");
        var paste = Item("Yapıştır", "", () => PasteAsync(folder), "Ctrl+V");

        var delete = Item("Sil", "", () => DeleteSelectedAsync(items), "Del");
        var rename = Item("Yeniden adlandır", "", () => RenameSelectedAsync(items), "F2");
        var replace = Item("Dosyadan değiştir…", "", () => ReplaceSelectedFromFileAsync());

        var newMenu = new ToolStripMenuItem("Yeni", G(""));
        newMenu.DropDownItems.Add(Item("Klasör", "", () => NewFolderAsync(folder)));
        newMenu.DropDownItems.Add(Item("Metin belgesi", "", () => NewTextFileAsync(folder)));
        newMenu.DropDownItems.Add(new ToolStripSeparator());
        newMenu.DropDownItems.Add(Item("Dosya ekle (bilgisayardan)…", "", () => ImportFilesAsync(folder)));

        var toMods = Item("mods klasörüne kopyala", "", () => CopySelectedToModsAsync(items.FirstOrDefault()));
        toMods.Image = G("", Theme.Accent);
        var convert = Item("Enhanced biçimine dönüştür…", "", () => { ShowConverter(items.FirstOrDefault()?.FileSystemPath); return Task.CompletedTask; });
        var export = Item("Dışa aktar…", "", () => ExportAsync(items.Count > 0 ? items : folder != null ? new List<BrowserItem> { folder } : new()), "Ctrl+E");
        var copyPath = Item("Yolu kopyala", "", () =>
        {
            var list = items.Count > 0 ? items : folder != null ? new List<BrowserItem> { folder } : new();
            if (list.Count > 0) Clipboard.SetText(string.Join(Environment.NewLine, list.Select(i => i.DisplayPath.Length == 0 ? _session!.GameFolder : i.DisplayPath)));
            return Task.CompletedTask;
        });
        var refresh = Item("Yenile", "", RefreshAsync, "F5");
        var properties = Item("Özellikler", "", () => { ShowProperties(items.FirstOrDefault() ?? folder); return Task.CompletedTask; }, "Alt+Enter");

        ToolStripSeparator Sep() => new();
        var s1 = Sep(); var s2 = Sep(); var s3 = Sep(); var s4 = Sep(); var s5 = Sep();
        menu.Items.AddRange(new ToolStripItem[]
        {
            open, asText, textures, showInExplorer, s1,
            cut, copy, paste, s2,
            delete, rename, replace, s3,
            newMenu, s4,
            toMods, convert, export, copyPath, refresh, s5,
            properties,
        });

        menu.Opening += (_, e) =>
        {
            if (_session == null) { e.Cancel = true; return; }
            (items, folder) = MenuContext(fromTree);
            var first = items.FirstOrDefault();
            bool any = items.Count > 0, one = items.Count == 1;
            bool editable = any && items.All(i => IsArchiveItem(i) || IsDiskItem(i));

            open.Visible = one;
            asText.Visible = one && first is { CanExpand: false };
            textures.Visible = one && first != null && Viewers.HasTextures(first) && first.Extension != "ytd";
            showInExplorer.Visible = (first?.FileSystemPath != null && first.Entry == null) || (!any && folder?.FileSystemPath != null);
            s1.Visible = open.Visible || asText.Visible || textures.Visible || showInExplorer.Visible;

            cut.Visible = copy.Visible = any;
            cut.Enabled = editable;
            paste.Visible = folder != null;
            paste.Enabled = folder != null && Clipboard.ContainsFileDropList();
            s2.Visible = cut.Visible || paste.Visible;

            delete.Visible = rename.Visible = editable;
            rename.Visible = editable && one;
            replace.Visible = one && first?.Kind == ItemKind.ArchiveFile;
            s3.Visible = delete.Visible || replace.Visible;

            newMenu.Visible = folder != null;
            s4.Visible = newMenu.Visible;

            toMods.Visible = one && first!.Kind == ItemKind.Archive && first.Entry == null && first.FileSystemPath != null
                             && !ModsFolder.IsInMods(_session.GameFolder, first.FileSystemPath);
            convert.Visible = one && first!.FileSystemPath != null && first.Entry == null &&
                              (ModConverter.IsLegacyFile(first.FileSystemPath) || Directory.Exists(first.FileSystemPath) ||
                               Path.GetExtension(first.FileSystemPath).ToLowerInvariant() is ".oiv" or ".zip");
            export.Visible = any || (folder != null && folder.Kind != ItemKind.FileSystemFolder);
            properties.Visible = first != null || folder != null;
        };
        return menu;
    }

    private async Task OpenItemAsync(BrowserItem item)
    {
        if (!item.CanExpand) { await OpenViewerAsync(item, textOnly: false); return; }
        await NavigateToAsync(item.DisplayPath);
    }

    // ---------------------------------------------------------------- clipboard

    /// <summary>
    /// Puts items on the Windows clipboard as files (archive files are extracted to a temp folder first),
    /// so they can be pasted here or in Windows Explorer.
    /// </summary>
    private async Task CopyToClipboardAsync(IReadOnlyList<BrowserItem> items, bool cut)
    {
        if (items.Count == 0 || _session == null || _busy) return;
        if (cut && !EnsureEditMode("Kesme")) return;
        List<string> paths;
        if (items.All(i => i.FileSystemPath != null && i.Entry == null))
            paths = items.Select(i => i.FileSystemPath!).ToList();
        else
        {
            long size = items.Sum(i => i.UncompressedSize ?? i.Size);
            if (size > 512L * 1024 * 1024 && MessageBox.Show(this, $"Kopyalanan öğeler büyük ({FileTypes.FormatSize(size)}); önce çıkarılmaları gerekiyor. Devam edilsin mi?",
                    "Kopyala", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var dir = Path.Combine(Path.GetTempPath(), "EnhancedExplorer", "pano", DateTime.Now.Ticks.ToString());
            Directory.CreateDirectory(dir);
            var session = _session;
            SetBusy(true, "Panoya kopyalanıyor…");
            try
            {
                var result = await Task.Run(() => new Exporter(session).Export(items, dir, null));
                if (result.Failures.Count > 0) SetStatus("Bazı öğeler kopyalanamadı: " + result.Failures[0]);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Kopyala", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
            finally { SetBusy(false); }
            paths = Directory.GetFileSystemEntries(dir).ToList();
        }
        if (paths.Count == 0) return;

        var list = new StringCollection();
        list.AddRange(paths.ToArray());
        var data = new DataObject();
        data.SetFileDropList(list);
        // tells Windows Explorer whether this is a cut (move) or a copy
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
        Clipboard.SetDataObject(data, true);
        _cutItems = cut ? items.ToList() : null;
        _cutPaths = cut ? list : null;
        SetStatus(cut ? $"{items.Count} öğe kesildi; yapıştırınca eski yerinden kaldırılacak." : $"{items.Count} öğe kopyalandı.");
    }

    private async Task PasteAsync(BrowserItem? folder)
    {
        folder ??= CurrentEditableFolder;
        if (folder == null || _session == null || !Clipboard.ContainsFileDropList()) return;
        var files = Clipboard.GetFileDropList().Cast<string>().ToArray();
        if (files.Length == 0) return;

        // pasting onto the item itself (or into the same folder it came from) does nothing
        bool isOurCut = _cutPaths != null && _cutItems != null && files.SequenceEqual(_cutPaths.Cast<string>());
        if (isOurCut && _cutItems!.Any(i => string.Equals(Path.GetDirectoryName(i.DisplayPath) ?? "", folder.DisplayPath, StringComparison.OrdinalIgnoreCase)
                                          || string.Equals(i.DisplayPath, folder.DisplayPath, StringComparison.OrdinalIgnoreCase)))
        {
            SetStatus("Kesilen öğeler zaten bu klasörde.");
            return;
        }

        bool ok = await DropFilesAsync(folder, files);
        if (ok && isOurCut)
        {
            var sources = _cutItems!;
            _cutItems = null;
            _cutPaths = null;
            Clipboard.Clear();
            // the sources were read before the paste changed anything; look them up again
            var fresh = sources.Select(s => _session.Resolve(s.DisplayPath)).OfType<BrowserItem>().ToList();
            if (fresh.Count > 0) await DeleteSelectedAsync(fresh, confirm: false);
            SetStatus($"{sources.Count} öğe taşındı → {folder.DisplayPath}");
        }
    }

    // ---------------------------------------------------------------- new text document, properties

    private async Task NewTextFileAsync(BrowserItem? folder)
    {
        folder ??= CurrentEditableFolder;
        if (folder == null) return;
        var name = Prompt.Show(this, "Yeni metin belgesi", "Dosya adı:", "Yeni Metin Belgesi.txt");
        if (string.IsNullOrWhiteSpace(name)) return;
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { MessageBox.Show(this, "Bu ad geçersiz karakter içeriyor.", "Yeni metin belgesi"); return; }
        var dir = Path.Combine(Path.GetTempPath(), "EnhancedExplorer", "yeni", DateTime.Now.Ticks.ToString());
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        File.WriteAllText(path, string.Empty);
        await DropFilesAsync(folder, new[] { path });
    }

    private void ShowProperties(BrowserItem? item)
    {
        if (item == null || _session == null) return;
        var lines = new List<string>
        {
            $"Ad: {(item.DisplayPath.Length == 0 ? "GTA V Enhanced" : item.Name)}",
            $"Tür: {(item.Kind is ItemKind.FileSystemFolder or ItemKind.ArchiveDirectory ? "Klasör" : item.TypeName)}",
            $"Konum: {(item.DisplayPath.Length == 0 ? _session.GameFolder : Path.GetDirectoryName(item.DisplayPath) is { Length: > 0 } d ? d : "(oyun klasörü)")}",
        };
        if (item.FileSystemPath != null && item.Entry == null) lines.Add($"Disk yolu: {item.FileSystemPath}");
        if (item.Kind is not (ItemKind.FileSystemFolder or ItemKind.ArchiveDirectory))
        {
            lines.Add($"Boyut: {FileTypes.FormatSize(item.Size)} ({item.Size:N0} bayt)");
            if (item.UncompressedSize is long u && u != item.Size) lines.Add($"Açık boyut: {FileTypes.FormatSize(u)}");
        }
        if (item.IsEncrypted) lines.Add("Şifreli: evet");
        if (item.IsResource) lines.Add($"Kaynak sürümü: {item.ResourceVersion}");
        if (item.FileSystemPath is { } fp && File.Exists(fp))
        {
            var info = new FileInfo(fp);
            lines.Add($"Değiştirilme: {info.LastWriteTime:g}");
            if (ModConverter.IsConvertibleType(fp))
                lines.Add(ModConverter.IsLegacyFile(fp) ? "Biçim: GTA V Legacy (Enhanced için dönüştürülmeli)" : "Biçim: GTA V Enhanced");
        }
        var root = ArchiveEditor.RootArchivePath(item) ?? item.FileSystemPath;
        if (root != null)
            lines.Add(ModsFolder.IsInMods(_session.GameFolder, root) ? "Yer: mods klasörü (oyun bunu okur, orijinal değişmez)" : "Yer: orijinal oyun dosyası");
        MessageBox.Show(this, string.Join("\n", lines), "Özellikler — " + (item.DisplayPath.Length == 0 ? "GTA V Enhanced" : item.Name), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
