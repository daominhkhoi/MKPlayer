using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using Xunit;

namespace MKPlayer.Tests;

public sealed class FolderWatcherTests
{
    [Theory]
    [InlineData(@"C:\v\Tập 01.mkv", false, true)]
    [InlineData(@"C:\v\Tập 01.mkv.crdownload", false, false)]
    [InlineData(@"C:\v\ghi chú.txt", true, false)]
    [InlineData(@"C:\v\Season 2", true, true)]
    [InlineData(@"C:\v\Season 2", false, false)]
    [InlineData(null, false, true)]
    public void OnlyVideosAndFoldersTriggerUpdates(string? path, bool recursive, bool relevant)
    {
        Assert.Equal(relevant, FolderWatcher.Relevant(path, recursive));
    }

    [Fact]
    public void ReportsANewDownloadOnceAfterItSettles()
    {
        var root = Directory.CreateTempSubdirectory("mk-watch-").FullName;
        var sub = Directory.CreateDirectory(Path.Combine(root, "Season 1")).FullName;
        try
        {
            using var watcher = new FolderWatcher(recursive: true, TimeSpan.FromMilliseconds(300));
            var reports = new List<string[]>();
            watcher.Changed += reports.Add;
            watcher.Watch([root]);
            // Simulate a browser download: write a partial file, then rename it to the video name.
            var partial = Path.Combine(sub, "Tập 01.mkv.crdownload");
            File.WriteAllBytes(partial, new byte[4096]);
            File.Move(partial, Path.Combine(sub, "Tập 01.mkv"));
            Pump(() => reports.Count > 0, TimeSpan.FromSeconds(5));
            Pump(() => false, TimeSpan.FromMilliseconds(600));
            var report = Assert.Single(reports);
            Assert.Equal(root, Assert.Single(report), ignoreCase: true);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void RecentlyAddedListsNewUnstartedFilesFromSavedFoldersNewestFirst()
    {
        CatalogMedia Media(string path, string root, long added, bool available = true) =>
            new(path, root, path, 1, 1, null, added, available);
        var catalog = new[]
        {
            Media(@"D:\Phim\old.mkv", @"D:\Phim", 1),
            Media(@"D:\Phim\new.mkv", @"D:\Phim", 3),
            Media(@"D:\Phim\started.mkv", @"D:\Phim", 4),
            Media(@"D:\Phim\gone.mkv", @"D:\Phim", 5, available: false),
            Media(@"E:\Khác\other.mkv", @"E:\Khác", 6),
        };
        var history = new Dictionary<string, Progress>(StringComparer.OrdinalIgnoreCase)
        {
            [@"D:\Phim\started.mkv"] = new(@"D:\Phim\started.mkv", 30, 100, 0, 1, 1),
            [@"D:\Phim\old.mkv"] = new(@"D:\Phim\old.mkv", 0, 100, 0, 1, 1),
        };
        Assert.Equal([@"D:\Phim\new.mkv", @"D:\Phim\old.mkv"],
            HomeView.RecentlyAdded(catalog, history, [@"d:\phim"]).Select(c => c.Path));
    }

    private static void Pump(Func<bool> done, TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.Elapsed < timeout)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(20);
        }
    }
}
