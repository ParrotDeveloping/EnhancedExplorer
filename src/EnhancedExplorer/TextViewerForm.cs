using EnhancedExplorer.Core;

namespace EnhancedExplorer;

/// <summary>
/// Text viewer for meta/xml files (and converted binary formats), with a hex mode.
/// When opened in edit mode it gets a save callback and becomes an editor ("Arşive kaydet").
/// </summary>
internal sealed class TextViewerForm : Form
{
    private readonly BrowserItem _item;
    private readonly byte[] _raw;
    private readonly TextContent? _text;
    private readonly Func<string, Task<bool>>? _save;
    private readonly ToolStripButton _saveToArchiveButton = new("💾 Arşive kaydet") { ToolTipText = "Değişiklikleri oyun arşivine yaz (Ctrl+S)" };
    private string? _editedText;
    private bool _dirty;
    private bool _loading;
    private readonly TextBox _box = new();
    private readonly ToolStripTextBox _find = new();
    private readonly ToolStripButton _hexButton = new("Hex") { CheckOnClick = true, ToolTipText = "Ham baytları göster" };
    private readonly ToolStripButton _wrapButton = new("Satır kaydır") { CheckOnClick = true };
    private readonly ToolStripStatusLabel _info = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    public TextViewerForm(BrowserItem item, byte[] raw, TextContent? text, Func<string, Task<bool>>? save = null)
    {
        _item = item;
        _raw = raw;
        _text = text;
        _save = text != null ? save : null;
        Text = item.Name;
        Width = 1000;
        Height = 720;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        BuildLayout();
        _hexButton.Checked = text == null;   // binary file: hex is the only view
        _hexButton.Enabled = text != null;
        ShowContent();
        SetDirty(false); // sets the title ("— düzenleniyor" when editable)
    }

