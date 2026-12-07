using EnhancedExplorer.Core;

namespace EnhancedExplorer;

/// <summary>
/// Installs / removes the mods-folder loader: the ASI loader (Ultimate ASI Loader as xinput1_4.dll)
/// and RageOpenV.asi, plus a shortcut to the mods folder.
/// </summary>
internal sealed class AsiManagerForm : Form
{
    private readonly string _game;
    private readonly FlowLayoutPanel _cards = new();

    public AsiManagerForm(string gameFolder)
    {
        _game = gameFolder;
        Text = "ASI Yöneticisi — Enhanced Explorer";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(LogicalToDeviceUnits(660), LogicalToDeviceUnits(600));
        Build();
    }

    private int W => ClientSize.Width - LogicalToDeviceUnits(32);

    private void Build()
    {
        var title = new Label
        {
            Text = "GTA V Enhanced — ASI Yöneticisi",
            Font = new Font("Segoe UI Light", 20f),
            AutoSize = false,
            Height = LogicalToDeviceUnits(52),
            Dock = DockStyle.Top,
            Padding = new Padding(LogicalToDeviceUnits(14), LogicalToDeviceUnits(10), 0, 0),
            ForeColor = Theme.Text,
        };

        _cards.Dock = DockStyle.Fill;
        _cards.FlowDirection = FlowDirection.TopDown;
        _cards.WrapContents = false;
        _cards.AutoScroll = true;
        _cards.Padding = new Padding(LogicalToDeviceUnits(16), LogicalToDeviceUnits(6), LogicalToDeviceUnits(16), 0);
        _cards.BackColor = Theme.Panel;

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(58), BackColor = Theme.Panel };
        var close = MakeButton("Kapat", Theme.IsDark ? Theme.Hover : Theme.Line, Theme.Text);
        close.Size = new Size(LogicalToDeviceUnits(110), LogicalToDeviceUnits(34));
        close.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        close.Location = new Point(ClientSize.Width - close.Width - LogicalToDeviceUnits(16), LogicalToDeviceUnits(12));
        close.Click += (_, _) => Close();
        bottom.Controls.Add(close);
        CancelButton = close;

