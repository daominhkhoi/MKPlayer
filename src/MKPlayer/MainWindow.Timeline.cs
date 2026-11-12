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
    private double? loopA, loopB;
    private bool loopEnabled;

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
        loopA = loopB = null;
        loopEnabled = false;
        TimelineMarkers.Children.Clear();
        TimelineMarkers.Visibility = Visibility.Collapsed;
    }

    private void RenderMarkers()
    {
        TimelineMarkers.Children.Clear();
        if (!SeekState.Valid(0, duration) || !ready)
        {
            TimelineMarkers.Visibility = Visibility.Collapsed;
            return;
        }
        // Only A–B loop points are marked; chapters and bookmarks were retired in 2.1.
        if (loopA is double a) AddMarker(a, "Điểm A", Brushes.MediumSpringGreen, 0, () => Queue(a));
        if (loopB is double b) AddMarker(b, "Điểm B", Brushes.MediumSpringGreen, 0, () => Queue(b));
        TimelineMarkers.Height = 10;
        TimelineMarkers.Visibility = TimelineMarkers.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AddMarker(double seconds, string name, Brush color, double lane, Action action)
    {
        var offset = TimelineNavigation.MarkerOffset(seconds, duration, Timeline.ActualWidth, 12);
        if (!double.IsFinite(offset)) return;
        var label = $"{name} · {SeekState.Format(seconds)}";
        var marker = new Button
        {
            Width = 10, Height = 10, Padding = new Thickness(0), Margin = new Thickness(0),
            Background = color, ToolTip = label
        };
        System.Windows.Automation.AutomationProperties.SetName(marker, label);
        marker.Click += (_, _) => action();
        Canvas.SetLeft(marker, offset - 5);
        Canvas.SetTop(marker, lane);
        TimelineMarkers.Children.Add(marker);
    }

    private static void AddItem(MenuItem parent, string label, Action action)
    {
        var item = new MenuItem { Header = label };
        item.Click += (_, _) => action();
        parent.Items.Add(item);
    }

    private static string PointLabel(double? point) => point is double seconds ? $" · {SeekState.Format(seconds)}" : "";

    private void SetLoopPoint(bool start)
    {
        if (!SeekState.Valid(position, duration)) { Status.Text = "Vị trí hiện tại chưa hợp lệ."; return; }
        var nextA = start ? position : loopA;
        var nextB = start ? loopB : position;
        if (nextA.HasValue && nextB.HasValue && !TimelineNavigation.ValidLoop(nextA, nextB, duration))
        { Status.Text = "Điểm A phải nằm trước điểm B."; return; }
        loopA = nextA;
        loopB = nextB;
        if (loopEnabled) ApplyLoop(true);
        RenderMarkers();
        Status.Text = start ? "Đã đặt điểm A." : "Đã đặt điểm B.";
    }

    private void ApplyLoop(bool enable)
    {
        if (enable && (!Timeline.IsEnabled || seek.Busy || !TimelineNavigation.ValidLoop(loopA, loopB, duration)))
        { Status.Text = "Cần hai mốc hợp lệ A < B và video hỗ trợ tua."; return; }
        Command("set", "ab-loop-b", "no");
        Command("set", "ab-loop-a", enable ? loopA!.Value.ToString("R", CultureInfo.InvariantCulture) : "no");
        if (enable) Command("set", "ab-loop-b", loopB!.Value.ToString("R", CultureInfo.InvariantCulture));
        loopEnabled = enable;
        if (enable && (position < loopA || position >= loopB)) Queue(loopA!.Value, exact: true);
        Status.Text = enable ? "Đang lặp đoạn A–B." : "Đã tắt lặp A–B.";
    }
}


