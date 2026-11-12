using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace MKPlayer.Tests;

public sealed class VideoQualityTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("Balanced", "no", "auto", "bilinear")]
    [InlineData("PowerSaving", "no", "no", "bilinear")]
    [InlineData("HighQuality", "yes", "auto", "ewa_lanczossharp")]
    public void BuiltInPresetsDisableExpensiveOptionsUnlessSelected(string preset, string deband, string dither, string scale)
    {
        var options = new VideoQuality(Enum.Parse<QualityPreset>(preset)).Options().ToDictionary(x => x.Name, x => x.Value);
        Assert.Equal(deband, options["deband"]);
        Assert.Equal(dither, options["dither-depth"]);
        Assert.Equal(scale, options["scale"]);
        Assert.Equal("no", options["interpolation"]);
        Assert.Equal("srgb", options["target-trc"]);
    }

    [Theory]
    [InlineData("pq", true)]
    [InlineData("hlg", true)]
    [InlineData("bt.1886", false)]
    [InlineData(null, false)]
    public void ClassifiesTransfer(string? transfer, bool expected) => Assert.Equal(expected, VideoQuality.Hdr(transfer));

    [SkippableMediaTheory]
    [InlineData("アニメ - Tập 02.mkv", "Phụ đề nhúng.mkv")]
    public void ReopensTwentySessionsAndRecordsConfirmedSeekLatency(string first, string second)
    {
        var root = Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!;
        var times = new List<double>();
        using var process = Process.GetCurrentProcess();
        var initial = process.PrivateMemorySize64;
        for (var i = 0; i < 20; i++)
        {
            var quality = new VideoQuality((QualityPreset)(i % 4), Deband: true, Sharpen: 20, Interpolate: true, QualityScaling: true);
            using var engine = new MpvEngine(0, i % 2 == 0, quality);
            engine.Command("loadfile", Path.Combine(root, i % 2 == 0 ? first : second));
            Wait(engine, 8);
            Assert.Equal(i % 2 == 0 ? "auto-safe" : "no", engine.Read("hwdec"));
            var timer = Stopwatch.StartNew();
            engine.Seek(10);
            Wait(engine, 21, 10);
            times.Add(timer.Elapsed.TotalMilliseconds);
            Assert.InRange(engine.Number("time-pos"), 9.8, 10.2);
            Assert.Equal("yes", engine.Read("pause"));
        }
        process.Refresh();
        times.Sort();
        output.WriteLine($"Headless libmpv: 20 sessions, seek median {times[10]:F1} ms, p95 {times[18]:F1} ms, test process private delta {(process.PrivateMemorySize64 - initial) / 1048576d:F1} MiB.");
    }

    private static void Wait(IMediaEngine engine, int id, double? position = null)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 10)
        {
            var result = engine.Poll();
            Assert.True(result.Error >= 0 && result.Id != 7, $"mpv event {result.Id}: {result.Error}");
            if (result.Id == id && (position is null || Math.Abs(engine.Number("time-pos") - position.Value) < .2)) return;
            if (result.Id == 0) Thread.Sleep(1);
        }
        Assert.Fail($"mpv did not report event {id} at {position}.");
    }
}
