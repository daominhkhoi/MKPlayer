using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace MKPlayer;

internal sealed record UpdateInfo(Version Version, string PageUrl, string DownloadUrl, long Size, string Sha256);

/// <summary>
/// Checks the latest GitHub release, downloads its installer and runs it as an in-place update.
/// The installer is only started after its size and SHA-256 match what GitHub published for the asset.
/// </summary>
internal static class Updater
{
    public const string Repository = "daominhkhoi/MKPlayer";
    public const string AssetName = "MKPlayer-Setup.exe";
    public const string ManifestName = "update.json";
    private static readonly Lazy<HttpClient> http = new(() =>
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MKPlayer", Current.ToString(3)));
        return client;
    });

    /// <summary>Running version; MK_UPDATE_FROM overrides it for QA (like MK_DATA_DIR).</summary>
    public static Version Current =>
        Version.TryParse(Environment.GetEnvironmentVariable("MK_UPDATE_FROM"), out var forced) ? Normalize(forced)
            : Normalize(Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0));

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    public static bool IsNewer(UpdateInfo info, Version current) => Normalize(info.Version) > Normalize(current);

    /// <summary>Reads a GitHub "latest release" payload. Null when it has no usable, verifiable installer.</summary>
    public static UpdateInfo? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.TryGetProperty("draft", out var draft) && draft.GetBoolean()) return null;
        if (root.TryGetProperty("prerelease", out var pre) && pre.GetBoolean()) return null;
        var tag = root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V');
        if (!Version.TryParse(tag, out var version)) return null;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != AssetName) continue;
            var url = asset.GetProperty("browser_download_url").GetString();
            var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() : null;
            if (url is null || !TrustedUrl(url) || digest is null || !digest.StartsWith("sha256:", StringComparison.Ordinal)) return null;
            return new(Normalize(version), root.GetProperty("html_url").GetString() ?? $"https://github.com/{Repository}/releases",
                url, asset.GetProperty("size").GetInt64(), digest["sha256:".Length..].ToLowerInvariant());
        }
        return null;
    }

    /// <summary>Reads the update.json published with each release (written by scripts/package.ps1).</summary>
    public static UpdateInfo? ParseManifest(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!Version.TryParse(root.GetProperty("version").GetString(), out var version)) return null;
        var url = root.GetProperty("url").GetString();
        var sha = root.GetProperty("sha256").GetString();
        if (url is null || !TrustedUrl(url) || sha is not { Length: 64 } || !sha.All(Uri.IsHexDigit)) return null;
        return new(Normalize(version), root.TryGetProperty("notes", out var notes) ? notes.GetString() ?? "" : $"https://github.com/{Repository}/releases",
            url, root.GetProperty("size").GetInt64(), sha.ToLowerInvariant());
    }

    internal static bool TrustedUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host == "github.com" && uri.AbsolutePath.StartsWith($"/{Repository}/releases/download/", StringComparison.Ordinal);

    public static async Task<UpdateInfo?> CheckAsync(CancellationToken token)
    {
        // The release download link is served by GitHub's CDN without the API's 60 requests/hour limit.
        using (var manifest = await http.Value.GetAsync($"https://github.com/{Repository}/releases/latest/download/{ManifestName}", token))
            if (manifest.IsSuccessStatusCode) return ParseManifest(await manifest.Content.ReadAsStringAsync(token));
        // Fallback for releases published without update.json.
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.Value.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(token));
    }

    /// <summary>Downloads the installer to %TEMP%\MKPlayer-Update and verifies it; throws InvalidDataException on mismatch.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<double>? progress, CancellationToken token)
    {
        if (!TrustedUrl(info.DownloadUrl)) throw new InvalidDataException("Địa chỉ tải không hợp lệ.");
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "MKPlayer-Update")).FullName;
        var target = Path.Combine(folder, $"MKPlayer-Setup-{info.Version.ToString(3)}.exe");
        if (File.Exists(target) && await Verify(target, info, token)) return target;
        var partial = target + ".part";
        using (var response = await http.Value.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, token))
        {
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(token);
            await using var file = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            var buffer = new byte[1 << 16];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, token)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), token);
                done += read;
                if (done > info.Size) throw new InvalidDataException("Tệp tải về lớn hơn dự kiến.");
                progress?.Report((double)done / info.Size);
            }
        }
        if (!await Verify(partial, info, token))
        {
            File.Delete(partial);
            throw new InvalidDataException("Tệp tải về không khớp mã kiểm tra SHA-256 của bản phát hành.");
        }
        File.Move(partial, target, overwrite: true);
        return target;
    }

    private static async Task<bool> Verify(string path, UpdateInfo info, CancellationToken token)
    {
        if (new FileInfo(path).Length != info.Size) return false;
        await using var stream = File.OpenRead(path);
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token));
        return hash == info.Sha256;
    }

    /// <summary>Runs the verified installer silently; it replaces the app in place and reopens it when done.</summary>
    public static void Install(string installer) =>
        Process.Start(new ProcessStartInfo(installer) { ArgumentList = { "/SILENT", "/SP-", "/NOCANCEL", "/CLOSEAPPLICATIONS" }, UseShellExecute = false });
}
