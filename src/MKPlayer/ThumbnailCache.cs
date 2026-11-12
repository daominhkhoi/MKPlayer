using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace MKPlayer;

internal readonly record struct ThumbnailKey(string Path, long Size, long Modified, long Bucket)
{
    public static long BucketFor(double seconds) => (long)Math.Floor(seconds / 2);
    public static ThumbnailKey From(FileInfo file, double seconds) =>
        new(file.FullName.ToUpperInvariant(), file.Length, file.LastWriteTimeUtc.Ticks, BucketFor(seconds));
}

internal sealed class ThumbnailCache
{
    private readonly object gate = new();
    private readonly Dictionary<ThumbnailKey, LinkedListNode<(ThumbnailKey Key, byte[] Bytes)>> entries = [];
    private readonly LinkedList<(ThumbnailKey Key, byte[] Bytes)> recent = new();
    private readonly SemaphoreSlim worker = new(1);
    private readonly Func<string, double, CancellationToken, Task<byte[]?>> extract;
    private int bytes, epoch;
    private int limit = 12 * 1024 * 1024;

    public ThumbnailCache(Func<string, double, CancellationToken, Task<byte[]?>>? extractor = null) =>
        extract = extractor ?? Extract;

    public int Bytes { get { lock (gate) return bytes; } }

    public void SetLimit(int maximumBytes)
    {
        lock (gate) { limit = Math.Max(0, maximumBytes); Trim(); }
    }

    public void Clear()
    {
        lock (gate)
        {
            epoch++;
            entries.Clear();
            recent.Clear();
            bytes = 0;
        }
    }

    public Task<byte[]?> Get(string path, double seconds, CancellationToken token)
    {
        int version;
        lock (gate) version = epoch;
        return Task.Run(async () =>
        {
            if (!double.IsFinite(seconds) || seconds < 0) return null;
            await worker.WaitAsync(token);
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists) return null;
                var key = ThumbnailKey.From(file, seconds);
                lock (gate)
                {
                    if (entries.TryGetValue(key, out var hit))
                    {
                        recent.Remove(hit);
                        recent.AddFirst(hit);
                        return hit.Value.Bytes;
                    }
                }

                var result = await extract(path, key.Bucket * 2d, token);
                token.ThrowIfCancellationRequested();
                file.Refresh();
                if (!file.Exists || ThumbnailKey.From(file, seconds) != key) return null;
                if (result is null) return null;
                lock (gate)
                {
                    if (version == epoch && result.Length <= limit && limit > 0)
                    {
                        while (recent.Last is { } last && (bytes > limit - result.Length || entries.Count >= 512))
                            Evict(last);
                        entries[key] = recent.AddFirst((key, result));
                        bytes += result.Length;
                    }
                }
                return result;
            }
            finally { worker.Release(); }
        }, token);
    }

    public async Task DrainAsync()
    {
        await worker.WaitAsync();
        worker.Release();
    }

    private void Trim()
    {
        while (bytes > limit && recent.Last is { } last) Evict(last);
    }

    private void Evict(LinkedListNode<(ThumbnailKey Key, byte[] Bytes)> entry)
    {
        entries.Remove(entry.Value.Key);
        bytes -= entry.Value.Bytes.Length;
        recent.Remove(entry);
    }

    private static async Task<byte[]?> Extract(string path, double seconds, CancellationToken token)
    {
        var adjacent = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        var start = new ProcessStartInfo(File.Exists(adjacent) ? adjacent : "ffmpeg.exe")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var argument in new[] { "-nostdin", "-v", "error", "-threads", "1", "-ss",
            seconds.ToString("R", CultureInfo.InvariantCulture), "-protocol_whitelist", "file,pipe", "-i", path,
            "-map", "0:V:0", "-frames:v", "1", "-vf", "scale=192:108:force_original_aspect_ratio=decrease,pad=192:108:(ow-iw)/2:(oh-ih)/2",
            "-threads", "1", "-f", "image2pipe", "-c:v", "png", "pipe:1" })
            start.ArgumentList.Add(argument);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(6));
        using var process = Process.Start(start) ?? throw new Win32Exception("Không khởi chạy được FFmpeg.");
        using var abort = deadline.Token.Register(() => KillIfRunning(process));
        var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null, deadline.Token);
        try
        {
            using var output = new MemoryStream();
            var buffer = new byte[16384];
            int read;
            while ((read = await process.StandardOutput.BaseStream.ReadAsync(buffer, deadline.Token)) > 0)
            {
                if (output.Length + read > 512 * 1024) return null;
                output.Write(buffer, 0, read);
            }
            await process.WaitForExitAsync(deadline.Token);
            return process.ExitCode == 0 && output.Length > 0 ? output.ToArray() : null;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
        finally
        {
            if (!process.HasExited)
            {
                KillIfRunning(process);
                await process.WaitForExitAsync();
            }
            try { await stderr; } catch (OperationCanceledException) { }
        }
    }
    private static void KillIfRunning(Process process)
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) { }
        catch (Win32Exception) { }
    }
}

