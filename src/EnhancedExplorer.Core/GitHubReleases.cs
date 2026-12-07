using System.Net.Http.Headers;
using System.Text.Json;

namespace EnhancedExplorer.Core;

/// <summary>A GitHub release, reduced to what the updater and the loader downloader need.</summary>
public sealed record GitHubRelease(string Tag, string Name, string Notes, string HtmlUrl, IReadOnlyList<GitHubAsset> Assets)
{
    /// <summary>The release's version from its tag ("v0.8.0" → 0.8.0), or null if the tag is not a version.</summary>
    public Version? Version => GitHubReleases.ParseVersion(Tag);
}

public sealed record GitHubAsset(string Name, string DownloadUrl, long Size);

/// <summary>Minimal client for the public GitHub releases API (no token: 60 requests/hour per IP is plenty).</summary>
public static class GitHubReleases
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("EnhancedExplorer", "1.0"));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return http;
    }

    /// <summary>The latest (non-draft, non-prerelease) release of owner/repo.</summary>
    public static Task<GitHubRelease> GetLatestAsync(string repo, CancellationToken ct = default) =>
        GetAsync($"https://api.github.com/repos/{repo}/releases/latest", ct);

    /// <summary>The release with the given tag.</summary>
    public static Task<GitHubRelease> GetByTagAsync(string repo, string tag, CancellationToken ct = default) =>
        GetAsync($"https://api.github.com/repos/{repo}/releases/tags/{tag}", ct);

    private static async Task<GitHubRelease> GetAsync(string url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var resp = await Http.GetAsync(url, timeout.Token).ConfigureAwait(false);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException("GitHub'da yayımlanmış sürüm bulunamadı.");
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"GitHub yanıtı: {(int)resp.StatusCode} {resp.ReasonPhrase}");
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
        var r = doc.RootElement;
        string S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        var assets = new List<GitHubAsset>();
        if (r.TryGetProperty("assets", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var a in arr.EnumerateArray())
                assets.Add(new GitHubAsset(S(a, "name"), S(a, "browser_download_url"),
                    a.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var n) ? n : 0));
        return new GitHubRelease(S(r, "tag_name"), S(r, "name"), S(r, "body"), S(r, "html_url"), assets);
    }

    /// <summary>Downloads a URL to a file, reporting progress 0–100 when the size is known.</summary>
    public static async Task DownloadAsync(string url, string target, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? -1;
        var tmp = target + ".part";
        await using (var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true))
        {
            var buf = new byte[1 << 16];
            long done = 0; int read, last = -1;
            while ((read = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, read), ct).ConfigureAwait(false);
                done += read;
                if (total > 0)
                {
                    int pct = (int)(done * 100 / total);
                    if (pct != last) { last = pct; progress?.Report(pct); }
                }
            }
        }
        File.Move(tmp, target, true);
    }

    /// <summary>"v0.8.0" / "0.8" / "V1.2.3-beta" → a three-part version; null if there is no version in it.</summary>
    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim().TrimStart('v', 'V');
        int cut = t.IndexOfAny(['-', '+', ' ']);
        if (cut >= 0) t = t[..cut];
        if (!System.Version.TryParse(t.Contains('.') ? t : t + ".0", out var v)) return null;
        return Normalize(v);
    }

    /// <summary>Drops the revision and fills missing parts with 0, so 0.8 == 0.8.0 == 0.8.0.0.</summary>
    public static Version Normalize(Version v) => new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));
}
