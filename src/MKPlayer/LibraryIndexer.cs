using System.Diagnostics;
using System.IO;
using System.Text.Json;


namespace MKPlayer;

internal sealed record IndexReport(int Seen, int Updated, int Missing, int Errors);

internal static class LibraryIndexer
{
    public static IndexReport Scan(History database, string root, CancellationToken token, Action<int>? progress = null)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var catalog = database.Catalog().Where(item => Same(item.Root, root)).ToArray();
        var known = catalog.GroupBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(item => item.Available).ThenByDescending(item => item.Added).First(),
                StringComparer.OrdinalIgnoreCase);
        var previous = database.IdentityHistory().GroupBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var refreshed = new List<CatalogMedia>();
        var errors = 0;
        var updated = 0;
        var probeExecutable = FindProbe();
        foreach (var file in Walk(root, token, () => errors++))
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(file.FullName)) continue;
            if (seen.Count % 10 == 0) progress?.Invoke(seen.Count);
            try
            {
                if (known.TryGetValue(file.FullName, out var old) && old.Size == file.Length && old.Modified == file.LastWriteTimeUtc.Ticks)
                {
                    if (!old.Available) refreshed.Add(old with { Available = true });
                    continue;
                }
                var fingerprint = MediaIdentity.Sample(file);
                var identity = MediaIdentity.Resolve(file, fingerprint, previous, allowMove: false);
                if (old is not null && fingerprint is not null && old.Fingerprint == fingerprint && old.Size == file.Length)
                    identity = identity with { MediaId = old.Id };
                if (old is not null && old.Id != identity.MediaId)
                    refreshed.Add(old with { Available = false });
                var probe = Probe(probeExecutable, file.FullName, token);
                refreshed.Add(new(identity.MediaId!, root, file.FullName, file.Length, file.LastWriteTimeUtc.Ticks,
                    fingerprint, old is not null && old.Id == identity.MediaId ? old.Added : DateTime.UtcNow.Ticks, true,
                    probe.Duration, probe.Width, probe.Height, probe.Codec, old is not null && old.Id == identity.MediaId ? old.Poster : null,
                    MediaFiles.Parse(file.FullName)));
                updated++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors++; }
            if (refreshed.Count >= 100) { database.SaveCatalog(refreshed, token); refreshed.Clear(); }
        }

        var missing = 0;
        if (errors == 0 || !Directory.Exists(root))
        {
            foreach (var item in catalog.Where(item => item.Available && !seen.Contains(item.Path)))
            {
                refreshed.Add(item with { Available = false });
                missing++;
            }
        }
        database.SaveCatalog(refreshed, token);
        progress?.Invoke(seen.Count);
        return new(seen.Count, updated, missing, errors);
    }

    public static IEnumerable<FileInfo> Walk(string root, CancellationToken token, Action onError)
    {
        var directories = new Stack<string>();
        directories.Push(root);
        while (directories.TryPop(out var directory))
        {
            token.ThrowIfCancellationRequested();
            IEnumerator<string> entries;
            try { entries = Directory.EnumerateFileSystemEntries(directory).GetEnumerator(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { onError(); continue; }

            using var iterator = entries;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                string entry;
                try
                {
                    if (!iterator.MoveNext()) break;
                    entry = iterator.Current;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { onError(); break; }
                FileAttributes attrs;
                try { attrs = File.GetAttributes(entry); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { onError(); continue; }
                if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
                if ((attrs & FileAttributes.Directory) != 0) directories.Push(entry);
                else if (MediaFiles.Supported(entry)) yield return new FileInfo(entry);
            }
        }
    }

    public static IReadOnlyList<CatalogMedia> FindCandidates(CatalogMedia old, string root, CancellationToken token)
    {
        if (old.Fingerprint is null) return [];
        var result = new List<CatalogMedia>();
        foreach (var file in Walk(root, token, () => { }))
        {
            try
            {
                if (file.Length == old.Size && MediaIdentity.Sample(file) == old.Fingerprint)
                    result.Add(old with { Root = root, Path = file.FullName, Modified = file.LastWriteTimeUtc.Ticks, Available = true });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (result.Count == 50) break;
        }
        return result;
    }

    public static (string? Series, int? Season, int? Episode, string Confidence) Group(CatalogMedia media,
        IReadOnlyDictionary<string, EpisodeEdit> edits)
    {
        var corrected = edits.GetValueOrDefault(media.Path)?.Metadata;
        var parsed = corrected ?? media.Inferred ?? MediaFiles.Parse(media.Path);
        if (parsed is null || corrected is { Series.Length: 0 }) return (null, null, null, "Chưa phân nhóm");
        var series = parsed.Series.Length > 0 ? parsed.Series : Path.GetFileName(Path.GetDirectoryName(media.Path));
        return (series, parsed.Season, parsed.Number, corrected is not null ? "Đã sửa tay" :
            parsed.Series.Length > 0 ? "Cao" : "Theo thư mục");
    }

    private static string? FindProbe()
    {
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        return directories.Prepend(AppContext.BaseDirectory).Select(path => Path.Combine(path.Trim('"'), "ffprobe.exe")).FirstOrDefault(File.Exists);
    }

    private static (double Duration, int Width, int Height, string? Codec) Probe(string? executable, string path, CancellationToken token)
    {
        if (executable is null) return default;
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var arg in new[] { "-v", "error", "-protocol_whitelist", "file", "-select_streams", "V:0",
            "-show_entries", "format=duration:stream=width,height,codec_name", "-of", "json", "-i", path })
            start.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(start);
            if (process is null) return default;
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            stop.CancelAfter(TimeSpan.FromSeconds(5));
            var output = process.StandardOutput.ReadToEndAsync(stop.Token);
            var error = process.StandardError.ReadToEndAsync(stop.Token);
            try
            {
                process.WaitForExitAsync(stop.Token).GetAwaiter().GetResult();
                error.GetAwaiter().GetResult();
                if (process.ExitCode != 0) return default;
                using var json = JsonDocument.Parse(output.GetAwaiter().GetResult());
                var root = json.RootElement;
                var duration = 0d;
                if (root.TryGetProperty("format", out var format) && format.TryGetProperty("duration", out var value))
                    double.TryParse(value.GetString(), System.Globalization.CultureInfo.InvariantCulture, out duration);
                if (!double.IsFinite(duration) || duration < 0) duration = 0;
                if (!root.TryGetProperty("streams", out var streams) || streams.GetArrayLength() == 0)
                    return (duration, 0, 0, null);
                var video = streams[0];
                return (duration, video.TryGetProperty("width", out var width) ? width.GetInt32() : 0,
                    video.TryGetProperty("height", out var height) ? height.GetInt32() : 0,
                    video.TryGetProperty("codec_name", out var codec) ? codec.GetString() : null);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { return default; }
            finally
            {
                if (!process.HasExited)
                {
                    try { process.Kill(); process.WaitForExit(); }
                    catch (InvalidOperationException) { }
                }
            }
        }
        catch (System.ComponentModel.Win32Exception) { return default; }
        catch (JsonException) { return default; }
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

}

