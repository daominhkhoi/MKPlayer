using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;

namespace MKPlayer.Tests;

public sealed class EpisodePersistenceTests
{
    [Fact]
    public void EpisodeThreeGroupsRelatedUnicodeFilesAcrossSeasons()
    {
        var files = new[] { "[A] 日本語 - 03 [1080p].mkv", "[B] 日本語 - 10.mkv", "日本語.S02E01.mkv", "Phim khác.mp4", "日本語 - 02.mkv" };
        var edits = new Dictionary<string, EpisodeEdit>();
        Assert.Equal(new[] { files[4], files[0], files[1], files[2] }, MediaFiles.Related(files[0], files, edits));
        Assert.Empty(MediaFiles.Related(files[3], files, edits));
        Assert.Empty(MediaFiles.Related("Episode 03.mkv", ["Episode 03.mkv", "EP03.mp4", "EP04.mp4"], edits));
        Assert.Null(MediaFiles.Parse("Tên phim 2024.mkv"));
        Assert.Equal(new MediaFiles.EpisodeNumber("Jyuken Sentai Gekiranger", 1, 3),
            MediaFiles.Parse("[Unmei] Jyuken Sentai Gekiranger (3).mkv"));
        Assert.Null(MediaFiles.Parse("Phim (2024).mkv"));
        Assert.Equal(6, MediaFiles.Parse("[Group] Tập 06.mkv")?.Number);
        Assert.Equal(2, MediaFiles.Parse("Season 2 Episode 04.mkv")?.Season);
    }

    [Fact]
    public void OrderAndNavigationUseManualMetadataAndSkipMissing()
    {
        var edits = new Dictionary<string, EpisodeEdit>
        {
            ["special.mkv"] = new(new("", 1, 3), 0, "Ngoại truyện")
        };
        var files = MediaFiles.Related("Episode 02.mkv", ["Episode 10.mkv", "Episode 02.mkv", "special.mkv", "Episode 01.mkv"], edits);
        Assert.Equal(new[] { "special.mkv", "Episode 01.mkv", "Episode 02.mkv", "Episode 10.mkv" }, files);
        Assert.Equal("special.mkv", MediaFiles.Neighbor("Episode 02.mkv", files, -1, p => p != "Episode 01.mkv"));
        Assert.Equal("Episode 10.mkv", MediaFiles.Neighbor("Episode 02.mkv", files, 1, _ => true));
        Assert.Null(MediaFiles.Neighbor("Episode 10.mkv", files, 1, _ => true));
    }

    [Fact]
    public void MigrationPreservesLegacyPayloadAndCommitsNewSettingsAndEpisodes()
    {
        using var folder = new Scratch();
        var old = new Progress(@"C:\日本語\Tập '03'.mkv", 66, 100, -1, 1000, 12);
        var payload = JsonSerializer.Serialize(old).Replace("'", "''");
        Seed(folder.Path, $"CREATE TABLE progress(path TEXT PRIMARY KEY,payload TEXT NOT NULL,updated INTEGER NOT NULL); INSERT INTO progress VALUES ('OLD','{payload}',10); PRAGMA user_version=1;");
        using (var upgraded = new History(folder.Path))
        {
            Assert.Equal(old, Assert.Single(upgraded.List()));
            upgraded.SaveSettings(new() { AutoResume = true, Completion = .9 });
            upgraded.RememberEpisodes([old.Path]);
            upgraded.SaveEpisode(old.Path, new(new("日本語", 2, 3), 1, "Tập Ba"));
            upgraded.RememberEpisodes([old.Path]);
        }
        using var reopened = new History(folder.Path);
        Assert.Equal(old, Assert.Single(reopened.List()));
        Assert.True(reopened.ReadSettings()!.AutoResume);
        Assert.Equal("Tập Ba", reopened.EpisodeEdits()[old.Path].Title);
    }

