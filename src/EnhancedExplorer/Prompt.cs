namespace EnhancedExplorer;

/// <summary>Minimal "enter a name" dialog.</summary>
internal static class Prompt
{
    public static string? Show(IWin32Window owner, string title, string label, string initial = "")
    {
        using var form = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12),
        };
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
        var text = new TextBox { Text = initial, Width = 360 };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        var ok = new Button { Text = "Tamam", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "İptal", DialogResult = DialogResult.Cancel, AutoSize = true };
        buttons.Controls.AddRange(new Control[] { cancel, ok });
        layout.Controls.Add(new Label { Text = label, AutoSize = true });
        layout.Controls.Add(text);
        layout.Controls.Add(buttons);
        form.Controls.Add(layout);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        form.Shown += (_, _) =>
        {
            text.Focus();
            // select the name without its extension, like Explorer
            int dot = initial.LastIndexOf('.');
            text.Select(0, dot > 0 ? dot : initial.Length);
        };
        return form.ShowDialog(owner) == DialogResult.OK && text.Text.Trim().Length > 0 ? text.Text.Trim() : null;
    }
}
