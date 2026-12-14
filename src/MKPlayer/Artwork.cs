using System.IO;
using System.Windows.Media.Imaging;

namespace MKPlayer;

/// <summary>
/// Poster and thumbnail images shared by the library and home pages: local artwork files first
/// (poster.jpg, folder.jpg…), then a frame grabbed from the video. Decoding is bounded to two at a time.
/// </summary>
internal static class Artwork
{
    private static readonly string[] Names = ["poster.jpg", "folder.jpg", "cover.jpg", "cover.png", "backdrop.jpg", "backdrop.png"];
    private static readonly Dictionary<(string Path, long Size, long Modified), WeakReference<BitmapImage>> cache = new();
    private static readonly object gate = new();
    private static readonly SemaphoreSlim worker = new(2);

    /// <summary>Artwork for one video: its manual poster, artwork beside it, or a frame from it.</summary>
    public static Task<BitmapImage?> ForMedia(CatalogMedia media, ThumbnailCache thumbnails, CancellationToken token) =>
        Load(Candidates(Path.GetDirectoryName(media.Path)!, media.Poster), media, thumbnails, token);

    /// <summary>Artwork for a folder: artwork in the folder itself, else the artwork of a sample video inside it.</summary>
    public static Task<BitmapImage?> ForFolder(string root, CatalogMedia? sample, ThumbnailCache thumbnails, CancellationToken token)
    {
        var paths = Candidates(root, null);
        if (sample is not null) paths = paths.Concat(Candidates(Path.GetDirectoryName(sample.Path)!, sample.Poster));
        return Load(paths, sample, thumbnails, token);
    }

    /// <summary>The video that represents a folder: the first available one by path, so it stays stable between scans.</summary>
    public static CatalogMedia? Sample(IEnumerable<CatalogMedia> catalog, string root) =>
        catalog.Where(c => c.Available && string.Equals(c.Root, root, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Path, StringComparer.OrdinalIgnoreCase).FirstOrDefault();

    private static IEnumerable<string> Candidates(string folder, string? manual)
    {
        var paths = Names.Select(name => Path.Combine(folder, name));
        return manual is null ? paths : paths.Prepend(manual);
    }

    private static Task<BitmapImage?> Load(IEnumerable<string> paths, CatalogMedia? media, ThumbnailCache thumbnails, CancellationToken token) =>
        Task.Run(async () =>
        {
            await worker.WaitAsync(token);
            try
            {
                if (Local(paths) is { } local) return local;
                if (media is null || !media.Available) return null;
                var at = media.Duration > 0 ? Math.Min(media.Duration / 5, 60) : 0;
                var bytes = await thumbnails.Get(media.Path, at, token);
                if (bytes is null) return null;
                using var stream = new MemoryStream(bytes);
                return Decode(stream);
            }
            finally { worker.Release(); }
        }, token);

    private static BitmapImage? Local(IEnumerable<string> paths)
    {
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > 32 * 1024 * 1024) continue;
                var key = (file.FullName, file.Length, file.LastWriteTimeUtc.Ticks);
                lock (gate)
                    if (cache.TryGetValue(key, out var cached) && cached.TryGetTarget(out var hit)) return hit;
                using var stream = file.OpenRead();
                var image = Decode(stream);
                lock (gate)
                {
                    if (cache.Count >= 128) cache.Remove(cache.Keys.First());
                    cache[key] = new(image);
                }
                return image;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FormatException) { }
        }
        return null;
    }

    private static BitmapImage Decode(Stream stream)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 320;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
