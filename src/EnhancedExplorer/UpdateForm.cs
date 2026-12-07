using System.Diagnostics;
using EnhancedExplorer.Core;

namespace EnhancedExplorer;

/// <summary>Themed "new version available" dialog: release notes, then download + hand over to the updater.</summary>
internal sealed class UpdateForm : Form
{
    private readonly AppUpdater.CheckResult _check;
    private readonly Button _update, _later, _skip;
    private readonly ProgressBar _progress;
    private readonly Label _status;

    /// <summary>True when the user chose "Bu sürümü atla".</summary>
    public bool Skipped { get; private set; }

    public UpdateForm(AppUpdater.CheckResult check)
    {
        _check = check;
        Text = "Güncelleme — Enhanced Explorer";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(LogicalToDeviceUnits(560), LogicalToDeviceUnits(440));
        int pad = LogicalToDeviceUnits(16);

        var title = new Label
        {
            Text = "Yeni sürüm var: " + (check.Release.Name.Length > 0 ? check.Release.Name : check.Release.Tag),
            Font = new Font("Segoe UI Semibold", 12f),
            AutoSize = true,
            Location = new Point(pad, pad),
        };
        var sub = new Label
        {
            Text = $"Kurulu sürüm: {check.Current}   •   Yeni sürüm: {check.Latest}",
            ForeColor = Theme.SubText,
            AutoSize = true,
            Location = new Point(pad, title.Bottom + LogicalToDeviceUnits(14)),
        };
        var notes = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Theme.CardBack,
            ForeColor = Theme.Text,
            Text = string.IsNullOrWhiteSpace(check.Release.Notes) ? "(Sürüm notu yok.)" : check.Release.Notes.Replace("\r\n", "\n").Replace("\n", Environment.NewLine),
            Location = new Point(pad, sub.Bottom + LogicalToDeviceUnits(30)),
            Size = new Size(ClientSize.Width - 2 * pad, LogicalToDeviceUnits(250)),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        var link = new LinkLabel
        {
            Text = "GitHub'da aç",
            AutoSize = true,
            LinkColor = Theme.Accent,
            ActiveLinkColor = Theme.Accent,
            Location = new Point(pad, notes.Bottom + LogicalToDeviceUnits(8)),
        };
        link.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(check.Release.HtmlUrl) { UseShellExecute = true }); } catch (Exception) { }
        };
        _status = new Label { AutoSize = true, ForeColor = Theme.SubText, Location = new Point(link.Right + pad, link.Top) };
        _progress = new ProgressBar
        {
            Location = new Point(pad, link.Bottom + LogicalToDeviceUnits(8)),
            Size = new Size(ClientSize.Width - 2 * pad, LogicalToDeviceUnits(6)),
            Visible = false,
        };

        _update = MakeButton("Güncelle", true);
        _later = MakeButton("Sonra", false);
        _skip = MakeButton("Bu sürümü atla", false);
        int by = ClientSize.Height - pad - _update.Height;
        _update.Location = new Point(ClientSize.Width - pad - _update.Width, by);
        _later.Location = new Point(_update.Left - LogicalToDeviceUnits(8) - _later.Width, by);
        _skip.Location = new Point(pad, by);
        _update.Click += async (_, _) => await UpdateAsync();
        _later.Click += (_, _) => Close();
        _skip.Click += (_, _) => { Skipped = true; Close(); };
        if (check.ZipAsset == null)
        {
            _update.Enabled = false;
            _status.Text = "Bu sürümde indirilecek dosya yok.";
        }

        Controls.AddRange(new Control[] { title, sub, notes, link, _status, _progress, _update, _later, _skip });
        AcceptButton = _update;
        CancelButton = _later;
    }

    private Button MakeButton(string text, bool primary)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(LogicalToDeviceUnits(96), LogicalToDeviceUnits(32)),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Theme.Accent : Theme.ButtonBack,
            ForeColor = primary ? Theme.AccentText : Theme.Text,
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = primary ? Theme.Blend(Theme.Accent, Color.White, 0.12f) : Theme.ButtonHover;
        return b;
    }

    private async Task UpdateAsync()
    {
        _update.Enabled = _later.Enabled = _skip.Enabled = false;
        ControlBox = false;
        _progress.Visible = true;
        _status.Text = "İndiriliyor…";
        try
        {
            var dir = await AppUpdater.DownloadAsync(_check, new Progress<int>(p =>
            {
                _progress.Value = Math.Clamp(p, 0, 100);
                _status.Text = $"İndiriliyor… %{p}";
            }));
            _status.Text = "Kuruluyor, program yeniden başlatılacak…";
            var exe = Environment.ProcessPath ?? Application.ExecutablePath;
            AppUpdater.StartUpdater(dir, AppContext.BaseDirectory, exe, Environment.ProcessId);
            DialogResult = DialogResult.OK;
            Application.Exit();
        }
        catch (Exception ex)
        {
            _progress.Visible = false;
            _status.Text = "";
            _update.Enabled = _later.Enabled = _skip.Enabled = true;
            ControlBox = true;
            MessageBox.Show(this, UpdateUi.Describe(ex), "Güncelleme", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

/// <summary>Startup and menu-driven update checks.</summary>
internal static class UpdateUi
{
    public static Version CurrentVersion =>
        GitHubReleases.Normalize(typeof(UpdateUi).Assembly.GetName().Version ?? new Version(0, 0, 0));

    /// <summary>Friendly text for network failures (offline, timeouts, rate limit).</summary>
    public static string Describe(Exception ex) => ex switch
    {
        System.Net.Http.HttpRequestException => "GitHub'a bağlanılamadı. İnternet bağlantınızı kontrol edin.\n\n" + ex.Message,
        TaskCanceledException or OperationCanceledException => "GitHub yanıt vermedi (zaman aşımı). Daha sonra tekrar deneyin.",
        _ => ex.Message,
    };

    /// <summary>
    /// Checks for a newer release. <paramref name="manual"/>: from the menu (always reports the result);
    /// otherwise a quiet startup check that respects the interval and the skipped version.
    /// </summary>
    public static async Task CheckAsync(Form owner, AppSettings settings, bool manual)
    {
        if (!manual)
        {
            if (!settings.CheckForUpdates) return;
            var interval = TimeSpan.FromHours(Math.Max(1, settings.UpdateCheckIntervalHours));
            if (settings.LastUpdateCheck is { } last && DateTime.UtcNow - last < interval) return;
        }
        AppUpdater.CheckResult result;
        try
        {
            result = await AppUpdater.CheckAsync(CurrentVersion);
            settings.LastUpdateCheck = DateTime.UtcNow;
            settings.Save();
        }
        catch (Exception ex)
        {
            if (manual && !owner.IsDisposed)
                MessageBox.Show(owner, UpdateUi.Describe(ex), "Güncellemeleri denetle", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (owner.IsDisposed) return;
        if (!result.IsNewer)
        {
            if (manual)
                MessageBox.Show(owner, $"Enhanced Explorer güncel ({result.Current}).\nGitHub'daki son sürüm: {result.Release.Tag}",
                    "Güncellemeleri denetle", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!manual && settings.SkippedVersion == result.Release.Tag) return;
        using var form = new UpdateForm(result);
        form.ShowDialog(owner);
        if (form.Skipped) { settings.SkippedVersion = result.Release.Tag; settings.Save(); }
    }
}