        Controls.Add(_cards);
        Controls.Add(bottom);
        Controls.Add(title);
        Fill();
    }

    private void Fill()
    {
        _cards.SuspendLayout();
        _cards.Controls.Clear();
        _cards.Controls.Add(Notice("Değiştirilmiş arşivlerin mods klasöründen yüklenmesi için ASI yükleyici ve RageOpenV.asi kurulu olmalı. " +
                                   "İkisi kurulu değilse oyun mods klasörünü yok sayar."));
        _cards.Controls.Add(Notice("Modları GTA Online'da kullanmak desteklenmez ve ban sebebi olabilir. " +
                                   "Rockstar başlatıcısında BattlEye'ı yalnızca hikaye modu için kapatın."));

        _cards.Controls.Add(FileCard("ASI Yükleyici", "xinput1_4.dll",
            "Ultimate ASI Loader (MIT). Oyun açılırken .asi uzantılı eklentileri oyuna yükler."));
        _cards.Controls.Add(FileCard("RageOpenV.asi", "RageOpenV.asi",
            "Oyunun mods klasöründeki değiştirilmiş dosyaları ve arşivleri yüklemesini sağlar, rpf.cache kontrolünü atlar. " +
            "OpenIV.asi'nin açık kaynak karşılığı (GPL-3.0)."));

        var mods = ModsFolder.Root(_game);
        int count = Directory.Exists(mods) ? Directory.EnumerateFiles(mods, "*", SearchOption.AllDirectories).Count() : 0;
        _cards.Controls.Add(Card("mods klasörü", count == 0 ? "BOŞ" : $"{count} DOSYA", count > 0 ? Theme.Success : Theme.SubText, "Aç",
            "Modlar burada durur; orijinal oyun dosyaları hiç değişmez. Bir modu kaldırmak için dosyasını buradan silmek yeter.",
            () =>
            {
                Directory.CreateDirectory(mods);
                System.Diagnostics.Process.Start("explorer.exe", $"\"{mods}\"");
            }));
        _cards.ResumeLayout();
    }

    private Control Notice(string text)
    {
        var l = new Label
        {
            Text = text,
            AutoSize = false,
            Width = W,
            BackColor = Theme.NoticeBack,
            ForeColor = Theme.NoticeText,
            Padding = new Padding(LogicalToDeviceUnits(12), LogicalToDeviceUnits(8), LogicalToDeviceUnits(12), LogicalToDeviceUnits(8)),
            Margin = new Padding(0, 0, 0, LogicalToDeviceUnits(2)),
        };
        l.Height = TextRenderer.MeasureText(text, l.Font, new Size(W - l.Padding.Horizontal - LogicalToDeviceUnits(8), 0),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + l.Padding.Vertical + LogicalToDeviceUnits(4);
        return l;
    }

    private Control FileCard(string title, string file, string description)
    {
        bool installed = File.Exists(Path.Combine(_game, file));
        return Card(title, installed ? "KURULU" : "KURULU DEĞİL", installed ? Theme.Success : Theme.SubText,
            installed ? "Kaldır" : "Kur", description, () => _ = ToggleAsync(file, installed));
    }

    private async Task ToggleAsync(string file, bool installed)
    {
        if (ArchiveEditor.IsGameRunning())
        {
            MessageBox.Show(this, "Oyun açıkken yapılamaz. Önce oyunu kapatın.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        // loader files are not shipped: download from the official release first (with confirmation)
        if (!installed && !await LoaderDownloadUi.EnsureAsync(this, [file])) return;
        if (IsDisposed) return;
        try
        {
            if (installed) ModsFolder.RemoveFile(_game, file);
            else ModsFolder.InstallFile(_game, file);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        Fill();
    }

    private Control Card(string title, string status, Color statusColor, string action, string description, Action onClick)
    {
        int pad = LogicalToDeviceUnits(16);
        var card = new Panel { Width = W, BackColor = Theme.CardBack, Margin = new Padding(0, 0, 0, LogicalToDeviceUnits(2)) };
        var titleLabel = new Label
        {
            Text = title, AutoSize = true, BackColor = Theme.CardBack, ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 14f), Location = new Point(pad, LogicalToDeviceUnits(12)),
        };
        var button = MakeButton(action, Theme.ButtonBack, Color.White);
        button.Size = new Size(LogicalToDeviceUnits(120), LogicalToDeviceUnits(32));
        button.Location = new Point(W - pad - button.Width, LogicalToDeviceUnits(12));
        button.Click += (_, _) => onClick();
        var statusLabel = new Label
        {
            Text = status, AutoSize = false, BackColor = Theme.CardBack, ForeColor = Theme.IsDark ? statusColor : Color.White,
            Font = new Font("Consolas", 10.5f), TextAlign = ContentAlignment.MiddleRight,
            Size = new Size(LogicalToDeviceUnits(170), button.Height), Location = new Point(button.Left - LogicalToDeviceUnits(178), button.Top),
        };
        var desc = new Label
        {
            Text = description, AutoSize = false, BackColor = Theme.CardBack, ForeColor = Theme.IsDark ? Color.FromArgb(225, 232, 242) : Color.White,
            Location = new Point(pad, LogicalToDeviceUnits(54)), Width = W - pad * 2,
        };
        desc.Height = TextRenderer.MeasureText(description, desc.Font, new Size(desc.Width - LogicalToDeviceUnits(8), 0),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + LogicalToDeviceUnits(4);
        card.Height = desc.Bottom + LogicalToDeviceUnits(14);
        card.Controls.AddRange(new Control[] { titleLabel, statusLabel, button, desc });
        return card;
    }

    private static Button MakeButton(string text, Color back, Color fore)
    {
        var b = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore, Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.BorderColor = back;
        b.FlatAppearance.MouseOverBackColor = Theme.ButtonHover;
        b.FlatAppearance.MouseDownBackColor = Theme.Blend(Theme.ButtonHover, Color.Black, 0.2f);
        return b;
    }
}
