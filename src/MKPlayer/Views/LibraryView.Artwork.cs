using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace MKPlayer;

public partial class LibraryView
{
    private readonly Dictionary<Image, CancellationTokenSource> artworkRequests = new();
    private readonly Dictionary<(string Path, long Size, long Modified), WeakReference<BitmapImage>> artwork = new();
    private readonly object artworkGate = new();
    private readonly SemaphoreSlim artworkWorker = new(2);

    private void ArtworkLoaded(object sender, RoutedEventArgs e) => LoadArtwork((Image)sender);
    private void ArtworkUnloaded(object sender, RoutedEventArgs e) => CancelArtwork((Image)sender);
    private void ArtworkChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        var image = (Image)sender;
        if (image.IsLoaded) LoadArtwork(image);
    }

    private void CancelArtwork(Image image)
    {
        if (artworkRequests.Remove(image, out var old)) old.Cancel();
        image.Source = null;
    }

    private async void LoadArtwork(Image image)
    {
        CancelArtwork(image);
        var card = image.DataContext switch { LibraryCard c => c, LibraryTile t => t.Sample, _ => null };
        if (disposed || thumbnails is null || card is null || !card.Media.Available) return;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        artworkRequests[image] = request;
        try
        {
            var frame = await Task.Run(async () =>
            {
                await artworkWorker.WaitAsync(request.Token);
                try
                {
                    var local = LocalArtwork(card.Media);
                    if (local is not null) return local;
                    var bytes = await thumbnails!.Get(card.Media.Path, card.Duration > 0 ? Math.Min(card.Duration / 5, 60) : 0, request.Token);
                    if (bytes is null) return null;
                    using var stream = new MemoryStream(bytes);
                    return DecodeArtwork(stream);
                }
                finally { artworkWorker.Release(); }
            }, request.Token);
            if (!request.IsCancellationRequested && artworkRequests.GetValueOrDefault(image) == request) image.Source = frame;
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException or
            NotSupportedException or FormatException or System.ComponentModel.Win32Exception) { }
        finally
        {
            if (artworkRequests.GetValueOrDefault(image) == request) artworkRequests.Remove(image);
        }
    }

    private BitmapImage? LocalArtwork(CatalogMedia media)
    {
        var folder = Path.GetDirectoryName(media.Path)!;
        IEnumerable<string> paths = new[] { "poster.jpg", "folder.jpg", "cover.png", "backdrop.jpg", "backdrop.png" }
            .Select(name => Path.Combine(folder, name));
        if (media.Poster is { } manual) paths = paths.Prepend(manual);
        foreach (var path in paths)
        {
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > 32 * 1024 * 1024) continue;
                var key = (file.FullName, file.Length, file.LastWriteTimeUtc.Ticks);
                lock (artworkGate)
                    if (artwork.TryGetValue(key, out var cached) && cached.TryGetTarget(out var hit)) return hit;
                using var stream = file.OpenRead();
                var image = DecodeArtwork(stream);
                lock (artworkGate)
                {
                    if (artwork.Count >= 128) artwork.Remove(artwork.Keys.First());
                    artwork[key] = new(image);
                }
                return image;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FormatException) { }
        }
        return null;
    }

    private static BitmapImage DecodeArtwork(Stream stream)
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
