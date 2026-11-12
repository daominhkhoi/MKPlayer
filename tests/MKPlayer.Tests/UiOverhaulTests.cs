using System.Windows.Input;
using System.Windows.Media;
using Xunit;

namespace MKPlayer.Tests;

public sealed class UiOverhaulTests
{
    private static IEnumerable<(string, double)> Files(string folder, params (string Name, double Minutes)[] items) =>
        items.Select(i => (Path.Combine(folder, i.Name), i.Minutes * 60));

    [Fact]
    public void ClassifiesSpecExamples()
    {
        var anime = MediaClassifier.Classify(@"D:\Anime", Files(@"D:\Anime", ("Episode 01.mkv", 24), ("Episode 02.mkv", 24), ("Episode 03.mkv", 24)));
        Assert.Equal(MediaKind.Series, anime.Kind);
        Assert.Equal(3, Assert.Single(anime.Groups).Files.Count);

        var rider = MediaClassifier.Classify(@"D:\Kamen Rider", Files(@"D:\Kamen Rider", ("Kamen Rider - 01.mp4", 24), ("Kamen Rider - 02.mp4", 24), ("Kamen Rider - 03.mp4", 24)));
        Assert.Equal(MediaKind.Series, rider.Kind);
        Assert.Equal("Kamen Rider", Assert.Single(rider.Groups).Title);

        var movies = MediaClassifier.Classify(@"D:\Movies", Files(@"D:\Movies", ("Movie A (2023).mkv", 118), ("Movie B (2024).mkv", 131)));
        Assert.Equal(MediaKind.MovieCollection, movies.Kind);
        Assert.All(movies.Groups, g => Assert.Equal(MediaKind.Movie, g.Kind));
        Assert.Null(MediaFiles.Parse(@"D:\Movies\Movie A (2023).mkv"));

        var single = MediaClassifier.Classify(@"D:\Movie Folder", Files(@"D:\Movie Folder", ("Feature Film.mkv", 100)));
        Assert.Equal(MediaKind.Movie, single.Kind);

        var seasons = MediaClassifier.Classify(@"D:\Series", Files(@"D:\Series",
            (@"Season 01\S01E01.mkv", 45), (@"Season 01\S01E02.mkv", 45), (@"Season 02\S02E01.mkv", 45), (@"Season 02\S02E02.mkv", 45)));
        Assert.Equal(MediaKind.Series, seasons.Kind);
        var group = Assert.Single(seasons.Groups);
        Assert.Equal(2, group.Seasons);
        Assert.Equal("Series", group.Title);
    }

    [Theory]
    [InlineData("S01E01.mkv", 1, 1)]
    [InlineData("Show Episode 01.mkv", 1, 1)]
    [InlineData("Show EP01.mkv", 1, 1)]
    [InlineData("Phim Tập 07.mkv", 1, 7)]
    [InlineData("Phim Tap 08.mkv", 1, 8)]
    [InlineData("Anime - 05 [1080p].mkv", 1, 5)]
    [InlineData("Series.Name.03.mkv", 1, 3)]
    [InlineData("[Group] Name - 11 [1080p].mkv", 1, 11)]
    public void ParsesSupportedEpisodePatterns(string name, int season, int episode)
    {
        var parsed = MediaFiles.Parse(Path.Combine(@"C:\v", name));
        Assert.NotNull(parsed);
        Assert.Equal(season, parsed!.Season);
        Assert.Equal(episode, parsed.Number);
    }

    [Theory]
    [InlineData("Movie - 2023.mkv")]
    [InlineData("Movie.Name.1080p.mkv")]
    [InlineData("Movie (2019) [x265].mkv")]
    [InlineData("Some Film - 1080.mkv")]
    public void YearsAndResolutionsAreNotEpisodes(string name) => Assert.Null(MediaFiles.Parse(Path.Combine(@"C:\v", name)));

    [Fact]
    public void LongEpisodesAreStillSeriesAndManualKindWins()
    {
        // Feature-length episodes: duration alone must not turn a numbered series into movies.
        var longSeries = MediaClassifier.Classify(@"D:\Saga", Files(@"D:\Saga", ("Saga - 01.mkv", 95), ("Saga - 02.mkv", 92), ("Saga - 03.mkv", 97)));
        Assert.Equal(MediaKind.Series, longSeries.Kind);
        var forced = MediaClassifier.Classify(@"D:\Saga", Files(@"D:\Saga", ("Saga - 01.mkv", 95), ("Saga - 02.mkv", 92)), MediaKind.Movie);
        Assert.True(forced.Manual);
        Assert.Equal(2, forced.Groups.Count(g => g.Kind == MediaKind.Movie));
        var mixed = MediaClassifier.Classify(@"D:\Clips", Files(@"D:\Clips", ("cat.mp4", 1), ("beach trip.mp4", 3)));
        Assert.Equal(MediaKind.Mixed, mixed.Kind);
    }

