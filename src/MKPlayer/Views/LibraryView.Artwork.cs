using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace MKPlayer;

public partial class LibraryView
{
    private readonly Dictionary<Image, CancellationTokenSource> artworkRequests = new();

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
        if (disposed || thumbnails is null) return;
        var context = image.DataContext;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        Task<BitmapImage?>? load = context switch
        {
            LibraryCard { Media.Available: true } card => Artwork.ForMedia(card.Media, thumbnails, request.Token),
            LibraryTile { Kind: TileKind.Folder, Folder: { } root } tile => Artwork.ForFolder(root, tile.Sample?.Media, thumbnails, request.Token),
            LibraryTile { Sample.Media.Available: true } tile => Artwork.ForMedia(tile.Sample!.Media, thumbnails, request.Token),
            FolderEntry { Path.Length: > 0 } folder => Artwork.ForFolder(folder.Path, folder.Sample, thumbnails, request.Token),
            _ => null
        };
        if (load is null) return;
        artworkRequests[image] = request;
        try
        {
            var frame = await load;
            if (!request.IsCancellationRequested && artworkRequests.GetValueOrDefault(image) == request) image.Source = frame;
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException or
            NotSupportedException or FormatException or System.ComponentModel.Win32Exception) { }
        finally
        {
            if (artworkRequests.GetValueOrDefault(image) == request) artworkRequests.Remove(image);
        }
    }
}
