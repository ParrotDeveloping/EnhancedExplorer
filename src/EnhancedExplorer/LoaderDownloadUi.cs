using EnhancedExplorer.Core;

namespace EnhancedExplorer;

/// <summary>Asks to download missing loader files from their official GitHub releases, then downloads them.</summary>
internal static class LoaderDownloadUi
{
    /// <summary>True when every file in <paramref name="files"/> is available locally (after downloading if needed).</summary>
    public static async Task<bool> EnsureAsync(IWin32Window owner, IEnumerable<string> files, Action<string>? status = null)
    {
        var missing = ModsFolder.MissingLoaderFiles(files);
        if (missing.Count == 0) return true;
        var lines = string.Join("\n", missing.Select(f => "• " + LoaderDownloader.Describe(LoaderDownloader.For(f))));
        if (MessageBox.Show(owner,
                "Şu yükleyici dosyaları programla birlikte gelmiyor (lisans gereği yeniden dağıtılmıyor):\n\n" + lines +
                "\n\nResmi GitHub sürümlerinden indirilsin mi?",
                "Yükleyiciyi indir", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return false;
        var old = Cursor.Current;
        Cursor.Current = Cursors.WaitCursor;
        try
        {
            var progress = new Progress<string>(s => status?.Invoke(s));
            foreach (var f in missing)
                await LoaderDownloader.DownloadAsync(LoaderDownloader.For(f), progress);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "İndirme başarısız: " + UpdateUi.Describe(ex), "Yükleyiciyi indir", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        finally { Cursor.Current = old; }
    }
}
