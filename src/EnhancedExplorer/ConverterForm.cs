using EnhancedExplorer.Core;

namespace EnhancedExplorer;

/// <summary>
/// Legacy → Enhanced converter: drop mod files, a folder, or a .oiv/.zip/.rpf package; Legacy models,
/// textures and particles are converted to the Enhanced format into an output folder. Packages with an
/// assembly.xml can then be installed into the mods folder in one click.
/// </summary>
internal sealed class ConverterForm : Form
{
    private readonly Func<IReadOnlyList<OivTarget>, Action<string>, Task<ModInstaller.Result?>>? _install;
    private readonly TextBox _output = new();
    private readonly CheckBox _copyOthers = new() { Text = "Dönüştürülmesi gerekmeyen dosyaları da kopyala (meta, ymap, ytyp, ybn …)", Checked = true, AutoSize = true };
    private readonly TextBox _log = new();
    private readonly ProgressBar _progress = new() { Style = ProgressBarStyle.Continuous };
    private readonly Label _summary = new() { AutoSize = false };
    private readonly Button _openOutput = new();
    private readonly Button _installButton = new();
    private readonly Panel _drop = new();
    private ConvertReport? _lastReport;
    private string? _lastOutput;
    private bool _working;

    public ConverterForm(Func<IReadOnlyList<OivTarget>, Action<string>, Task<ModInstaller.Result?>>? install, string? initialInput = null)
    {
        _install = install;
        Text = "Legacy → Enhanced Dönüştürücü — Enhanced Explorer";
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(LogicalToDeviceUnits(760), LogicalToDeviceUnits(680));
        MinimumSize = new Size(LogicalToDeviceUnits(600), LogicalToDeviceUnits(520));
        Build();
        if (initialInput != null) Shown += async (_, _) => await ConvertAsync(new[] { initialInput });
    }

    private static string DefaultOutput => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Enhanced Explorer", "Dönüştürülenler");

    private void Build()
    {
        int pad = LogicalToDeviceUnits(16);
        var title = new Label
        {
            Text = "Legacy → Enhanced Dönüştürücü", Font = new Font("Segoe UI Light", 20f), Dock = DockStyle.Top,
            Height = LogicalToDeviceUnits(50), Padding = new Padding(pad - 2, LogicalToDeviceUnits(10), 0, 0),
        };
        var info = new Label
        {
            Dock = DockStyle.Top, Height = LogicalToDeviceUnits(64), Padding = new Padding(pad, 4, pad, 0), ForeColor = Theme.SubText,
            Text = "GTA V Legacy için yapılmış modları Enhanced'ın okuyabileceği biçime çevirir: modeller (.ydr .ydd .yft), dokular (.ytd) ve " +
                   "parçacıklar (.ypt). Arşivlerin (.rpf) ve OpenIV paketlerinin (.oiv) içindekiler de dönüştürülür. Diğer dosyalar iki sürümde aynıdır, olduğu gibi kopyalanır.",
        };

        // drop zone
        _drop.Dock = DockStyle.Top;
        _drop.Height = LogicalToDeviceUnits(130);
        _drop.Margin = new Padding(pad);
        _drop.AllowDrop = true;
        _drop.Paint += (_, e) =>
        {
            var r = new Rectangle(pad, LogicalToDeviceUnits(6), _drop.Width - pad * 2 - 1, _drop.Height - LogicalToDeviceUnits(12));
            using var pen = new Pen(_dragOver ? Theme.Accent : Theme.Line, 2) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            using (var b = new SolidBrush(_dragOver ? Theme.Blend(Theme.Accent, Theme.Back, 0.85f) : Theme.Back)) e.Graphics.FillRectangle(b, r);
            e.Graphics.DrawRectangle(pen, r);
            int gs = LogicalToDeviceUnits(30);
            using var icon = Theme.Glyph("", gs, Theme.Accent);
            e.Graphics.DrawImage(icon, r.Left + (r.Width - gs) / 2, r.Top + LogicalToDeviceUnits(14));
            TextRenderer.DrawText(e.Graphics, "Legacy mod dosyalarını, klasörünü ya da .oiv / .zip / .rpf paketini buraya sürükleyin",
                Font, new Rectangle(r.Left, r.Top + gs + LogicalToDeviceUnits(20), r.Width, LogicalToDeviceUnits(24)), Theme.Text, TextFormatFlags.HorizontalCenter);
        };
        _drop.DragEnter += (_, e) => { _dragOver = !_working && e.Data?.GetDataPresent(DataFormats.FileDrop) == true; e.Effect = _dragOver ? DragDropEffects.Copy : DragDropEffects.None; _drop.Invalidate(); };
        _drop.DragLeave += (_, _) => { _dragOver = false; _drop.Invalidate(); };
        _drop.DragDrop += async (_, e) =>
        {
            _dragOver = false; _drop.Invalidate();
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0) await ConvertAsync(paths);
        };
        _drop.Resize += (_, _) => _drop.Invalidate();

