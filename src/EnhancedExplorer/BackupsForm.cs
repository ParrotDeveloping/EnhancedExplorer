using EnhancedExplorer.Core;

namespace EnhancedExplorer;

/// <summary>Lists the original-archive backups and restores them.</summary>
internal sealed class BackupsForm : Form
{
    private readonly ArchiveEditor _editor;
    private readonly Func<BackupRecord, Task> _restore;
    private readonly ListView _list = new();

    public BackupsForm(ArchiveEditor editor, Func<BackupRecord, Task> restore)
    {
        _editor = editor;
        _restore = restore;
        Text = "Yedekler (orijinal arşivler)";
        Width = 820;
        Height = 420;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;

        var info = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = LogicalToDeviceUnits(54),
            Padding = new Padding(8),
            Text = "Bir arşiv ilk kez değiştirilmeden önce orijinali buraya kopyalanır. \"Geri yükle\" arşivi oyunun " +
                   "kendi hâline döndürür (o arşivdeki bütün değişiklikler gider).\nYedek klasörü: " + editor.Backups.BackupFolder,
        };

        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.Columns.Add("Arşiv", LogicalToDeviceUnits(380));
        _list.Columns.Add("Boyut", LogicalToDeviceUnits(100), HorizontalAlignment.Right);
        _list.Columns.Add("Yedek tarihi", LogicalToDeviceUnits(150));
        _list.Columns.Add("Durum", LogicalToDeviceUnits(140));

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        var close = new Button { Text = "Kapat", AutoSize = true, DialogResult = DialogResult.Cancel };
        var restoreButton = new Button { Text = "Geri yükle", AutoSize = true };
        var deleteButton = new Button { Text = "Yedeği sil", AutoSize = true };
        var openButton = new Button { Text = "Klasörü aç", AutoSize = true };
        restoreButton.Click += async (_, _) => await RestoreSelectedAsync();
        deleteButton.Click += (_, _) => DeleteSelected();
        openButton.Click += (_, _) =>
        {
            if (Directory.Exists(_editor.Backups.BackupFolder))
                System.Diagnostics.Process.Start("explorer.exe", $"\"{_editor.Backups.BackupFolder}\"");
        };
        buttons.Controls.AddRange(new Control[] { close, restoreButton, deleteButton, openButton });
        CancelButton = close;

        Controls.Add(_list);
        Controls.Add(info);
        Controls.Add(buttons);
        Reload();
    }

    private void Reload()
    {
        _list.Items.Clear();
        var gameFolder = _editor.Backups.GameFolder;
        foreach (var b in _editor.Backups.List())
        {
            string state = _editor.Backups.State(b);
            _list.Items.Add(new ListViewItem(new[]
            {
                b.RelativePath, FileTypes.FormatSize(b.Size), b.CreatedUtc.ToLocalTime().ToString("g"), state,
            }) { Tag = b });
        }
        if (_list.Items.Count == 0) _list.Items.Add(new ListViewItem("Henüz yedek yok (hiçbir arşiv değiştirilmedi)."));
    }

    private BackupRecord? Selected() => _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as BackupRecord : null;

    private async Task RestoreSelectedAsync()
    {
        var b = Selected();
        if (b == null) return;
        if (MessageBox.Show(this, $"{b.RelativePath} orijinal hâline döndürülsün mü?\n\nBu arşivde yaptığınız bütün değişiklikler silinir.",
                "Geri yükle", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        Enabled = false;
        try { await _restore(b); }
        finally { Enabled = true; Reload(); }
    }

    private void DeleteSelected()
    {
        var b = Selected();
        if (b == null) return;
        if (MessageBox.Show(this, $"{b.RelativePath} yedeği silinsin mi?\n\nSonra bu arşivi orijinal hâline döndüremezsiniz " +
                                  "(Epic'te \"Doğrula\" ile yeniden indirmek dışında).",
                "Yedeği sil", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        _editor.Backups.Delete(b);
        Reload();
    }
}
