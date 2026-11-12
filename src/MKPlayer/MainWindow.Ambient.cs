using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace MKPlayer;

/// <summary>
/// Ambient video background. The native libmpv HWND cannot be overlaid by WPF (airspace), so the effect is painted
/// in the WPF layer *behind* the video host: the host is shrunk to the exact video aspect inside the surface and the
/// remaining area shows a blurred, saturated, vignetted extension of real frames sampled via screenshot-raw.
/// Sampling is low-resolution, throttled, off the UI thread and stops completely when disabled.
/// </summary>
public partial class MainWindow
{
    private CancellationTokenSource? ambientLoop;
    private double videoAspect = double.NaN;
    private double lastAmbientMs = double.NaN;
    private int ambientSamples;
    private bool layoutHooked;
    private const int AmbientWidth = 48, AmbientHeight = 27;

    private bool AmbientActive => preferences.Ambient.Enabled && engine is not null && !miniMode;

    private void StartAmbient()
    {
        StopAmbient();
        videoAspect = double.NaN;
        if (!layoutHooked)
        {
            // Bars appear/disappear (fullscreen auto-hide, focus, sidebar): re-fit whenever the player's layout settles.
            layoutHooked = true;
            PlayerPage.LayoutUpdated += (_, _) => { if (host is not null) LayoutVideo(); };
        }
        ambientSamples = 0;
        ApplyAmbientLook();
        if (!AmbientActive) return;
        var loop = new CancellationTokenSource();
        ambientLoop = loop;
        _ = RunAmbient(loop.Token);
    }

    private void StopAmbient()
    {
        ambientLoop?.Cancel();
        ambientLoop = null;
        AmbientFront.Source = AmbientBack.Source = null;
        Ambient.Visibility = Visibility.Collapsed;
        LayoutVideo();
    }

    /// <summary>Re-reads ambient settings (called from Settings and focus/fullscreen transitions).</summary>
    internal void RefreshAmbient()
    {
        if (engine is null) { ApplyAmbientLook(); return; }
        if (preferences.Ambient.Enabled && ambientLoop is null) StartAmbient();
        else if (!preferences.Ambient.Enabled) StopAmbient();
        else { ambientSamples = 0; ApplyAmbientLook(); }
    }

    private void ApplyAmbientLook()
    {
        if (Ambient is null) return;
        var a = preferences.Ambient;
        Ambient.Visibility = AmbientActive && AmbientFront.Source is not null ? Visibility.Visible : Visibility.Collapsed;
        // Focus Mode dims the surroundings; the video itself is never altered.
        Ambient.Opacity = Math.Clamp(a.Strength, 0, 1) * (focusMode ? .55 : 1);
        var radius = Math.Clamp(a.Blur, 0, 120);
        foreach (var image in new[] { AmbientFront, AmbientBack })
        {
            if (radius < 1) image.Effect = null;
            else if (image.Effect is BlurEffect blur) blur.Radius = radius;
            else image.Effect = new BlurEffect { Radius = radius, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
        }
        AmbientVignette.Opacity = focusMode ? 1 : .8;
        LayoutVideo();
    }

    private async Task RunAmbient(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var a = preferences.Ambient;
                var lowPower = a.PowerSaving || preferences.Video.LowPower;
                var interval = TimeSpan.FromMilliseconds(ambientSamples < 2 ? 400 : lowPower ? 3000 : 1000);
                await Task.Delay(interval, token);
                if (!ready || engine is not { } player || !PlayerPage.IsVisible || WindowState == WindowState.Minimized) continue;
                if (!a.Dynamic && ambientSamples >= 3) continue;               // Static mode: a few early frames, then frozen.
                if (paused && ambientSamples >= 2 && !seek.Busy) continue;     // Paused: frame does not change.
                var watch = Stopwatch.StartNew();
                var frame = await Task.Run(() => player.SampleFrame(AmbientWidth, AmbientHeight), token);
                lastAmbientMs = watch.Elapsed.TotalMilliseconds;
                if (token.IsCancellationRequested || frame is null || engine != player) continue;
                ambientSamples++;
                ShowAmbientFrame(ToBitmap(frame, a.Saturation), a.SmoothnessMs);
                if (double.IsNaN(videoAspect)) LayoutVideo();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Error("Nền ambient đã tạm tắt do lỗi lấy khung hình.", ex); }
    }

    internal static BitmapSource ToBitmap(AmbientFrame frame, double saturation)
    {
        var pixels = (byte[])frame.Pixels.Clone();
        var s = Math.Clamp(saturation, 0, 2);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var gray = 0.114 * pixels[i] + 0.587 * pixels[i + 1] + 0.299 * pixels[i + 2];
            for (var c = 0; c < 3; c++) pixels[i + c] = (byte)Math.Clamp(gray + (pixels[i + c] - gray) * s, 0, 255);
        }
        var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, pixels, frame.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private void ShowAmbientFrame(BitmapSource image, int smoothness)
    {
        AmbientBack.Source = AmbientFront.Source ?? image;
        AmbientFront.Source = image;
        if (Ambient.Visibility != Visibility.Visible) ApplyAmbientLook();
        if (smoothness > 0 && Tag is true)
            AmbientFront.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Math.Clamp(smoothness, 50, 3000))));
        else AmbientFront.BeginAnimation(OpacityProperty, null);
    }

    /// <summary>Sizes the video host to the real aspect ratio so the ambient glow surrounds it without hard black bars.</summary>
    private void LayoutVideo()
    {
        if (host is null || Surface is null) return;
        // Use the slot the DockPanel gives the surface, not Surface.ActualHeight: an explicitly sized child HWND
        // inflates ActualHeight, and native windows are not clipped by WPF, so the video would overlap the controls.
        var slot = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(Surface).Size;
        if (!AmbientActive || slot.Width < 50 || slot.Height < 50)
        {
            if (!double.IsNaN(host.Width)) host.Width = host.Height = double.NaN;
            host.HorizontalAlignment = HorizontalAlignment.Stretch;
            host.VerticalAlignment = VerticalAlignment.Stretch;
            return;
        }
        if (!double.IsFinite(videoAspect))
        {
            var w = engine?.Number("dwidth") ?? double.NaN;
            var h = engine?.Number("dheight") ?? double.NaN;
            if (double.IsFinite(w) && double.IsFinite(h) && w > 0 && h > 0) videoAspect = w / h;
            if (!double.IsFinite(videoAspect)) return;
        }
        var spread = Math.Clamp(preferences.Ambient.Spread, 0, .25) * Math.Min(slot.Width, slot.Height) * (fullscreen ? .5 : 1);
        var availableW = Math.Max(1, slot.Width - 2 * spread);
        var availableH = Math.Max(1, slot.Height - 2 * spread);
        var (fitW, fitH) = availableW / availableH > videoAspect ? (availableH * videoAspect, availableH) : (availableW, availableW / videoAspect);
        host.HorizontalAlignment = HorizontalAlignment.Center;
        host.VerticalAlignment = VerticalAlignment.Center;
        if (host.Width != Math.Floor(fitW)) host.Width = Math.Floor(fitW);
        if (host.Height != Math.Floor(fitH)) host.Height = Math.Floor(fitH);
    }
}
