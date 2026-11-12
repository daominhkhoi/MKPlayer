using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace MKPlayer.Tests;

public sealed class LibraryTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(100)]
    [InlineData(1000)]
    [InlineData(5000)]
    [InlineData(10000)]
    public void DatabaseFixtureBatchAndOfflineSearch(int count)
    {
        using var folder = new Scratch();
        using var db = new History(folder.Path);
        var watch = Stopwatch.StartNew();
        db.SaveCatalog(Enumerable.Range(0, count).Select(i =>
            new CatalogMedia($"id{i}", folder.Path, Path.Combine(folder.Path, $"動画 Tập {i:D5}.mkv"),
                i, 1, $"fingerprint{i}", i, true, 100)), CancellationToken.None);
        var insert = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        var result = db.Catalog();
        var query = LibraryCard.Query(result.Select(item => new LibraryCard(item, Path.GetFileNameWithoutExtension(item.Path),
            null, null, null, "", null, 0, null, .95, false)), $"Tập {count - 1:D5}", 0, 0, null, null, CancellationToken.None).ToArray();
        Assert.Equal(count, result.Count);
        Assert.Equal($"id{count - 1}", Assert.Single(query).Media.Id);
        output.WriteLine($"{count} rows: SQLite batch {insert:F1} ms; read + filter {watch.Elapsed.TotalMilliseconds:F1} ms");
    }

    [Fact]
    public void ProfilesIsolatePositionAndWatchedAndRelinkKeepsBookmarks()
    {
        using var folder = new Scratch();
        var old = Path.Combine(folder.Path, "Tập 1.mkv");
        var path = Path.Combine(folder.Path, "日本語 - 01.mkv");
        File.WriteAllText(old, "MK Player profile fixture");
        var file = new FileInfo(old);
        var fingerprint = MediaIdentity.Sample(file)!;
        var media = new CatalogMedia("stable", folder.Path, old, file.Length, file.LastWriteTimeUtc.Ticks, fingerprint, 1, true);
        var progress = new Progress(old, 10, 60, 0, file.Length, file.LastWriteTimeUtc.Ticks, media.Id, fingerprint);
        using var db = new History(folder.Path);
        db.SaveCatalog([media], CancellationToken.None);
        db.RecordOpened(progress, 60);
        Assert.Empty(db.List());
        Assert.Contains(media.Id, db.LastWatched().Keys);
        db.Save(progress, record: true);
        db.SaveBookmark(new("mark", media.Id, 8, "Đoạn 1", "", DateTimeOffset.UtcNow), 60);
        db.SaveProfile(new("second", "Người xem 2", "◆"));
        db.ProfileId = "second";
        Assert.Empty(db.List());
        Assert.Empty(db.LastWatched());
        db.Save(progress with { Position = 30, Mark = 1 }, manual: true, record: true);
        Assert.True(Assert.Single(db.List()).Watched(.95));
        db.ProfileId = History.DefaultProfile;
        Assert.False(Assert.Single(db.List()).Watched(.95));

        File.Move(old, path);
        var choices = LibraryIndexer.FindCandidates(media, folder.Path, CancellationToken.None);
        db.Relink(media with { Available = false }, Assert.Single(choices));
        Assert.Equal(path, Assert.Single(db.List()).Path);
        Assert.Equal(10, Assert.Single(db.List()).Position);
        db.ProfileId = "second";
        Assert.Equal(30, Assert.Single(db.List()).Position);
        Assert.Equal(path, Assert.Single(db.List()).Path);
        Assert.Single(db.Bookmarks(media.Id));
    }

    [Fact]
    public void MissingRootRetainsEntriesAndCanceledScanDoesNotDeleteRecords()
    {
        using var folder = new Scratch();
        using var db = new History(folder.Path);
        var disconnected = Path.Combine(folder.Path, "disconnected");
        var entry = new CatalogMedia("stable", disconnected, Path.Combine(disconnected, "Tập 3.mkv"), 30, 1, "hash", 1, true);
        db.SaveCatalog([entry], CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => LibraryIndexer.Scan(db, disconnected, cancellation.Token));
        Assert.True(Assert.Single(db.Catalog()).Available);
        var result = LibraryIndexer.Scan(db, disconnected, CancellationToken.None);
        Assert.Equal(1, result.Missing);
        Assert.False(Assert.Single(db.Catalog()).Available);
    }

    [SkippableMediaTheory]
    [InlineData("Hai chương.mkv")]
    public void RealProbeIsIncrementalAndSeasonFolderGroupsEpisodes(string fixture)
    {
        using var folder = new Scratch();
        var root = Path.Combine(folder.Path, "library");
        var season = Directory.CreateDirectory(Path.Combine(root, "日本語", "Season 2")).FullName;
        var path = Path.Combine(season, "Tập 03.mkv");
        File.Copy(Path.Combine(Environment.GetEnvironmentVariable("MK_TEST_MEDIA")!, fixture), path);
        using var db = new History(folder.Path);
        Assert.Equal(1, LibraryIndexer.Scan(db, root, CancellationToken.None).Updated);
        Assert.Equal(0, LibraryIndexer.Scan(db, root, CancellationToken.None).Updated);
        var media = Assert.Single(db.Catalog());
        Assert.Equal(160, media.Width);
        Assert.InRange(media.Duration, 29, 31);
        Assert.Equal("h264", media.Codec);
        var grouping = LibraryIndexer.Group(media, new Dictionary<string, EpisodeEdit>());
        Assert.Equal(("日本語", (int?)2, (int?)3, "Cao"), grouping);
        File.Delete(path);
        Assert.Equal(1, LibraryIndexer.Scan(db, root, CancellationToken.None).Missing);
        Assert.Equal(media.Id, Assert.Single(db.Catalog()).Id);
    }

    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("mkplayer-wave5-").FullName;
        public void Dispose() => Directory.Delete(Path, true);
    }
}