    private void BuildLayout()
    {
        var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 2, 6, 2) };
        var saveButton = new ToolStripButton("Farklı kaydet…");
        saveButton.Click += (_, _) => Save();
        _hexButton.CheckedChanged += (_, _) => ShowContent();
        _wrapButton.CheckedChanged += (_, _) => _box.WordWrap = _wrapButton.Checked;
        _find.AutoSize = false;
        _find.Width = LogicalToDeviceUnits(220);
        _find.ToolTipText = "Metinde ara (Enter: sonraki, Shift+Enter: önceki)";
        _find.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            FindNext(backwards: e.Shift);
        };
        var nextButton = new ToolStripButton("Sonraki");
        nextButton.Click += (_, _) => FindNext(false);
        toolbar.Items.AddRange(new ToolStripItem[]
        {
            saveButton, new ToolStripSeparator(), _hexButton, _wrapButton, new ToolStripSeparator(),
            new ToolStripLabel("Ara:"), _find, nextButton,
        });
        if (_save != null)
        {
            _saveToArchiveButton.Enabled = false;
            _saveToArchiveButton.Click += async (_, _) => await SaveToArchiveAsync();
            toolbar.Items.Insert(0, _saveToArchiveButton);
            toolbar.Items.Insert(1, new ToolStripSeparator());
        }

        _box.Multiline = true;
        _box.ReadOnly = true;
        _box.ScrollBars = ScrollBars.Both;
        _box.WordWrap = false;
        _box.MaxLength = 0;
        _box.Dock = DockStyle.Fill;
        _box.BorderStyle = BorderStyle.None;
        _box.BackColor = SystemColors.Window;
        _box.Font = new Font("Consolas", 10f);
        _box.HideSelection = false;
        _box.TextChanged += (_, _) =>
        {
            if (_loading || _save == null || _hexButton.Checked) return;
            SetDirty(true);
        };

        var status = new StatusStrip();
        status.Items.Add(_info);

        Controls.Add(_box);
        Controls.Add(toolbar);
        Controls.Add(status);
    }

    private void ShowContent()
    {
        bool hex = _hexButton.Checked || _text == null;
        if (hex && _dirty) _editedText = _box.Text; // keep unsaved edits while looking at hex
        _loading = true;
        _box.Text = hex ? Viewers.HexDump(_raw) : _editedText ?? NormalizeNewlines(_text!.Text);
        _loading = false;
        _box.ReadOnly = hex || _save == null;
        _box.BackColor = _box.ReadOnly ? SystemColors.Window : Theme.EditableBack;
        _box.SelectionStart = 0;
        _box.ScrollToCaret();
        _info.Text = hex
            ? $"Hex   {FileTypes.FormatSize(_raw.Length)}   {_item.DisplayPath}"
            : $"{_text!.Description}   {_box.Lines.Length:N0} satır   {FileTypes.FormatSize(_raw.Length)}   {_item.DisplayPath}";
    }

    // TextBox only breaks lines on \r\n.
    private static string NormalizeNewlines(string s) => s.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");

    private void FindNext(bool backwards)
    {
        var term = _find.Text;
        if (term.Length == 0) return;
        var text = _box.Text;
        int idx;
        if (backwards)
        {
            int from = Math.Max(0, _box.SelectionStart - 1);
            idx = text.LastIndexOf(term, from, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) idx = text.LastIndexOf(term, StringComparison.OrdinalIgnoreCase); // wrap
        }
        else
        {
            int from = Math.Min(text.Length, _box.SelectionStart + _box.SelectionLength);
            idx = text.IndexOf(term, from, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) idx = text.IndexOf(term, StringComparison.OrdinalIgnoreCase); // wrap
        }
        if (idx < 0) { _info.Text = $"\"{term}\" bulunamadı"; return; }
        _box.Select(idx, term.Length);
        _box.ScrollToCaret();
        int line = _box.GetLineFromCharIndex(idx) + 1;
        _info.Text = $"\"{term}\" — satır {line:N0}";
    }

    private void Save()
    {
        bool hex = _hexButton.Checked || _text == null;
        using var dialog = new SaveFileDialog();
        if (hex)
        {
            dialog.FileName = _item.Name;
            dialog.Filter = "Ham dosya|*.*";
        }
        else
        {
            // converted formats get ".ymap.xml" style names, plain text keeps its own extension
            dialog.FileName = _text!.SaveExtension == ".xml" && !_item.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                ? _item.Name + ".xml" : _item.Name;
            dialog.Filter = "Metin|*.*";
        }
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            if (hex) File.WriteAllBytes(dialog.FileName, _raw);
            else File.WriteAllText(dialog.FileName, _box.Text); // includes unsaved edits
            _info.Text = "Kaydedildi: " + dialog.FileName;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Kaydedilemedi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SetDirty(bool dirty)
    {
        _dirty = dirty;
        _saveToArchiveButton.Enabled = dirty;
        Text = (dirty ? "* " : "") + _item.Name + (_save != null ? " — düzenleniyor" : "");
    }

    private async Task SaveToArchiveAsync()
    {
        if (_save == null || !_dirty) return;
        var text = _hexButton.Checked ? _editedText ?? _box.Text : _box.Text;
        _saveToArchiveButton.Enabled = false;
        UseWaitCursor = true;
        try
        {
            if (await _save(text))
            {
                _editedText = text; // the saved text is now the content of this file
                SetDirty(false);
                _info.Text = "Arşive kaydedildi: " + _item.DisplayPath;
            }
            else _saveToArchiveButton.Enabled = true;
        }
        finally { UseWaitCursor = false; }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_dirty && _save != null)
        {
            var answer = MessageBox.Show(this, $"{_item.Name} dosyasındaki değişiklikler arşive kaydedilmedi. Kaydedilsin mi?",
                "Kaydedilmemiş değişiklikler", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (answer == DialogResult.Cancel) { e.Cancel = true; return; }
            if (answer == DialogResult.Yes)
            {
                e.Cancel = true; // save asynchronously, then close
                _ = SaveThenCloseAsync();
                return;
            }
            _dirty = false;
        }
        base.OnFormClosing(e);
    }

    private async Task SaveThenCloseAsync()
    {
        await SaveToArchiveAsync();
        if (!_dirty) Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.S && _save != null) { e.Handled = true; e.SuppressKeyPress = true; _ = SaveToArchiveAsync(); }
        else if (e.Control && e.KeyCode == Keys.F) { _find.Focus(); _find.SelectAll(); e.Handled = true; }
        else if (e.KeyCode == Keys.F3) { FindNext(e.Shift); e.Handled = true; }
        else if (e.KeyCode == Keys.Escape) Close();
        base.OnKeyDown(e);
    }
}