    [Fact]
    public void WaveFourMigrationFromVersionTwoPreservesMediaAndSettings()
    {
        using var folder = new Scratch();
        var progress = new Progress("Tập cũ.mkv", 20, 30, 0, 100, 1, "old-id");
        using (var seed = new History(folder.Path))
        {
            seed.Save(progress);
            seed.SaveSettings(new() { AutoResume = true });
        }
        Seed(folder.Path, "INSERT INTO media_progress SELECT media_id,path,payload,updated FROM profile_progress; DROP TABLE bookmarks; DROP TABLE profile_progress; DROP TABLE profile_events; DROP TABLE profiles; DROP TABLE catalog; PRAGMA user_version=2;");
        using var upgraded = new History(folder.Path);
        Assert.Equal(progress, Assert.Single(upgraded.List()));
        Assert.True(upgraded.ReadSettings()!.AutoResume);
        upgraded.SaveBookmark(new("new-mark", "old-id", 10, "", "", DateTimeOffset.UtcNow), 30);
        Assert.Single(upgraded.Bookmarks("old-id"));
    }

    [Fact]
    public void VersionThreeProgressMovesToDefaultProfileAndBookmarksStay()
    {
        using var folder = new Scratch();
        var old = new Progress("Cũ.mkv", 7, 20, 1, 100, 1, "legacy-id");
        using (var db = new History(folder.Path))
        {
            db.Save(old, record: true);
            db.SaveBookmark(new("old-mark", old.MediaId!, 4, "Cũ", "", DateTimeOffset.UtcNow), 20);
        }
        Seed(folder.Path, """
            INSERT INTO media_progress SELECT media_id,path,payload,updated FROM profile_progress;
            INSERT INTO playback_history SELECT id,media_id,position,ended,updated FROM profile_events;
            DROP TABLE profile_progress; DROP TABLE profile_events; DROP TABLE profiles; DROP TABLE catalog;
            PRAGMA user_version=3;
            """);
        using var upgraded = new History(folder.Path);
        Assert.Equal(old, Assert.Single(upgraded.List()));
        Assert.Equal("default", Assert.Single(upgraded.Profiles()).Id);
        Assert.Single(upgraded.Bookmarks("legacy-id"));
        upgraded.SaveProfile(new("blank", "Mới", "●"));
        upgraded.ProfileId = "blank";
        Assert.Empty(upgraded.List());
    }

    [Fact]
    public void FailedMigrationRollsBackNewTables()
    {
        using var folder = new Scratch();
        Seed(folder.Path, "CREATE TABLE progress(path TEXT PRIMARY KEY,payload TEXT NOT NULL,updated INTEGER NOT NULL); CREATE TABLE episode_metadata(id INTEGER); PRAGMA user_version=1;");
        Assert.Throws<IOException>(() => new History(folder.Path));
        Seed(folder.Path, "DROP TABLE episode_metadata;");
        using var recovered = new History(folder.Path);
        Assert.Empty(recovered.List());
    }

    [Fact]
    public async Task ConcurrentAutosavesPreserveManualOverridesAndEof()
    {
        using var folder = new Scratch();
        var item = new Progress("test.mkv", 20, 100, 0, 1, 2, "media-id");
        using (var initial = new History(folder.Path)) initial.Save(item);
        await Task.WhenAll(
            Task.Run(() => { using var db = new History(folder.Path); db.Save(item with { Mark = -1 }, manual: true); }),
            Task.Run(() => { using var db = new History(folder.Path); db.Save(item with { Position = 100, Ended = true }, record: true); }));
        using var reopened = new History(folder.Path);
        var saved = Assert.Single(reopened.List());
        Assert.Equal(100, saved.Position);
        Assert.True(saved.Ended);
        Assert.False(saved.Watched(.95));
        Assert.False((saved with { Mark = 0, Ended = false, Position = 90, Duration = double.NaN }).Watched(.95));
        Assert.False((saved with { Mark = 0, Ended = false, Position = 110 }).Watched(.95));
    }