        // pick buttons + output folder
        var row1 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = LogicalToDeviceUnits(44), Padding = new Padding(pad - 4, 4, pad, 0), WrapContents = false };
        var pickFiles = MakeButton("Dosya seç…", primary: true);
        pickFiles.Click += async (_, _) =>
        {
            using var d = new OpenFileDialog { Multiselect = true, Title = "Legacy mod dosyaları", Filter = "Mod dosyaları|*.ydr;*.ydd;*.yft;*.ytd;*.ypt;*.rpf;*.oiv;*.zip|Tüm dosyalar|*.*" };
            if (d.ShowDialog(this) == DialogResult.OK) await ConvertAsync(d.FileNames);
        };
        var pickFolder = MakeButton("Klasör seç…", primary: false);
        pickFolder.Click += async (_, _) =>
        {
            using var d = new FolderBrowserDialog { Description = "Legacy mod klasörü", UseDescriptionForTitle = true };
            if (d.ShowDialog(this) == DialogResult.OK) await ConvertAsync(new[] { d.SelectedPath });
        };
        row1.Controls.AddRange(new Control[] { pickFiles, pickFolder });

        var row2 = new TableLayoutPanel { Dock = DockStyle.Top, Height = LogicalToDeviceUnits(40), Padding = new Padding(pad, 4, pad, 0), ColumnCount = 3 };
        row2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _output.Text = DefaultOutput;
        _output.Dock = DockStyle.Fill;
        _output.BackColor = Theme.Back;
        _output.ForeColor = Theme.Text;
        var browse = MakeButton("…", primary: false);
        browse.Width = LogicalToDeviceUnits(40);
        browse.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { Description = "Dönüştürülen dosyalar nereye yazılsın?", UseDescriptionForTitle = true, InitialDirectory = _output.Text };
            if (d.ShowDialog(this) == DialogResult.OK) _output.Text = d.SelectedPath;
        };
        row2.Controls.Add(new Label { Text = "Çıktı klasörü:", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 6, 0) }, 0, 0);
        row2.Controls.Add(_output, 1, 0);
        row2.Controls.Add(browse, 2, 0);

        var row3 = new Panel { Dock = DockStyle.Top, Height = LogicalToDeviceUnits(30), Padding = new Padding(pad, 4, pad, 0) };
        _copyOthers.Location = new Point(pad, 4);
        row3.Controls.Add(_copyOthers);

        // log + progress
        var logPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(pad, 6, pad, 6) };
        _log.Multiline = true;
        _log.ReadOnly = true;
        _log.ScrollBars = ScrollBars.Vertical;
        _log.Dock = DockStyle.Fill;
        _log.Font = new Font("Consolas", 9.5f);
        _log.BackColor = Theme.Back;
        _log.ForeColor = Theme.Text;
        _log.BorderStyle = BorderStyle.FixedSingle;
        _progress.Dock = DockStyle.Bottom;
        _progress.Height = LogicalToDeviceUnits(6);
        logPanel.Controls.Add(_log);
        logPanel.Controls.Add(_progress);

        // bottom
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(96), Padding = new Padding(pad, 0, pad, pad) };
        _summary.Dock = DockStyle.Top;
        _summary.Height = LogicalToDeviceUnits(40);
        _summary.ForeColor = Theme.SubText;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(40), FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var close = MakeButton("Kapat", primary: false);
        close.Click += (_, _) => Close();
        _installButton.Text = "Oyuna kur (mods klasörüne)";
        StyleButton(_installButton, primary: true);
        _installButton.Width = LogicalToDeviceUnits(210);
        _installButton.Enabled = false;
        _installButton.Click += async (_, _) => await InstallAsync();
        _openOutput.Text = "Çıktı klasörünü aç";
        StyleButton(_openOutput, primary: false);
        _openOutput.Width = LogicalToDeviceUnits(160);
        _openOutput.Enabled = false;
        _openOutput.Click += (_, _) =>
        {
            if (_lastOutput != null && Directory.Exists(_lastOutput)) System.Diagnostics.Process.Start("explorer.exe", $"\"{_lastOutput}\"");
        };
        buttons.Controls.AddRange(new Control[] { close, _installButton, _openOutput });
        bottom.Controls.Add(buttons);
        bottom.Controls.Add(_summary);

        Controls.Add(logPanel);
        Controls.Add(bottom);
        Controls.Add(row3);
        Controls.Add(row2);
        Controls.Add(row1);
        Controls.Add(_drop);
        Controls.Add(info);
        Controls.Add(title);
        CancelButton = close;
        Log("Hazır. Dosyaları yukarıdaki alana sürükleyin ya da \"Dosya seç…\" ile seçin.");
    }

    private bool _dragOver;

    private Button MakeButton(string text, bool primary)
    {
        var b = new Button { Text = text, Height = LogicalToDeviceUnits(32), Width = LogicalToDeviceUnits(130), Margin = new Padding(4, 0, 4, 0) };
        StyleButton(b, primary);
        return b;
    }

    private void StyleButton(Button b, bool primary)
    {
        b.Height = LogicalToDeviceUnits(32);
        b.FlatStyle = FlatStyle.Flat;
        b.BackColor = primary ? Theme.Accent : Theme.IsDark ? Theme.Hover : Theme.Line;
        b.ForeColor = primary ? Color.White : Theme.Text;
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.BorderColor = b.BackColor;
        b.FlatAppearance.MouseOverBackColor = primary ? Theme.Blend(Theme.Accent, Color.White, 0.15f) : Theme.Selection;
        b.Cursor = Cursors.Hand;
    }

    private void Log(string line)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(line)); return; }
        _log.AppendText(line + Environment.NewLine);
    }

    private async Task ConvertAsync(IReadOnlyList<string> inputs)
    {
        if (_working) return;
        _working = true;
        _installButton.Enabled = false;
        _openOutput.Enabled = false;
        _log.Clear();
        _progress.Value = 0;
        var output = _output.Text.Trim();
        if (string.IsNullOrEmpty(output)) output = _output.Text = DefaultOutput;
        bool copyOthers = _copyOthers.Checked;
        var total = new ConvertReport();
        UseWaitCursor = true;
        try
        {
            for (int i = 0; i < inputs.Count; i++)
            {
                var input = inputs[i];
                Log($"▶ {Path.GetFileName(input.TrimEnd('\\'))}");
                int index = i;
                var report = await Task.Run(() => ModConverter.Convert(input, output, copyOthers, Log,
                    p => BeginInvoke(() => _progress.Value = (int)Math.Clamp((index + p) / inputs.Count * 100, 0, 100))));
                total.Converted += report.Converted;
                total.AlreadyEnhanced += report.AlreadyEnhanced;
                total.Copied += report.Copied;
                total.Errors.AddRange(report.Errors);
                total.Targets.AddRange(report.Targets);
                total.InstallHints.AddRange(report.InstallHints);
                total.UnsupportedSteps.AddRange(report.UnsupportedSteps);
            }
        }
        catch (Exception ex) { Log("HATA: " + ex.Message); total.Errors.Add(ex.Message); }
        finally { UseWaitCursor = false; _working = false; }

        _progress.Value = 100;
        _lastReport = total;
        _lastOutput = output;
        _openOutput.Enabled = Directory.Exists(output);
        if (total.InstallHints.Count > 0)
        {
            Log("");
            Log("Paketin kurulum yerleri:");
            foreach (var h in total.InstallHints) Log("  " + h);
        }
        if (total.UnsupportedSteps.Count > 0)
        {
            Log("");
            Log("Elle yapılması gereken adımlar (otomatik kurulmaz):");
            foreach (var u in total.UnsupportedSteps) Log("  • " + u);
        }
        _installButton.Enabled = _install != null && total.Targets.Count > 0;
        _summary.Text = $"{total.Converted} dosya dönüştürüldü, {total.AlreadyEnhanced} zaten Enhanced, {total.Copied} kopyalandı" +
                        (total.Errors.Count > 0 ? $", {total.Errors.Count} hata." : ".") +
                        (total.Targets.Count > 0
                            ? "\nPaket hazır: \"Oyuna kur\" ile mods klasörüne kurabilirsiniz."
                            : "\nDosyaları Enhanced Explorer'da hedef arşiv klasörüne sürükleyip bırakın (mods yükleyicisi kuruluysa kopyaya yazılır).");
        _summary.ForeColor = total.Errors.Count > 0 ? Theme.Danger : Theme.Success;
    }

    private async Task InstallAsync()
    {
        if (_install == null || _lastReport == null || _lastReport.Targets.Count == 0 || _working) return;
        var list = string.Join("\n", _lastReport.Targets.Take(12).Select(t => "• " + t.Describe())) + (_lastReport.Targets.Count > 12 ? "\n…" : "");
        if (MessageBox.Show(this,
                $"{_lastReport.Targets.Count} dosya mods klasörüne kurulacak:\n\n{list}\n\n" +
                "Hedef arşivler ilk kez kullanılıyorsa önce mods klasörüne kopyalanır (büyük arşivlerde birkaç dakika sürebilir). Orijinal oyun dosyaları değişmez.\n\nKurulsun mu?",
                "Oyuna kur", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _working = true;
        _installButton.Enabled = false;
        Log("");
        Log("Kurulum başladı…");
        try
        {
            var result = await _install(_lastReport.Targets, s => { if (!s.Contains('%') || s.EndsWith("0")) Log("  · " + s); });
            if (result == null) return;
            foreach (var e in result.Errors) Log("✖ " + e);
            Log($"Kurulum bitti: {result.Installed} dosya kuruldu, {result.Errors.Count} hata.");
            _summary.Text = $"Kuruldu: {result.Installed} dosya" + (result.Errors.Count > 0 ? $", {result.Errors.Count} hata (günlüğe bakın)." : ". Oyunu açıp deneyebilirsiniz (hikaye modu, BattlEye kapalı).");
            _summary.ForeColor = result.Errors.Count > 0 ? Theme.Danger : Theme.Success;
        }
        catch (Exception ex)
        {
            Log("HATA: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Kurulamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _working = false;
            _installButton.Enabled = true;
        }
    }
}
