using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MKPlayer;

public partial class MainWindow
{
    private DispatcherTimer? videoDiagnostics;
    private TimeSpan cpuBaseline;
    private long cpuSample;

    private void PlaybackDiagnostics()
    {
        if (videoDiagnostics is not null)
        {
            videoDiagnostics.Stop();
            videoDiagnostics = null;
            VideoStats.Visibility = Visibility.Collapsed;
            return;
        }
        cpuSample = 0;
        videoDiagnostics = new DispatcherTimer(DispatcherPriority.Background);
        videoDiagnostics.Interval = DiagnosticsInterval();
        videoDiagnostics.Tick += (_, _) => ReadVideoStats();
        videoDiagnostics.Start();
        VideoStats.Visibility = Visibility.Visible;
        ReadVideoStats();
    }

    private TimeSpan DiagnosticsInterval() => TimeSpan.FromSeconds(Math.Max(preferences.Video.LowPower ? 5 : 1,
        Math.Clamp(preferences.Video.DiagnosticsSeconds, 1, 30)));

    private void ReadVideoStats()
    {
        if (fullscreen && Controls.Visibility != Visibility.Visible) return;
        string Read(string name) => engine?.Read(name) is { Length: > 0 } value ? value : "—";
        using var process = Process.GetCurrentProcess();
        var cpu = process.TotalProcessorTime;
        var now = Stopwatch.GetTimestamp();
        var usage = cpuSample == 0 ? "—" :
            $"{(cpu - cpuBaseline).TotalSeconds / Stopwatch.GetElapsedTime(cpuSample, now).TotalSeconds / Environment.ProcessorCount:P1}";
        cpuSample = now;
        cpuBaseline = cpu;
        var actual = Read("hwdec-current");
        var transfer = Read("video-params/gamma");
        var hardware = actual is "no" or "—"
            ? (ready ? "Phần mềm / chưa xác nhận tăng tốc" : "Chưa mở video") : actual;
        VideoStats.Text =
            $"{Read("width")} × {Read("height")} · Video {Read("video-format")} · Âm thanh {Read("audio-codec-name")} · Bộ giải mã {Read("video-codec")} · VO {Read("current-vo")}\n" +
            $"Giải mã: {hardware} (yêu cầu {Read("hwdec")}) · FPS {Read("estimated-vf-fps")} · Màn hình {Read("display-fps")} Hz · Bỏ khung {Read("frame-drop-count")} / decoder {Read("decoder-frame-drop-count")}\n" +
            $"Nguồn {(VideoQuality.Hdr(transfer) ? "HDR" : "SDR / chưa rõ")} · {Read("video-params/colormatrix")} / {Read("video-params/primaries")} / {transfer} · Đích cấu hình sRGB SDR\n" +
            $"{SeekState.Format(position)} · Đệm đến {SeekState.Format(engine?.ObservedNumber("demuxer-cache-time") ?? double.NaN)} · CPU {usage} · RAM {process.WorkingSet64 / 1048576d:F1} MiB · Ambient {(double.IsFinite(lastAmbientMs) ? $"{lastAmbientMs:F0} ms/mẫu" : "tắt")} · {lastPlaybackError ?? "Không có lỗi phát"}";
    }

    private void EditVideoQuality()
    {
        var old = preferences.Video;
        var panel = new StackPanel { Margin = new Thickness(12) };
        ComboBox Choices(string label, string[] choices, int index)
        {
            panel.Children.Add(new TextBlock { Text = label });
            var field = new ComboBox { ItemsSource = choices, SelectedIndex = index };
            panel.Children.Add(field);
            return field;
        }
        CheckBox Flag(string label, bool enabled)
        {
            var field = new CheckBox { Content = label, IsChecked = enabled };
            panel.Children.Add(field);
            return field;
        }
        TextBox Number(string label, int value)
        {
            panel.Children.Add(new TextBlock { Text = label });
            var field = new TextBox { Text = value.ToString() };
            panel.Children.Add(field);
            return field;
        }
        var preset = Choices("Cấu hình", ["Cân bằng", "Tiết kiệm pin", "Chất lượng cao", "Tùy chỉnh"], (int)old.Preset);
        string[] aspects = ["-1", "16:9", "4:3", "21:9"];
        var aspect = Choices("Tỷ lệ hình ảnh", ["Tỷ lệ gốc", "16:9", "4:3", "21:9"], Math.Max(0, Array.IndexOf(aspects, old.Aspect)));
        var scaling = Flag("Tùy chỉnh · Nội suy tỷ lệ chất lượng cao", old.QualityScaling);
        var deband = Flag("Tùy chỉnh · Giảm dải màu", old.Deband);
        var dither = Flag("Tùy chỉnh · Dithering", old.Dither);
        var interpolate = Flag("Tùy chỉnh · Nội suy theo màn hình", old.Interpolate);
        var sharpen = Number("Tùy chỉnh · Làm nét (0–100, tùy bộ kết xuất)", old.Sharpen);
        var interval = Number("Chu kỳ chẩn đoán (1–30 giây)", old.DiagnosticsSeconds);
        var hardware = Flag("Cho phép libmpv tự chọn giải mã phần cứng", preferences.Hardware);
        panel.Children.Add(new TextBlock { Text = "Thiết lập kết xuất và giải mã áp dụng từ lần mở video tiếp theo.", TextWrapping = TextWrapping.Wrap });
        var save = new Button { Content = "Lưu", IsDefault = true };
        panel.Children.Add(save);
        var dialog = Dialog("Chất lượng hình ảnh", new ScrollViewer { Content = panel, MaxHeight = 470 });
        save.Click += (_, _) =>
        {
            if (!int.TryParse(sharpen.Text, out var strength) || strength is < 0 or > 100 ||
                !int.TryParse(interval.Text, out var seconds) || seconds is < 1 or > 30)
            {
                MessageBox.Show(dialog, "Kiểm tra giới hạn làm nét và chu kỳ chẩn đoán.");
                return;
            }
            var previousHardware = preferences.Hardware;
            preferences.Video = new((QualityPreset)preset.SelectedIndex, aspects[aspect.SelectedIndex], deband.IsChecked == true,
                strength, dither.IsChecked == true, interpolate.IsChecked == true, scaling.IsChecked == true, seconds);
            preferences.Hardware = hardware.IsChecked == true;
            try { PersistSettings(preferences); }
            catch (Exception ex)
            {
                preferences.Video = old;
                preferences.Hardware = previousHardware;
                Error("Không lưu được tùy chọn hình ảnh.", ex);
                return;
            }
            Tag = !preferences.ReduceMotion && !preferences.Video.LowPower && SystemParameters.ClientAreaAnimation;
            if (videoDiagnostics is not null) videoDiagnostics.Interval = DiagnosticsInterval();
            dialog.Close();
        };
        dialog.ShowDialog();
    }
}
