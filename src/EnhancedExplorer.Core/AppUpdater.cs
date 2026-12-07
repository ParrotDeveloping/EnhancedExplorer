using System.Diagnostics;
using System.IO.Compression;

namespace EnhancedExplorer.Core;

/// <summary>
/// Self-update from GitHub releases: checks the latest release of <see cref="Repo"/>, downloads its zip
/// asset to %TEMP%, extracts it and hands over to a small PowerShell script that waits for the app to exit,
/// copies the new files over the app folder and starts the app again. User settings live in %APPDATA%
/// and are never touched; files that are not in the zip (e.g. loader\) stay.
/// </summary>
public static class AppUpdater
{
    public const string Repo = "ParrotDeveloping/EnhancedExplorer";

    public sealed record CheckResult(Version Current, GitHubRelease Release, bool IsNewer)
    {
        public Version? Latest => Release.Version;
        public GitHubAsset? ZipAsset => Release.Assets.FirstOrDefault(a => a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Asks GitHub for the latest release and compares its tag with <paramref name="current"/>.</summary>
    public static async Task<CheckResult> CheckAsync(Version current, CancellationToken ct = default)
    {
        var release = await GitHubReleases.GetLatestAsync(Repo, ct).ConfigureAwait(false);
        var latest = release.Version;
        var cur = GitHubReleases.Normalize(current);
        return new CheckResult(cur, release, latest != null && latest > cur);
    }

    /// <summary>
    /// Downloads and extracts the release zip. Returns the folder holding the new program files
    /// (the zip's root, or its single top-level folder).
    /// </summary>
    public static async Task<string> DownloadAsync(CheckResult check, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var asset = check.ZipAsset ?? throw new InvalidOperationException("Bu sürümde indirilecek zip dosyası yok.");
        var work = Path.Combine(Path.GetTempPath(), "EnhancedExplorer-update-" + check.Release.Tag);
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        var zip = Path.Combine(work, asset.Name);
        await GitHubReleases.DownloadAsync(asset.DownloadUrl, zip, progress, ct).ConfigureAwait(false);
        var dir = Path.Combine(work, "files");
        ZipFile.ExtractToDirectory(zip, dir);
        // a zip with a single top-level folder: use that folder
        while (Directory.GetFiles(dir).Length == 0 && Directory.GetDirectories(dir) is [var only]) dir = only;
        if (!Directory.EnumerateFiles(dir, "*.exe").Any())
            throw new InvalidOperationException("İndirilen zip'te program dosyası bulunamadı.");
        return dir;
    }

    /// <summary>
    /// Writes the updater script to %TEMP% and starts it. The caller must exit right after this;
    /// the script waits for process <paramref name="pid"/> to end before copying.
    /// </summary>
    public static void StartUpdater(string newFilesDir, string appDir, string exePath, int pid)
    {
        var script = Path.Combine(Path.GetTempPath(), "EnhancedExplorer-updater.ps1");
        File.WriteAllText(script, UpdaterScript, new System.Text.UTF8Encoding(true));
        bool elevate = !CanWrite(appDir);
        var psi = new ProcessStartInfo("powershell.exe")
        {
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\" " +
                        $"-ProcessId {pid} -Source \"{newFilesDir}\" -Target \"{appDir.TrimEnd('\\')}\" -Exe \"{exePath}\"",
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        if (elevate) psi.Verb = "runas"; // e.g. installed under Program Files
        Process.Start(psi);
    }

    private static bool CanWrite(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, ".ee-write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception) { return false; }
    }

    private const string UpdaterScript = """
        param([int]$ProcessId, [string]$Source, [string]$Target, [string]$Exe)
        $ErrorActionPreference = 'Stop'
        $log = Join-Path $env:TEMP 'EnhancedExplorer-updater.log'
        "[$(Get-Date -Format s)] update: $Source -> $Target" | Out-File $log -Encoding utf8
        try { Wait-Process -Id $ProcessId -Timeout 120 -ErrorAction SilentlyContinue } catch { }
        $ok = $false
        for ($i = 0; $i -lt 20 -and -not $ok; $i++) {
            try {
                Copy-Item -Path (Join-Path $Source '*') -Destination $Target -Recurse -Force
                $ok = $true
            } catch {
                "copy attempt $($i + 1) failed: $($_.Exception.Message)" | Out-File $log -Append -Encoding utf8
                Start-Sleep -Seconds 1
            }
        }
        if ($ok) { 'copied' | Out-File $log -Append -Encoding utf8 }
        else {
            Add-Type -AssemblyName PresentationFramework
            [System.Windows.MessageBox]::Show("Güncelleme kopyalanamadı. Ayrıntılar: $log", 'Enhanced Explorer') | Out-Null
        }
        Start-Process -FilePath $Exe -WorkingDirectory $Target
        """;
}
