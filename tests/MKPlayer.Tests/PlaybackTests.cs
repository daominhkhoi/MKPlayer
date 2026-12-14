using System.Diagnostics;
using Xunit;

namespace MKPlayer.Tests;

public sealed class PlaybackTests
{
    [SkippableMediaTheory]
    [InlineData("Phụ đề nhúng.mkv")]
    public void SubtitlesStayDisabledAndAudioPresetsApplyRealFilters(string name)
    {
        var folder = Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!;
        using var engine = new MpvEngine(0, false);
        new TrackPreferences("ja").Apply(engine);
        for (var i = 0; i < 3; i++) WaitFor(engine, 5);
        engine.Command("loadfile", Path.Combine(folder, name));
        WaitFor(engine, 8);
        Assert.Equal("no", engine.Read("sid"));
        Assert.Equal("ja", engine.Read("alang"));
        Assert.Equal("2", engine.Read("aid"));
        engine.Command("set", "pause", "no");
        WaitFor(engine, 5);
        foreach (var mode in AudioPresets.All)
        {
            AudioPresets.Apply(engine, mode.Id);
            var reply = WaitFor(engine, 5);
            Assert.True(reply.Error >= 0, $"{mode.Id}: {reply.Error}");
            var af = engine.Read("af") ?? "";
            if (mode.Id == AudioPresets.Default) Assert.Equal("", af);
            else Assert.Contains("lavfi", af);
        }
        // Back to Default must leave no stale filters behind.
        AudioPresets.Apply(engine, AudioPresets.Default);
        WaitFor(engine, 5);
        Assert.Equal("", engine.Read("af") ?? "");
        Assert.Equal("no", engine.Read("sid"));
    }


    [SkippableMediaTheory]
    [InlineData("Phim dài 3 giờ.mp4")]
    [InlineData("アニメ - Tập 02.mkv")]
    public void EngineLoadsAndSeeksWhilePaused(string name)
    {
        var path = Path.Combine(Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!, name);
        Assert.True(File.Exists(path), $"Missing fixture: {path}");
        using var engine = new MpvEngine(0, false);
        engine.Command("loadfile", path);
        WaitFor(engine, 8);
        Assert.Equal("yes", engine.Read("pause"));
        var duration = engine.Number("duration");
        Assert.InRange(duration, name.EndsWith(".mp4") ? 10799 : 29, name.EndsWith(".mp4") ? 10801 : 31);
        var targets = duration > 1000 ? new[] { 3600d, 7200d, 10790d, 10d } : [5d, 20d];
        foreach (var target in targets)
        {
            engine.Seek(target);
            WaitFor(engine, 20);
            WaitFor(engine, 21);
            Assert.InRange(engine.Number("time-pos"), target - .6, target + .6);
            Assert.Equal("yes", engine.Read("pause"));
        }
    }


    [SkippableMediaTheory]
    [InlineData("アニメ - Tập 02.mkv")]
    public void PlaybackResumesAfterSeekAndReportsNaturalEof(string name)
    {
        using var engine = new MpvEngine(0, false);
        engine.Command("loadfile", Path.Combine(Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!, name));
        WaitFor(engine, 8);
        engine.Seek(29);
        WaitFor(engine, 20);
        WaitFor(engine, 21);
        engine.Command("set", "pause", "no");
        var ended = WaitFor(engine, 7);
        Assert.Equal(0, ended.Reason);
    }