    [Fact]
    public void QuickSeekCoversAllIntervalsAndClamps()
    {
        Assert.Equal(5, MainWindow.QuickSeekStep(ModifierKeys.None));
        Assert.Equal(10, MainWindow.QuickSeekStep(ModifierKeys.Shift));
        Assert.Equal(30, MainWindow.QuickSeekStep(ModifierKeys.Alt));
        Assert.Equal(60, MainWindow.QuickSeekStep(ModifierKeys.Control | ModifierKeys.Alt));
        Assert.Equal(600, MainWindow.QuickSeekStep(ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt));
        Assert.Null(MainWindow.QuickSeekStep(ModifierKeys.Control));
        Assert.Equal(new[] { 5, 10, 30, 60, 600 }, MainWindow.SeekSteps);
        const double threeHours = 3 * 3600;
        foreach (var step in MainWindow.SeekSteps)
        {
            Assert.Equal(0, MainWindow.SeekTarget(2, -1, step, threeHours));
            Assert.Equal(threeHours - .5, MainWindow.SeekTarget(threeHours - 1, 1, step, threeHours));
            Assert.Equal(7200 + step, MainWindow.SeekTarget(7200, 1, step, threeHours));
            Assert.Equal(7200 - step, MainWindow.SeekTarget(7200, -1, step, threeHours));
        }
        // Rapid repeated input accumulates from the pending target instead of restarting from 00:00.
        var target = 3600d;
        for (var i = 0; i < 20; i++) target = MainWindow.SeekTarget(target, 1, 600, threeHours);
        Assert.Equal(threeHours - .5, target);
        Assert.Equal("10 phút", MainWindow.SeekLabel(600));
        Assert.Equal("1 phút", MainWindow.SeekLabel(60));
    }

    [Fact]
    public void EveryThemeKeepsReadableText()
    {
        foreach (var theme in ThemeEngine.Presets)
        {
            var p = ThemeEngine.Resolve(theme);
            Assert.True(ThemeEngine.Contrast(p.Text, p.Background) >= 4.5, theme.Name);
            Assert.True(ThemeEngine.Contrast(p.Text, p.Surface) >= 4.5, theme.Name);
            Assert.True(ThemeEngine.Contrast(p.OnAccent, p.Accent) >= 3, theme.Name);
        }
        // A user picking text == background must not make text invisible.
        var hostile = ThemeEngine.Presets[0] with { Text = "#0B111C", Accent = "#FFFF00" };
        var resolved = ThemeEngine.Resolve(hostile);
        Assert.True(ThemeEngine.Contrast(resolved.Text, resolved.Background) >= 4.5);
        Assert.Equal(Color.FromRgb(8, 12, 20), resolved.OnAccent);
        Assert.Equal(11, ThemeEngine.Presets.Length + 1); // 10 presets + Custom RGB
    }

    [Fact]
    public void HsvRoundTripsAndHexParses()
    {
        foreach (var hex in new[] { "#FF0000", "#00C8FF", "#123456", "#FFFFFF", "#000000" })
        {
            var color = ThemeEngine.Parse(hex, Colors.Transparent);
            var (h, s, v) = ThemeEngine.ToHsv(color);
            Assert.Equal(hex, ThemeEngine.Hex(ThemeEngine.FromHsv(h, s, v)));
        }
        Assert.False(ThemeEngine.IsHex("#12345"));
        Assert.Equal(Colors.Red, ThemeEngine.Parse("bad", Colors.Red));
    }

    [Fact]
    public void LegacySettingsWithSubtitleFieldsStillLoadAndNewSettingsPersist()
    {
        using var folder = new EpisodePersistenceTests.Scratch();
        var progress = new Progress(@"C:\v\a.mkv", 120, 600, 0, 10, 1, "media-a");
        using (var db = new History(folder.Path))
        {
            db.Save(progress);
            // Simulates a Wave 6 payload that still contains retired subtitle keys.
            db.SaveSettings(new Preferences());
        }
        var legacyJson = """{"Tracks":{"Audio":"ja","Subtitle":"vi","Visible":false,"Delay":350},"SeekSeconds":30,"MiniTopmost":true}""";
        var legacy = System.Text.Json.JsonSerializer.Deserialize<Preferences>(legacyJson)!;
        Assert.Equal("ja", legacy.Tracks.Audio);
        Assert.Equal(30, legacy.SeekSeconds);
        Assert.True(legacy.MiniTopmost);
        Assert.Equal(AudioPresets.Default, legacy.AudioPreset);
        Assert.True(legacy.Ambient.Enabled);

        using (var db = new History(folder.Path))
        {
            var prefs = new Preferences
            {
                ThemeName = ThemeEngine.CustomName, CustomTheme = ThemeEngine.Presets[8] with { Name = ThemeEngine.CustomName, Accent = "#123456" },
                AudioPreset = "Night", MiniTopmost = true, FocusMode = true, SeekSeconds = 600, Folders = [@"D:\Phim"],
                Ambient = AmbientSettings.Vivid with { Dynamic = false }
            };
            prefs.FolderKinds[@"D:\Phim\Bộ A"] = MediaKind.Series;
            db.SaveSettings(prefs);
        }
        using var reopened = new History(folder.Path);
        var read = reopened.ReadSettings()!;
        Assert.Equal("#123456", read.Theme.Accent);
        Assert.Equal("Night", read.AudioPreset);
        Assert.True(read.MiniTopmost && read.FocusMode);
        Assert.Equal(600, read.SeekSeconds);
        Assert.Equal(MediaKind.Series, read.FolderKinds[@"D:\Phim\Bộ A"]);
        Assert.False(read.Ambient.Dynamic);
        Assert.Equal(@"D:\Phim", Assert.Single(read.Folders));
        // Watch history untouched by settings writes.
        Assert.Equal(120, Assert.Single(reopened.List()).Position);
    }

