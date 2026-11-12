using System.Security.Cryptography;
using Xunit;

namespace MKPlayer.Tests;

public sealed class RebrandTests
{
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public void LegacyNexusDataMigratesOnceWithBackupAndSameRecordCounts()
    {
        using var scratch = new EpisodePersistenceTests.Scratch();
        var legacy = Path.Combine(scratch.Path, "NEXUSPlayer");
        var target = Path.Combine(scratch.Path, "MKPlayer");
        using (var db = new History(legacy))
        {
            db.Save(new Progress(@"D:\Phim\Tập 01.mkv", 120, 1440, 0, 10, 1, "m1", "fp1"), record: true);
            db.Save(new Progress(@"D:\Phim\Tập 02.mkv", 1440, 1440, 1, 11, 1, "m2", "fp2", true), manual: true);
            db.SaveEpisode(@"D:\Phim\Tập 02.mkv", new(new("Phim", 1, 2), 3, "Tập hai"));
            db.SaveBookmark(new Bookmark("b1", "m1", 30, "cũ", "", DateTimeOffset.UnixEpoch), 1440);
            db.SaveSettings(new Preferences { Folders = [@"D:\Phim"], SeekSeconds = 600, ThemeName = "Neon tím", AudioPreset = "Night" });
        }
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "{\"SeekSeconds\":30}");
        var before = Hash(Path.Combine(legacy, "history.db"));
        var expected = History.TableCounts(Path.Combine(legacy, "history.db"));

        var result = DataMigration.Run(legacy, target);
        Assert.Equal("migrated", result.Status);
        Assert.Equal(expected, result.Counts);
        Assert.Equal(2, result.Counts["profile_progress"]);
        Assert.Equal(1, result.Counts["bookmarks"]);
        // Original data is untouched, a backup exists, staging is gone, marker written.
        Assert.Equal(before, Hash(Path.Combine(legacy, "history.db")));
        Assert.True(File.Exists(Path.Combine(result.Backup!, "history.db")));
        Assert.True(File.Exists(Path.Combine(result.Backup!, "settings.json")));
        Assert.True(File.Exists(Path.Combine(target, DataMigration.Marker)));
        Assert.Empty(Directory.GetDirectories(target, ".migrating-*"));

        using (var migrated = new History(target))
        {
            Assert.Equal(new[] { 120d, 1440d }, migrated.List().Select(p => p.Position).Order());
            Assert.Equal("Tập hai", migrated.EpisodeEdits()[@"D:\Phim\Tập 02.mkv"].Title);
            Assert.Single(migrated.Bookmarks("m1"));
            var settings = migrated.ReadSettings()!;
            Assert.Equal(600, settings.SeekSeconds);
            Assert.Equal("Neon tím", settings.ThemeName);
            Assert.Equal(@"D:\Phim", Assert.Single(settings.Folders));
            Assert.True(migrated.IntegrityOk());
        }
        // Never repeats, never overwrites newer MK data.
        Assert.Equal("skipped", DataMigration.Run(legacy, target).Status);
    }

    [Fact]
    public void CorruptLegacyDatabaseFailsSafelyAndLeavesNoPartialTarget()
    {
        using var scratch = new EpisodePersistenceTests.Scratch();
        var legacy = Path.Combine(scratch.Path, "NEXUSPlayer");
        var target = Path.Combine(scratch.Path, "MKPlayer");
        Directory.CreateDirectory(legacy);
        File.WriteAllText(Path.Combine(legacy, "history.db"), "not a sqlite database");
        var result = DataMigration.Run(legacy, target);
        Assert.Equal("failed", result.Status);
        Assert.False(File.Exists(Path.Combine(target, "history.db")));
        Assert.Empty(Directory.GetDirectories(target, ".migrating-*"));
        Assert.Equal("not a sqlite database", File.ReadAllText(Path.Combine(legacy, "history.db")));
    }

    [Fact]
    public void NothingToMigrateAndPathsUseMkIdentity()
    {
        using var scratch = new EpisodePersistenceTests.Scratch();
        Assert.Equal("none", DataMigration.Run(Path.Combine(scratch.Path, "absent"), Path.Combine(scratch.Path, "MKPlayer")).Status);
        Assert.EndsWith(@"\MKPlayer", AppPaths.DefaultData);
        Assert.EndsWith(@"\NEXUSPlayer", AppPaths.LegacyData);
        Assert.Equal("MKPlayer", typeof(History).Assembly.GetName().Name);
    }
}
