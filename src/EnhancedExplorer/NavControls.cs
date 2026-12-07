using System.Drawing.Drawing2D;

namespace EnhancedExplorer;

/// <summary>Round icon button (back / forward).</summary>
internal sealed class RoundIconButton : Control
{
    private readonly string _glyph;
    private bool _hover, _down;

    public RoundIconButton(string glyph, string tip)
    {
        _glyph = glyph;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        new ToolTip().SetToolTip(this, tip);
    }

    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(1, 1, Width - 3, Height - 3);
        var ring = Enabled ? (_hover ? Theme.Accent : Theme.SubText) : Theme.Line;
        if (_down || _hover)
        {
            using var fill = new SolidBrush(_down ? Theme.Selection : Theme.Hover);
            g.FillEllipse(fill, r);
        }
        using var pen = new Pen(ring, 1.4f);
        g.DrawEllipse(pen, r);
        int gs = (int)(Height * 0.55f);
        using var bmp = Theme.Glyph(_glyph, gs, Enabled ? Theme.Text : Theme.Line);
        g.DrawImage(bmp, (Width - gs) / 2, (Height - gs) / 2);
    }
}

/// <summary>Toggle button with an icon and text (edit mode).</summary>
internal sealed class PillButton : Control
{
    private readonly string _glyph;
    private bool _hover, _checked;
    private readonly ToolTip _tip = new();

    public PillButton(string glyph, string text)
    {
        _glyph = glyph;
        Text = text;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }

    public string ToolTipText { set => _tip.SetToolTip(this, value); }
    public bool Checked { get => _checked; set { _checked = value; Invalidate(); } }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
        using var path = Theme.RoundRect(r, 4);
        var fill = _checked ? Theme.Blend(Theme.Danger, Theme.Panel, 0.65f) : _hover ? Theme.Hover : Theme.Back;
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        using (var p = new Pen(_checked ? Theme.Danger : _hover ? Theme.Accent : Theme.Line)) g.DrawPath(p, path);
        int gs = (int)(Height * 0.55f);
        using var bmp = Theme.Glyph(_glyph, gs, _checked ? Theme.Danger : Theme.Accent);
        int x = (int)(Height * 0.3f);
        g.DrawImage(bmp, x, (Height - gs) / 2);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(x + gs + 6, 0, Width - x - gs - 8, Height), Theme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>Search box with a magnifier icon.</summary>
internal sealed class SearchBox : Panel
{
    public TextBox Box { get; } = new() { BorderStyle = BorderStyle.None };

    public SearchBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Box.BackColor = Theme.Back;
        Box.ForeColor = Theme.Text;
        Box.PlaceholderText = "Bu klasörde ara";
        Controls.Add(Box);
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Click += (_, _) => Box.Focus();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int pad = 8, icon = Height - 8;
        Box.SetBounds(pad, (Height - Box.PreferredHeight) / 2, Width - pad * 2 - icon, Box.PreferredHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(Parent?.BackColor ?? Theme.Panel)) g.FillRectangle(b, ClientRectangle);
        using var path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), 4);
        using (var b = new SolidBrush(Theme.Back)) g.FillPath(b, path);
        using (var p = new Pen(Box.Focused ? Theme.Accent : Theme.Line)) g.DrawPath(p, path);
        int gs = Height - 12;
        using var bmp = Theme.Glyph("", gs, Theme.SubText);
        g.DrawImage(bmp, Width - gs - 8, (Height - gs) / 2);
    }
}

/// <summary>
/// Clickable path bar: "GTA V Enhanced › update › update.rpf ›". Clicking a part opens it; clicking
/// the empty area turns the bar into a text box where a path can be typed (Enter opens it).
/// </summary>
internal sealed class BreadcrumbBar : Control
{
    private readonly TextBox _edit = new() { BorderStyle = BorderStyle.None, Visible = false };
    private readonly List<(string Text, Rectangle Bounds)> _parts = new();
    private string[] _segments = Array.Empty<string>();
    private string _rootName = "GTA V Enhanced";
    private int _hover = -1;
    private Image? _rootIcon;

    /// <summary>Raised with the display path of the clicked part ("" = game folder root).</summary>
    public event Action<string>? Navigate;

    public BreadcrumbBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Cursor = Cursors.Default;
        _edit.BackColor = Theme.Back;
        _edit.ForeColor = Theme.Text;
        Controls.Add(_edit);
        _edit.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; var t = _edit.Text.Trim().Trim('\\'); EndEdit(); Navigate?.Invoke(t); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndEdit(); }
        };
        _edit.LostFocus += (_, _) => EndEdit();
    }

    public Image? RootIcon { set { _rootIcon = value; Invalidate(); } }

    public void SetPath(string rootName, string displayPath)
    {
        _rootName = rootName;
        _segments = displayPath.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        Invalidate();
    }

    public string CurrentPath => string.Join("\\", _segments);

    private void BeginEdit()
    {
        _edit.Text = CurrentPath;
        _edit.SetBounds(8, (Height - _edit.PreferredHeight) / 2, Width - 16, _edit.PreferredHeight);
        _edit.Visible = true;
        _edit.Focus();
        _edit.SelectAll();
        Invalidate();
    }

    private void EndEdit()
    {
        if (!_edit.Visible) return;
        _edit.Visible = false;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = _parts.FindIndex(p => p.Bounds.Contains(e.Location));
        if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.IBeam; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = _parts.FindIndex(p => p.Bounds.Contains(e.Location));
        if (i < 0) { BeginEdit(); return; }
        Navigate?.Invoke(i == 0 ? string.Empty : string.Join("\\", _segments.Take(i)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(Parent?.BackColor ?? Theme.Panel)) g.FillRectangle(b, ClientRectangle);
        using var path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), 4);
        using (var b = new SolidBrush(Theme.Back)) g.FillPath(b, path);
        using (var p = new Pen(_edit.Visible ? Theme.Accent : Theme.Line)) g.DrawPath(p, path);
        if (_edit.Visible) return;

        _parts.Clear();
        int x = 8;
        if (_rootIcon != null)
        {
            g.DrawImage(_rootIcon, x, (Height - _rootIcon.Height) / 2);
            x += _rootIcon.Width + 6;
        }
        var names = new[] { _rootName }.Concat(_segments).ToArray();
        // when too long, keep the last parts visible
        int start = 0;
        int Measure(int from) => names.Skip(from).Sum(n => TextRenderer.MeasureText(n, Font).Width + 26);
        while (start < names.Length - 1 && x + Measure(start) > Width - 10) start++;
        for (int i = 0; i < start; i++) _parts.Add((names[i], Rectangle.Empty));
        if (start > 0)
        {
            TextRenderer.DrawText(g, "…  ›", Font, new Point(x, (Height - Font.Height) / 2), Theme.SubText);
            x += TextRenderer.MeasureText("…  ›", Font).Width + 4;
        }
        for (int i = start; i < names.Length; i++)
        {
            var size = TextRenderer.MeasureText(names[i], Font);
            var r = new Rectangle(x - 3, 3, size.Width + 6, Height - 7);
            if (i == _hover)
            {
                using var hb = new SolidBrush(Theme.Hover);
                g.FillRectangle(hb, r);
            }
            TextRenderer.DrawText(g, names[i], Font, new Point(x, (Height - size.Height) / 2), Theme.Text);
            _parts.Add((names[i], r));
            x += size.Width + 6;
            TextRenderer.DrawText(g, "›", Font, new Point(x, (Height - size.Height) / 2), Theme.SubText);
            x += 16;
        }
    }
}