    [Fact]
    public void AudioPresetsAreSafeAndDistinct()
    {
        Assert.Equal(new[] { "Default", "Action", "Music", "Dialogue", "Night" }, AudioPresets.All.Select(m => m.Id));
        Assert.Equal("", AudioPresets.Find("Default").Filter);
        Assert.Equal("Default", AudioPresets.Find("không tồn tại").Id);
        foreach (var mode in AudioPresets.All.Skip(1))
        {
            Assert.StartsWith("lavfi=[", mode.Filter);
            Assert.Contains("alimiter", mode.Filter); // every processed chain ends in a limiter: no clipping
            Assert.False(string.IsNullOrWhiteSpace(mode.Description));
        }
        Assert.Equal(AudioPresets.All.Length, AudioPresets.All.Select(m => m.Filter).Distinct().Count());
    }

    [Fact]
    public void LibraryTilesRespectManualCorrections()
    {
        var prefs = new Preferences { Folders = [@"D:\Lib"] };
        LibraryCard Card(string path, double minutes, string? series = null, int? ep = null) =>
            new(new CatalogMedia(path.ToUpperInvariant(), @"D:\Lib", path, 1, 1, null, 1, true, minutes * 60), Path.GetFileNameWithoutExtension(path),
                series, series is null ? null : 1, ep, "", null, 0, null, .95, false);
        var cards = new[]
        {
            Card(@"D:\Lib\Show\Show - 01.mkv", 24, "Show", 1), Card(@"D:\Lib\Show\Show - 02.mkv", 24, "Show", 2),
            Card(@"D:\Lib\Films\Alpha (2020).mkv", 110), Card(@"D:\Lib\Films\Beta (2021).mkv", 120),
        };
        var edits = new Dictionary<string, EpisodeEdit>(StringComparer.OrdinalIgnoreCase);
        var tiles = LibraryTiles.Build(cards, edits, prefs);
        Assert.Single(tiles, t => t.Kind == TileKind.Series && t.Title == "Show");
        Assert.Equal(2, tiles.Count(t => t.Kind == TileKind.Movie));
        Assert.Single(tiles, t => t.Kind == TileKind.Folder);

        prefs.FolderKinds[@"D:\Lib\Show"] = MediaKind.Movie;
        tiles = LibraryTiles.Build(cards, edits, prefs);
        Assert.DoesNotContain(tiles, t => t.Kind == TileKind.Series);
        Assert.All(tiles.Where(t => t.Kind == TileKind.Movie && t.Folder == @"D:\Lib\Show"), t => Assert.True(t.Manual));

        // Manual episode metadata overrides the folder kind (merge into a named series).
        edits[@"D:\Lib\Films\Alpha (2020).mkv"] = new(new("Saga", 1, 1));
        edits[@"D:\Lib\Films\Beta (2021).mkv"] = new(new("Saga", 1, 2));
        tiles = LibraryTiles.Build(cards, edits, prefs);
        var saga = Assert.Single(tiles, t => t.Kind == TileKind.Series);
        Assert.Equal("Saga", saga.Title);
        Assert.True(saga.Manual);
        Assert.Equal(2, LibraryTiles.Query(tiles, "", 1, 0, null, CancellationToken.None).Count());
        Assert.Single(LibraryTiles.Query(tiles, "", 3, 0, null, CancellationToken.None));
    }

    [Fact]
    public void TooltipTextSplitsIntoNameDescriptionShortcut()
    {
        Assert.Equal(("Luôn trên cùng", "Giữ cửa sổ phía trên.", "Ctrl+T"), Help.Split("Luôn trên cùng|Giữ cửa sổ phía trên.|Ctrl+T"));
        Assert.Equal(("Tên", null, null), Help.Split("Tên"));
    }
}

public sealed class TrailingNumberTests
{
    [Fact]
    public void BareTrailingNumberJoinsSiblingSeriesOnly()
    {
        var series = MediaClassifier.Classify(@"D:\S", new[] { (@"D:\S\[Unmei] Show (1).mkv", 1440d), (@"D:\S\[Unmei] Show (2).mkv", 1440d), (@"D:\S\[Unmei] Show 10.mkv", 1440d) });
        Assert.Equal(MediaKind.Series, series.Kind);
        Assert.Equal(3, Assert.Single(series.Groups).Files.Count);
        // Without a sibling series, "Toy Story 3" stays a movie.
        var sequel = MediaClassifier.Classify(@"D:\M", new[] { (@"D:\M\Toy Story 3.mkv", 6000d) });
        Assert.Equal(MediaKind.Movie, sequel.Kind);
    }
}
