using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MKPlayer;

public partial class MainWindow
{
    private readonly ThumbnailCache thumbnailCache = new();
    private CancellationTokenSource? previewRequest;
    private long? previewBucket;
    private bool ffmpegMissing, closingPreview, previewDrained;

    private void UpdateThumbnail(double x)
    {
        var seconds = PointerTime(x);
        if (closingPreview || !ready || current is null || !SeekState.Valid(seconds, duration)) { CloseThumbnail(); return; }
        PreviewTime.Text = SeekState.Format(seconds);
        TimelinePreview.HorizontalOffset = Math.Clamp(x, 0, Timeline.ActualWidth) - 103;
        TimelinePreview.IsOpen = true;
        if (preferences.Video.LowPower)
        {
            previewRequest?.Cancel();
            previewBucket = null;
            PreviewFrame.Visibility = PreviewStatus.Visibility = Visibility.Collapsed;
            return;
        }
        var bucket = ThumbnailKey.BucketFor(seconds);
        if (previewBucket == bucket) return;
        previewBucket = bucket;
        previewRequest?.Cancel();
        PreviewFrame.Source = null;
        PreviewFrame.Visibility = Visibility.Collapsed;
        PreviewStatus.Visibility = Visibility.Visible;
        PreviewStatus.Text = ffmpegMissing ? "Cần FFmpeg để xem ảnh" : "Đang tạo ảnh…";
        if (!ffmpegMissing) _ = ShowThumbnail(current, seconds);
    }

    private async Task ShowThumbnail(string path, double seconds)
    {
        using var request = new CancellationTokenSource();
        previewRequest = request;
        try
        {
            await Task.Delay(150, request.Token);
            var bytes = await thumbnailCache.Get(path, seconds, request.Token);
            if (bytes is null)
            {
                if (previewRequest == request) PreviewStatus.Text = "Không có ảnh tại mốc này";
                return;
            }
            var image = await Task.Run(() => DecodeThumbnail(bytes), request.Token);
            if (previewRequest != request || request.IsCancellationRequested) return;
            PreviewFrame.Source = image;
            PreviewFrame.Visibility = Visibility.Visible;
            PreviewStatus.Visibility = Visibility.Collapsed;
        }
        catch (OperationCanceledException) { }
        catch (Win32Exception ex) when (ex.NativeErrorCode is 2 or 3)
        {
            ffmpegMissing = true;
            if (previewRequest == request) PreviewStatus.Text = "Cần FFmpeg để xem ảnh";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException or
            UnauthorizedAccessException or Win32Exception)
        {
            if (previewRequest == request) PreviewStatus.Text = "Không đọc được ảnh xem trước";
        }
        finally { if (previewRequest == request) previewRequest = null; }
    }

    private static BitmapImage DecodeThumbnail(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private void CloseThumbnail()
    {
        var pending = previewRequest;
        previewRequest = null;
        pending?.Cancel();
        previewBucket = null;
        TimelinePreview.IsOpen = false;
        PreviewFrame.Source = null;
    }

    private void ResetTimelineExtras()
    {
        CloseThumbnail();
    }

    private static void AddItem(MenuItem parent, string label, Action action)
    {
        var item = new MenuItem { Header = label };
        item.Click += (_, _) => action();
        parent.Items.Add(item);
    }

}


