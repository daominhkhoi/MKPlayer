using Xunit;

namespace MKPlayer.Tests;

public sealed class RegressionTests
{
    [Theory]
    [InlineData(30)]
    [InlineData(300)]
    [InlineData(1440)]
    [InlineData(5400)]
    [InlineData(7200)]
    [InlineData(10800)]
    [InlineData(14400)]
    [InlineData(21600)]
    [InlineData(25380)]
    public void TimelineUsesSecondsWithoutOverflow(double duration)
    {
        var position = SeekState.FromPointer(625, 1000, duration);
        Assert.Equal(625, position / duration * 1000, 8);
        Assert.Equal(duration, SeekState.FromPointer(1001, 1000, duration));
        Assert.Equal(0, SeekState.FromPointer(-1, 1000, duration));
        Assert.False(SeekState.Valid(duration + 1, duration));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidDurationNeverQueuesZero(double duration)
    {
        var seek = new SeekState();
        seek.Queue(0, duration);
        Assert.False(seek.Busy);
        Assert.True(double.IsNaN(SeekState.FromPointer(0, 100, duration)));
    }

    [Fact]
    public void RequestsCoalesceAndDoNotReplaceInFlightTarget()
    {
        var seek = new SeekState();
        seek.Queue(3600, 10800);
        seek.Queue(7200, 10800);
        Assert.Equal(7200, seek.Begin());
        seek.Queue(10500, 10800);
        Assert.Null(seek.Begin());
        Assert.Equal(7200, seek.InFlight);
        seek.Bind(7);
        seek.OnEvent(new(20, 0, 0, 0));
        seek.OnEvent(new(21, 0, 0, 0));
        seek.OnEvent(new(5, 0, 0, 7));
        Assert.True(seek.CanConfirm);
        seek.Finish();
        Assert.Equal(10500, seek.Begin());
        Assert.False(seek.Restarted);
        seek.Reset();
        Assert.False(seek.Busy);
    }

    [Fact]
    public void StaleRepliesCannotConfirmOrFailTheCurrentSeek()
    {
        var seek = new SeekState();
        seek.Queue(30, 300);
        seek.Begin();
        seek.Bind(2);
        Assert.False(seek.OnEvent(new(5, -12, 0, 1)));
        seek.OnEvent(new(21, 0, 0, 0));
        seek.OnEvent(new(20, 0, 0, 0));
        seek.OnEvent(new(21, 0, 0, 0));
        seek.OnEvent(new(5, 0, 0, 1));
        Assert.False(seek.CanConfirm);
        Assert.True(seek.OnEvent(new(5, -12, 0, 2)));
        seek.Reset();
        Assert.False(seek.OnEvent(new(5, 0, 0, 2)));
        Assert.False(seek.CanConfirm);
        Assert.Null(seek.LastConfirmed);
    }

    [Fact]
    public void DragPreviewAndTimeoutRetainTheConfirmedPosition()
    {
        var seek = new SeekState();
        seek.Queue(120, 300);
        seek.Begin();
        seek.Bind(1);
        Assert.Equal(150, seek.Display(150, true, 80));
        Assert.Equal(120, seek.Display(150, false, 80));
        seek.Timeout();
        seek.Queue(190, 300);
        Assert.Null(seek.Requested);
        Assert.Equal(80, seek.Display(150, false, 80));
        seek.OnEvent(new(5, 0, 0, 1));
        seek.OnEvent(new(20, 0, 0, 0));
        seek.OnEvent(new(21, 0, 0, 0));
        Assert.True(seek.CanConfirm);
        seek.Confirm(119);
        Assert.Equal(119, seek.LastConfirmed);
        Assert.False(seek.Busy);
    }

    [Fact]
    public void EarlyEofDoesNotCountAsCompletion()
    {
        Assert.False(SeekState.IsExpectedEnd(2818.75, 5350.4));
        Assert.False(SeekState.IsExpectedEnd(double.NaN, 5350.4));
        Assert.True(SeekState.IsExpectedEnd(7.5, 8));
        Assert.True(SeekState.IsExpectedEnd(5349, 5350.4));
    }

    [Theory]
    [InlineData(3600, 2824.363, false, true)]
    [InlineData(4800, 2824.363, false, true)]
    [InlineData(3600, 0, false, true)]
    [InlineData(0, 0, false, false)]
    [InlineData(3600, 3599.9, false, false)]
    [InlineData(3600, 3608, false, false)]
    [InlineData(3600, 3590, true, false)]
    [InlineData(3600, double.NaN, false, false)]
    public void DetectsExactSeekLandingBeforeTarget(double target, double actual, bool keyframes, bool failed)
    {
        Assert.Equal(failed, SeekState.FellShort(target, actual, keyframes));
    }

    [Theory]
    [InlineData(null, double.NaN, 3599, 3600, true)]      // natural end
    [InlineData(null, double.NaN, 1800, 3600, false)]     // ended early
    [InlineData(3599.0, 3599.5, 100, 3600, true)]         // clicked near the end, file reached it
    [InlineData(3599.0, 1800, 100, 3600, false)]          // clicked near the end, file truncated
    [InlineData(3599.0, double.NaN, 100, 3600, false)]
    [InlineData(29.023, 29.833, 10, 30.023, true)]        // short clip: last-second click
    public void EndOfFileCompletesOnlyWhenTheFileReallyReachedTheEnd(double? target, double observed, double position, double duration, bool completed)
    {
        Assert.Equal(completed, SeekState.CompletesAt(target, observed, position, duration));
    }

    [Fact]
    public void LongTimeFormattingUsesTotalHours()
    {
        Assert.Equal("29:05:03", SeekState.Format(29 * 3600 + 5 * 60 + 3));
        Assert.Equal("–:–:–", SeekState.Format(double.NaN));
    }

    [Fact]
    public void DiscoversAndNaturallySortsUnicodeEpisodes()
    {
        using var folder = new ScratchFolder();
        foreach (var number in Enumerable.Range(1, 12).Reverse())
            File.WriteAllText(Path.Combine(folder.Path, $"アニメ - Tập {number}.mkv"), "");
        File.WriteAllText(Path.Combine(folder.Path, "Tập 2.srt"), "");
        Assert.Equal(Enumerable.Range(1, 12).Select(n => $"アニメ - Tập {n}.mkv"), MediaFiles.Discover(folder.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void SqlitePersistsProgressAndManualStatusAcrossConnections()
    {
        using var folder = new ScratchFolder();
        var path = Path.Combine(folder.Path, "Tập 1 – あ'い.mkv");
        File.WriteAllText(path, "content");
        var file = new FileInfo(path);
        var saved = new Progress(path, 7200.5, 10800, -1, file.Length, file.LastWriteTimeUtc.Ticks);
        using (var database = new History(folder.Path)) database.Save(saved);
        using var reopened = new History(folder.Path);
        var read = Assert.Single(reopened.List());
        Assert.Equal(saved, read);
        Assert.True(read.Matches(file));
        Assert.False((read with { Position = 10800 }).Watched(.95));
        reopened.Save(saved with { Mark = 1 }, manual: true);
        Assert.True(Assert.Single(reopened.List()).Watched(.95));
    }

    [Fact]
    public void StartupZeroCannotReplaceSavedProgress()
    {
        Assert.False(SeekState.CanPersist(0, 10800, 7200, true, false));
        Assert.False(SeekState.CanPersist(0, 10800, 7200, false, false));
        Assert.False(SeekState.CanPersist(15, 10800, 7200, true, false));
        Assert.True(SeekState.CanPersist(7200, 10800, 7200, false, false));
        Assert.True(SeekState.CanPersist(0, 10800, 7200, false, true));
    }

    [Theory]
    [InlineData("Episode 01.mkv", 1, 1)]
    [InlineData("EP01.mp4", 1, 1)]
    [InlineData("E01.mkv", 1, 1)]
    [InlineData("S01E02.mkv", 1, 2)]
    [InlineData("Season 1 Episode 3.mkv", 1, 3)]
    [InlineData("Tập 01.mkv", 1, 1)]
    [InlineData("Tap 02.mp4", 1, 2)]
    [InlineData("[Group] Anime Name - 03 [1080p].mkv", 1, 3)]
    [InlineData("Anime.Name.S02E04.1080p.mkv", 2, 4)]
    public void ParsesEpisodeMetadata(string path, int season, int episode)
    {
        var parsed = Assert.IsType<MediaFiles.EpisodeNumber>(MediaFiles.Parse(path));
        Assert.Equal(season, parsed.Season);
        Assert.Equal(episode, parsed.Number);
    }

    private sealed class ScratchFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("mkplayer-test-").FullName;
        public void Dispose() => Directory.Delete(Path, true);
    }
}




