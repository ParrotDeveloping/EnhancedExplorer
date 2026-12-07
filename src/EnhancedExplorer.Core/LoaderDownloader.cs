using System.IO.Compression;

namespace EnhancedExplorer.Core;

/// <summary>
/// The mods loader files are not shipped with the program (RageOpenV's author asks that its binary is not
/// redistributed; Ultimate ASI Loader is not ours either). This downloads them from their official GitHub
/// releases, on the user's confirmation, into the program's loader\ folder (or %LOCALAPPDATA% if that is
/// not writable).
/// </summary>
public static class LoaderDownloader
{
    public sealed record Source(string FileName, string Repo, string? Tag, string AssetName, string EntryName, string License);

    public static readonly Source RageOpenV =
        new("RageOpenV.asi", "Chiheb-Bacha/RageOpenV", "v1.0", "RageOpenV.zip", "RageOpenV.asi", "GPL-3.0");

    /// <summary>Ultimate ASI Loader x64; its dinput8.dll is saved as xinput1_4.dll (a DLL the game loads at start).</summary>
    public static readonly Source UltimateAsiLoader =
        new("xinput1_4.dll", "ThirteenAG/Ultimate-ASI-Loader", null, "Ultimate-ASI-Loader-NoPDB_x64.zip", "dinput8.dll", "MIT");

    public static Source For(string fileName) =>
        fileName.Equals(RageOpenV.FileName, StringComparison.OrdinalIgnoreCase) ? RageOpenV
        : fileName.Equals(UltimateAsiLoader.FileName, StringComparison.OrdinalIgnoreCase) ? UltimateAsiLoader
        : throw new ArgumentException("Bilinmeyen yükleyici dosyası: " + fileName);

    /// <summary>Human-readable origin, for the confirmation dialog.</summary>
    public static string Describe(Source s) =>
        $"{s.FileName}  ←  github.com/{s.Repo} ({s.Tag ?? "son sürüm"}, {s.AssetName}, {s.License})";

    /// <summary>Downloads one loader file and returns its local path.</summary>
    public static async Task<string> DownloadAsync(Source s, IProgress<string>? status = null, CancellationToken ct = default)
    {
        status?.Report($"{s.FileName}: sürüm bilgisi alınıyor…");
        var release = s.Tag != null
            ? await GitHubReleases.GetByTagAsync(s.Repo, s.Tag, ct).ConfigureAwait(false)
            : await GitHubReleases.GetLatestAsync(s.Repo, ct).ConfigureAwait(false);
        var asset = release.Assets.FirstOrDefault(a => a.Name.Equals(s.AssetName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"{s.Repo} {release.Tag} sürümünde {s.AssetName} bulunamadı.");

        var work = Path.Combine(Path.GetTempPath(), "EnhancedExplorer-loader-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var zip = Path.Combine(work, asset.Name);
            await GitHubReleases.DownloadAsync(asset.DownloadUrl, zip,
                new Progress<int>(p => status?.Report($"{s.FileName}: indiriliyor %{p}")), ct).ConfigureAwait(false);
            using var archive = ZipFile.OpenRead(zip);
            var entry = archive.Entries.FirstOrDefault(e => e.Name.Equals(s.EntryName, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"{asset.Name} içinde {s.EntryName} bulunamadı.");
            var dir = ModsFolder.WritableLoaderDir();
            var target = Path.Combine(dir, s.FileName);
            entry.ExtractToFile(target, true);
            status?.Report($"{s.FileName} indirildi ({release.Tag}).");
            return target;
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (Exception) { /* temp leftovers are harmless */ }
        }
    }
}
