using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace EnhancedExplorer;

public enum ThemeMode { Dark, Light, System }

/// <summary>
/// App colors for the dark and light themes. WinForms' own dark mode (Application.SetColorMode)
/// handles standard controls, title bars and scrollbars; this palette covers what the app paints itself
/// (group headers, nav bar, toolbars, the ASI manager).
/// </summary>
internal static class Theme
{
    public static bool IsDark { get; private set; }

    public static Color Back, Panel, PanelAlt, Text, SubText, Accent, AccentText, Line, Selection, SelectionInactive, Hover,
        NoticeBack, NoticeText, CardBack, CardHover, ButtonBack, ButtonHover, EditableBack, Danger, Success;

    /// <summary>Picks the palette and turns on WinForms dark mode. Call before the first form is created.</summary>
    public static void Initialize(ThemeMode mode)
    {
        IsDark = mode switch
        {
            ThemeMode.Dark => true,
            ThemeMode.Light => false,
            _ => SystemUsesDark(),
        };
#pragma warning disable WFO5001 // WinForms dark mode is marked experimental
        Application.SetColorMode(IsDark ? SystemColorMode.Dark : SystemColorMode.Classic);
#pragma warning restore WFO5001
        if (IsDark)
        {
            Back = Color.FromArgb(32, 32, 32);
            Panel = Color.FromArgb(43, 43, 43);
            PanelAlt = Color.FromArgb(38, 38, 38);
            Text = Color.FromArgb(232, 232, 232);
            SubText = Color.FromArgb(160, 160, 160);
            Accent = Color.FromArgb(96, 165, 250);
            AccentText = Color.White;
            Line = Color.FromArgb(62, 62, 62);
            Selection = Color.FromArgb(38, 79, 120);
            SelectionInactive = Color.FromArgb(58, 58, 58);
            Hover = Color.FromArgb(52, 52, 52);
            NoticeBack = Color.FromArgb(66, 58, 30);
            NoticeText = Color.FromArgb(250, 230, 170);
            CardBack = Color.FromArgb(40, 58, 82);
            CardHover = Color.FromArgb(48, 68, 96);
            ButtonBack = Color.FromArgb(28, 42, 62);
            ButtonHover = Color.FromArgb(60, 90, 130);
            EditableBack = Color.FromArgb(40, 38, 30);
            Danger = Color.FromArgb(248, 113, 113);
            Success = Color.FromArgb(110, 231, 160);
        }
        else
        {
            Back = Color.White;
            Panel = Color.FromArgb(243, 243, 243);
            PanelAlt = Color.FromArgb(249, 249, 249);
            Text = Color.FromArgb(28, 28, 28);
            SubText = Color.FromArgb(96, 96, 96);
            Accent = Color.FromArgb(52, 110, 200);
            AccentText = Color.White;
            Line = Color.FromArgb(214, 214, 214);
            Selection = Color.FromArgb(204, 228, 247);
            SelectionInactive = Color.FromArgb(229, 229, 229);
            Hover = Color.FromArgb(229, 241, 251);
            NoticeBack = Color.FromArgb(255, 249, 219);
            NoticeText = Color.FromArgb(70, 60, 20);
            CardBack = Color.FromArgb(108, 146, 196);
            CardHover = Color.FromArgb(120, 158, 208);
            ButtonBack = Color.FromArgb(80, 112, 156);
            ButtonHover = Color.FromArgb(64, 96, 140);
            EditableBack = Color.FromArgb(255, 253, 240);
            Danger = Color.FromArgb(200, 40, 40);
            Success = Color.FromArgb(20, 130, 60);
        }
    }

    private static bool SystemUsesDark()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    // ------------------------------------------------------------------ helpers

    public static Color Blend(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? appName, string? idList);

    /// <summary>Explorer-style visuals (and dark scrollbars) for tree and list views.</summary>
    public static void ApplyExplorerStyle(Control c)
    {
        // list views use the items-view theme (no column lines in the empty area), trees the explorer theme
        string name = c is ListView ? "ItemsView" : "Explorer";
        void apply() => SetWindowTheme(c.Handle, IsDark ? "DarkMode_" + name : name, null);
        if (c.IsHandleCreated) apply();
        c.HandleCreated += (_, _) => apply();
    }

    public static ToolStripRenderer CreateRenderer() => new FlatRenderer();

    /// <summary>Flat menus / toolbars / status bar in the theme colors.</summary>
    private sealed class FlatRenderer : ToolStripProfessionalRenderer
    {
        public FlatRenderer() : base(new Colors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Text : SubText;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Text;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown) base.OnRenderToolStripBorder(e);
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item is ToolStripButton { Checked: true } b)
            {
                using var brush = new SolidBrush(Blend(Accent, Panel, 0.55f));
                e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size));
                if (b.Selected) { using var pen = new Pen(Accent); e.Graphics.DrawRectangle(pen, 0, 0, e.Item.Width - 1, e.Item.Height - 1); }
                return;
            }
            base.OnRenderButtonBackground(e);
        }

        private sealed class Colors : ProfessionalColorTable
        {
            public override Color ToolStripGradientBegin => Panel;
            public override Color ToolStripGradientMiddle => Panel;
            public override Color ToolStripGradientEnd => Panel;
            public override Color MenuStripGradientBegin => Panel;
            public override Color MenuStripGradientEnd => Panel;
            public override Color StatusStripGradientBegin => Panel;
            public override Color StatusStripGradientEnd => Panel;
            public override Color ToolStripDropDownBackground => Panel;
            public override Color ImageMarginGradientBegin => Panel;
            public override Color ImageMarginGradientMiddle => Panel;
            public override Color ImageMarginGradientEnd => Panel;
            public override Color MenuBorder => Line;
            public override Color MenuItemBorder => Accent;
            public override Color MenuItemSelected => Hover;
            public override Color MenuItemSelectedGradientBegin => Hover;
            public override Color MenuItemSelectedGradientEnd => Hover;
            public override Color MenuItemPressedGradientBegin => Panel;
            public override Color MenuItemPressedGradientEnd => Panel;
            public override Color ButtonSelectedHighlight => Hover;
            public override Color ButtonSelectedGradientBegin => Hover;
            public override Color ButtonSelectedGradientMiddle => Hover;
            public override Color ButtonSelectedGradientEnd => Hover;
            public override Color ButtonSelectedBorder => Line;
            public override Color ButtonPressedGradientBegin => Selection;
            public override Color ButtonPressedGradientMiddle => Selection;
            public override Color ButtonPressedGradientEnd => Selection;
            public override Color ButtonCheckedGradientBegin => Selection;
            public override Color ButtonCheckedGradientMiddle => Selection;
            public override Color ButtonCheckedGradientEnd => Selection;
            public override Color SeparatorDark => Line;
            public override Color SeparatorLight => Line;
            public override Color CheckBackground => Selection;
            public override Color CheckSelectedBackground => Selection;
            public override Color CheckPressedBackground => Selection;
            public override Color ToolStripBorder => Line;
            public override Color GripDark => Line;
            public override Color GripLight => Panel;
        }
    }

    // ------------------------------------------------------------------ glyph icons

    private static readonly string GlyphFont =
        FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

    /// <summary>Renders a Segoe Fluent/MDL2 icon glyph as a bitmap (e.g. "" folder).</summary>
    public static Bitmap Glyph(string glyph, int size, Color color)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var font = new Font(GlyphFont, size * 0.72f, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(glyph, font, brush, new RectangleF(0, 0, size, size), fmt);
        return bmp;
    }

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
