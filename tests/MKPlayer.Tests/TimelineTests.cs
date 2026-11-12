using Xunit;

namespace MKPlayer.Tests;

public sealed class TimelineTests
{
    [Theory]
    [InlineData(360)]
    [InlineData(620)]
    [InlineData(1920)]
    public void MarkersAndPointerMappingUseTheSameTrack(double width)
    {
        foreach (var time in new[] { 0d, 600d, 3600d })
        {
            var offset = TimelineNavigation.MarkerOffset(time, 3600, width, 12);
            Assert.Equal(time, SeekState.FromPointer(offset - 6, width - 12, 3600), 8);
        }
    }

    [Fact]
    public void LoopRejectsInvalidOrReversedBoundaries()
    {
        Assert.True(TimelineNavigation.ValidLoop(0, 20, 20));
        Assert.False(TimelineNavigation.ValidLoop(20, 10, 30));
        Assert.False(TimelineNavigation.ValidLoop(10, 10, 30));
        Assert.False(TimelineNavigation.ValidLoop(null, 10, 30));
        Assert.False(TimelineNavigation.ValidLoop(0, 31, 30));
        Assert.False(TimelineNavigation.ValidLoop(0, double.PositiveInfinity, 30));
    }

    [Fact]
    public void BookmarksSurviveReopenAndDoNotChangeProgress()
    {
        using var folder = new Scratch();
        var mark = new Bookmark("bookmark-id", "media-id", 12.5, "Mở đầu", "日本語", DateTimeOffset.UtcNow);
        var progress = new Progress("test.mkv", 23, 30, -1, 100, 1, "media-id");
        using (var db = new History(folder.Path))
        {
            db.Save(progress);
            Assert.Throws<ArgumentOutOfRangeException>(() => db.SaveBookmark(mark with { Seconds = double.NaN }, 30));
            Assert.Throws<ArgumentOutOfRangeException>(() => db.SaveBookmark(mark with { Seconds = 31 }, 30));
            db.SaveBookmark(mark, 30);
        }
        using var reopened = new History(folder.Path);
        Assert.Equal(mark, Assert.Single(reopened.Bookmarks("media-id")));
        Assert.Empty(reopened.Bookmarks("different"));
        reopened.SaveBookmark(mark with { Title = "Sửa", Description = "Mô tả mới" }, 30);
        Assert.Equal("Mô tả mới", Assert.Single(reopened.Bookmarks("media-id")).Description);
        reopened.DeleteBookmark("different", mark.Id);
        Assert.Single(reopened.Bookmarks("media-id"));
        reopened.DeleteBookmark(mark.MediaId, mark.Id);
        Assert.Empty(reopened.Bookmarks("media-id"));
        Assert.Equal(progress, Assert.Single(reopened.List()));
    }

    [Fact]
    public async Task CacheCoalescesConcurrentRequestsAndEnforcesBudget()
    {
        using var folder = new Scratch();
        var path = Path.Combine(folder.Path, "test.mp4");
        File.WriteAllText(path, "input");
        var calls = 0;
        var cache = new ThumbnailCache((_, _, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult<byte[]?>(new byte[4]);
        });
        cache.SetLimit(5);
        await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => cache.Get(path, 10, CancellationToken.None)));
        Assert.Equal(1, calls);
        Assert.Equal(4, cache.Bytes);
        await cache.Get(path, 12, CancellationToken.None);
        Assert.Equal(4, cache.Bytes);
        await cache.Get(path, 10, CancellationToken.None);
        Assert.Equal(3, calls);
        File.AppendAllText(path, "changed");
        await cache.Get(path, 10, CancellationToken.None);
        Assert.Equal(4, calls);
        cache.SetLimit(0);
        Assert.Equal(0, cache.Bytes);
        await cache.Get(path, 10, CancellationToken.None);
        Assert.Equal(0, cache.Bytes);
    }

    [Fact]
    public async Task CancellationAndDrainRejectAnObsoletePreview()
    {
        using var folder = new Scratch();
        var path = Path.Combine(folder.Path, "test.mp4");
        File.WriteAllText(path, "input");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cache = new ThumbnailCache(async (_, _, token) =>
        {
            entered.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return [1];
        });
        using var source = new CancellationTokenSource();
        var request = cache.Get(path, 10, source.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        source.Cancel();
        await cache.DrainAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.Equal(0, cache.Bytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourceDeletionOrCacheClearDoesNotReinsertAnOldPreview(bool delete)
    {
        using var folder = new Scratch();
        var path = Path.Combine(folder.Path, "test.mp4");
        File.WriteAllText(path, "input");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cache = new ThumbnailCache(async (_, _, _) =>
        {
            entered.SetResult();
            await finish.Task;
            return [1];
        });
        var request = cache.Get(path, 10, CancellationToken.None);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (delete) File.Delete(path);
        else cache.Clear();
        finish.SetResult();
        var result = await request.WaitAsync(TimeSpan.FromSeconds(5));
        if (delete) Assert.Null(result);
        Assert.Equal(0, cache.Bytes);
    }


    [SkippableMediaTheory]
    [InlineData("Hai chương.mkv")]
    public async Task FfmpegPreviewDoesNotMoveOrPausePlayback(string file)
    {
        using var engine = new MpvEngine(0, false);
        engine.Command("loadfile", Fixture(file));
        Wait(engine, ev => ev.Id == 8);
        engine.Command("set", "pause", "no");
        Wait(engine, ev => ev.Id == 5);
        var before = engine.Number("time-pos");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var cache = new ThumbnailCache();
        var bytes = Assert.IsType<byte[]>(await cache.Get(Fixture(file), 20, deadline.Token));
        Assert.Equal(new byte[] { 137, 80, 78, 71 }, bytes[..4]);
        Assert.InRange(engine.Number("time-pos"), double.IsFinite(before) ? before : 0, 10);
        Assert.Equal("no", engine.Read("pause"));
    }

    [SkippableMediaTheory]
    [InlineData("Hai chương.mkv")]
    public void NativeAbLoopReturnsToAWithoutEndingTheFile(string file)
    {
        using var engine = new MpvEngine(0, false);
        engine.Command("loadfile", Fixture(file));
        Wait(engine, ev => ev.Id == 8);
        engine.Command("set", "ab-loop-a", "1");
        engine.Command("set", "ab-loop-b", "2");
        engine.Command("set", "pause", "no");
        var crossed = false;
        Wait(engine, ev =>
        {
            Assert.NotEqual(7, ev.Id);
            var current = engine.ObservedNumber("time-pos");
            crossed |= current > 1.65;
            return crossed && current is >= .85 and <= 1.35;
        });
    }

    private static string Fixture(string name) => Path.Combine(Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!, name);

    private static MediaEvent Wait(IMediaEngine engine, Func<MediaEvent, bool> condition)
    {
        var until = System.Diagnostics.Stopwatch.StartNew();
        while (until.Elapsed < TimeSpan.FromSeconds(8))
        {
            var ev = engine.Poll();
            Assert.True(ev.Error >= 0, $"Native error {ev.Error}");
            if (condition(ev)) return ev;
            if (ev.Id == 0) Thread.Sleep(10);
        }
        throw new TimeoutException("Timed out waiting for libmpv.");
    }

    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("mkplayer-wave4-").FullName;
        public void Dispose() => Directory.Delete(Path, true);
    }
}