    [Fact]
    public void RenameKeepsIdentityOnlyWhenOriginalIsAbsent()
    {
        using var folder = new Scratch();
        var original = Path.Combine(folder.Path, "Tập 03.mkv");
        var target = Path.Combine(folder.Path, "日本語 - 03.mkv");
        File.WriteAllText(original, "same bytes");
        var file = new FileInfo(original);
        var index = new Dictionary<string, Progress>();
        var saved = MediaIdentity.Resolve(file, MediaIdentity.Sample(file), index) with { Position = 30, Duration = 60 };
        index.Add(original, saved);
        File.Copy(original, target);
        var copy = new FileInfo(target);
        Assert.NotEqual(saved.MediaId, MediaIdentity.Resolve(copy, MediaIdentity.Sample(copy), index).MediaId);
        File.Delete(target);
        File.Move(original, target);
        var renamed = new FileInfo(target);
        var resolved = MediaIdentity.Resolve(renamed, MediaIdentity.Sample(renamed), index);
        Assert.Equal(saved.MediaId, resolved.MediaId);
        Assert.Equal(30, resolved.Position);
        using var db = new History(folder.Path);
        db.Save(saved);
        db.SaveEpisode(original, new(new("Series", 1, 3), 2, "Tập 3"));
        db.RememberEpisodes([target]);
        db.Save(resolved, previousPath: original);
        Assert.Equal(target, Assert.Single(db.List()).Path);
        Assert.Equal("Tập 3", Assert.Single(db.EpisodeEdits()).Value.Title);
        Assert.Equal(target, Assert.Single(db.EpisodeEdits()).Key);
    }

    [Fact]
    public void LockedDatabaseLeavesProgressIntactAndCanRetry()
    {
        using var folder = new Scratch();
        var item = new Progress("test.mkv", 20, 100, 0, 1, 2, "media-id");
        using var db = new History(folder.Path);
        db.Save(item);
        Assert.Equal(0, sqlite3_open(Path.Combine(folder.Path, "history.db"), out var lockConnection));
        try
        {
            Assert.Equal(0, sqlite3_exec(lockConnection, "BEGIN IMMEDIATE", 0, 0, 0));
            Assert.Throws<IOException>(() => db.Save(item with { Position = 50 }));
            Assert.Equal(20, Assert.Single(db.List()).Position);
        }
        finally { sqlite3_close(lockConnection); }
        db.Save(item with { Position = 50 });
        Assert.Equal(50, Assert.Single(db.List()).Position);
    }

    [Fact]
    public void WaveSixMigrationPreservesProgressAndBookmarks()
    {
        using var folder = new Scratch();
        var progress = new Progress("Tập.mkv", 20, 100, 0, 100, 1, "episode");
        using (var original = new History(folder.Path))
        {
            original.Save(progress);
            original.SaveBookmark(new Bookmark("bookmark", "episode", 30, "Dấu trang", "", DateTimeOffset.UnixEpoch), 100);
        }
        Seed(folder.Path, "DROP TABLE skip_markers; PRAGMA user_version=4;");
        using var upgraded = new History(folder.Path);
        Assert.Equal(20, Assert.Single(upgraded.List()).Position);
        Assert.Equal(30, Assert.Single(upgraded.Bookmarks("episode")).Seconds);
        upgraded.WriteSkip(["media:episode"], new(100, new(1, 10), null));
        Assert.Equal(10, upgraded.ReadSkip("media:episode")!.Intro!.End);
    }

    private static void Seed(string directory, string sql)
    {
        Assert.Equal(0, sqlite3_open(Path.Combine(directory, "history.db"), out var db));
        try { Assert.Equal(0, sqlite3_exec(db, sql, 0, 0, 0)); }
        finally { sqlite3_close(db); }
    }

    internal sealed class Scratch : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("mkplayer-wave2-").FullName;
        public void Dispose() => Directory.Delete(Path, true);
    }

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out nint database);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_exec(nint database, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, nint callback, nint arg, nint error);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_close(nint database);
}