    [SkippableMediaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ControllerConfirmsARealSeekFromAsyncPosition(bool keyframes)
    {
        using var engine = new MpvEngine(0, false);
        engine.Command("loadfile", Path.Combine(Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!, "Phim dài 3 giờ.mp4"));
        WaitFor(engine, 8);
        var seek = new SeekState();
        seek.Queue(3604, engine.Number("duration"));
        seek.Bind(engine.Seek(seek.Begin()!.Value, keyframes));
        var deadline = Stopwatch.StartNew();
        while (!seek.CanConfirm && deadline.Elapsed < TimeSpan.FromSeconds(10))
        {
            var ev = engine.Poll();
            Assert.False(seek.OnEvent(ev), $"Native error {ev.Error}");
            if (ev.Id == 0) Thread.Sleep(5);
        }
        Assert.True(seek.CanConfirm);
        engine.RequestSeekPosition();
        var sample = WaitFor(engine, 3);
        Assert.Equal(MpvEngine.SeekPositionRequest, sample.Request);
        var position = Assert.IsType<double>(sample.Position);
        Assert.InRange(position, keyframes ? 3590 : 3603.5, keyframes ? 3620 : 3604.5);
        seek.Confirm(position);
        Assert.Equal(position, seek.LastConfirmed);
        Assert.Equal("yes", engine.Read("pause"));
        Assert.Equal(true, engine.ObservedFlag("seekable"));
    }

    [SkippableMediaTheory]
    [InlineData("Tệp hỏng.mp4")]
    public void CorruptMediaReportsNativeFailure(string name)
    {
        using var engine = new MpvEngine(0, false);
        var path = Path.Combine(Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!, name);
        Assert.True(File.Exists(path));
        engine.Command("loadfile", path);
        var ended = WaitFor(engine, 7, allowExpectedError: true);
        Assert.Equal(4, ended.Reason);
        Assert.True(ended.Error < 0);
    }

    [SkippableMediaTheory]
    [InlineData("アニメ - Tập 02.mkv")]
    public void SwitchingMediaDisposesThePreviousSeekAndStartsWithItsOwnDuration(string name)
    {
        var folder = Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!;
        var gate = new EndOfFileGate();
        using (var previous = new MpvEngine(0, false))
        {
            previous.Command("loadfile", Path.Combine(folder, "Phim dài 3 giờ.mp4"));
            WaitFor(previous, 8);
            previous.Seek(7200);
            Assert.True(gate.Accept(previous));
            Assert.False(gate.Accept(previous));
        }

        using var next = new MpvEngine(0, false);
        gate.Reset();
        Assert.True(gate.Accept(next));
        Assert.True(double.IsNaN(next.ObservedNumber("time-pos")));
        next.Command("loadfile", Path.Combine(folder, name));
        WaitFor(next, 8);
        Assert.InRange(next.Number("duration"), 29, 31);
        Assert.InRange(next.Number("time-pos"), 0, 1);
        next.Command("set", "pause", "no");
        WaitFor(next, 5);
        Assert.Equal("no", next.Read("pause"));
    }

    [SkippableMediaTheory]
    [InlineData("Hai chương.mkv")]
    public void IntroAndOutroSkipsUseTheSamePausedDecoder(string name)
    {
        var folder = Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!;
        using var engine = new MpvEngine(0, false);
        engine.Command("loadfile", Path.Combine(folder, name));
        WaitFor(engine, 8);

        var duration = engine.Number("duration");
        var controller = new IntroOutroService();
        var rules = new SkipRules(duration, new(0, 2), new(3, duration));
        foreach (var from in new[] { 0d, 3d })
        {
            var active = controller.Active(rules, from, duration);
            Assert.NotNull(active);
            controller.Attempt(active.Value.End);
            engine.Seek(active.Value.End);
            WaitFor(engine, 5);
            WaitFor(engine, 21);
            Assert.Equal("yes", engine.Read("pause"));
            Assert.InRange(engine.Number("time-pos"), active.Value.End - .2, active.Value.End + .2);
            Assert.NotEqual(7, engine.Poll().Id);
        }
    }

    [SkippableMediaTheory]
    [InlineData("Phim dài 3 giờ.mp4")]
    public void AmbientSamplesRealFramesWithoutMovingPlayback(string name)
    {
        using var engine = new MpvEngine(0, false);
        engine.Command("loadfile", Path.Combine(Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!, name));
        WaitFor(engine, 8);
        engine.Seek(600);
        WaitFor(engine, 5);
        WaitFor(engine, 21);
        var before = engine.Number("time-pos");
        var frame = engine.SampleFrame(48, 27);
        Assert.NotNull(frame);
        Assert.Equal(48 * 27 * 4, frame!.Pixels.Length);
        Assert.All(Enumerable.Range(0, 48 * 27), i => Assert.Equal(255, frame.Pixels[i * 4 + 3]));
        Assert.Equal(before, engine.Number("time-pos"), 2);
        Assert.Equal("yes", engine.Read("pause"));
        engine.Dispose();
        Assert.Null(engine.SampleFrame(48, 27));
    }


    [OptionalUserMediaTheory]
    [InlineData("MK_USER_TEST_MEDIA")]
    public void UserSampleOpensAndSeeksWithoutEnding(string variable)
    {
        var path = Environment.GetEnvironmentVariable(variable);
        Assert.False(string.IsNullOrEmpty(path));
        using var engine = new MpvEngine(0, false);
        engine.Command("loadfile", path);
        WaitFor(engine, 8);
        var duration = engine.Number("duration");
        Assert.True(duration > 12);
        engine.Seek(10);
        WaitFor(engine, 5);
        WaitFor(engine, 21);
        Assert.InRange(engine.Number("time-pos"), 9.8, 10.2);
        Assert.Equal("yes", engine.Read("pause"));
    }

    [SkippableMediaTheory]
    [InlineData("アニメ - Tập 02.mkv")]
    public void TruncatedMediaCannotConfirmAnUnavailableSeek(string name)
    {
        var source = Path.Combine(Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!, name);
        var path = Path.Combine(Path.GetTempPath(), $"mk-truncated-{Guid.NewGuid():N}.mkv");
        try
        {
            var bytes = File.ReadAllBytes(source);
            File.WriteAllBytes(path, bytes[..(bytes.Length / 2)]);
            using var engine = new MpvEngine(0, false);
            engine.Command("loadfile", path);
            WaitFor(engine, 8);
            var duration = engine.Number("duration");
            Assert.True(duration > 25);
            var target = duration - 1;
            engine.Seek(target);
            var deadline = Stopwatch.StartNew();
            while (deadline.Elapsed < TimeSpan.FromSeconds(15))
            {
                var ev = engine.Poll();
                if (ev.Id == 7)
                {
                    Assert.False(SeekState.IsExpectedEnd(engine.Number("time-pos"), duration));
                    Assert.False(SeekState.CompletesAt(target, engine.ObservedNumber("time-pos"), 0, duration));
                    return;
                }
                if (ev.Id == 21 && SeekState.FellShort(target, engine.Number("time-pos"), false)) return;
                if (ev.Id == 0) Thread.Sleep(10);
            }
            Assert.Fail("Unavailable seek was not detected.");
        }
        finally { File.Delete(path); }
    }

    [SkippableMediaTheory]
    [InlineData("アニメ - Tập 02.mkv")]
    public void SeekingIntoTheLastSecondsOfHealthyMediaCompletesIt(string name)
    {
        using var engine = new MpvEngine(0, false);
        engine.Command("loadfile", Path.Combine(Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!, name));
        WaitFor(engine, 8);
        var duration = engine.Number("duration");
        var target = duration - 1;
        engine.Command("set", "pause", "no");
        engine.Seek(target);
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(15))
        {
            var ev = engine.Poll();
            if (ev.Id == 7)
            {
                Assert.True(SeekState.CompletesAt(target, engine.ObservedNumber("time-pos"), 0, duration));
                return;
            }
            if (ev.Id == 0) Thread.Sleep(10);
        }
        Assert.Fail("Healthy media did not reach its end.");
    }

    private static MediaEvent WaitFor(IMediaEngine engine, int id, bool allowExpectedError = false)
    {
        var timeout = Stopwatch.StartNew();
        while (timeout.Elapsed < TimeSpan.FromSeconds(15))
        {
            var ev = engine.Poll();
            if (allowExpectedError && ev.Id == id) return ev;
            Assert.True(ev.Error >= 0, $"mpv event {ev.Id}: {ev.Error}");
            if (ev.Id == id) return ev;
            if (ev.Id == 0) Thread.Sleep(10);
        }
        Assert.Fail($"Timeout waiting for mpv event {id}.");
        return default;
    }
}

internal sealed class SkippableMediaTheoryAttribute : TheoryAttribute
{
    public SkippableMediaTheoryAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MK_TEST_MEDIA")))
            Skip = "Set MK_TEST_MEDIA and place libmpv-2.dll in the test output directory.";
    }
}




internal sealed class OptionalUserMediaTheoryAttribute : TheoryAttribute
{
    public OptionalUserMediaTheoryAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MK_USER_TEST_MEDIA")))
            Skip = "Set MK_USER_TEST_MEDIA to an explicitly approved local sample.";
    }
}
