using Xunit;

namespace MKPlayer.Tests;

public sealed class SkipTests
{
    [Theory]
    [InlineData(-1, 3)]
    [InlineData(3, 3)]
    [InlineData(4, 3)]
    [InlineData(0, 101)]
    [InlineData(double.NaN, 3)]
    [InlineData(99.9, 100)]
    public void RejectsInvalidRanges(double start, double end) =>
        Assert.False(IntroOutroService.Valid(new(start, end), 100));

    [Fact]
    public void TemplateRespectsDurationBoundariesAndManualException()
    {
        var series = new SkipRules(100, new(1, 14), new(85, 98));
        var season = series with { Intro = new(2, 15) };
        Assert.Equal(season, IntroOutroService.Resolve(null, season, series, 101));
        Assert.Null(IntroOutroService.Resolve(null, season, series, 20));
        Assert.Null(IntroOutroService.Resolve(null, season, series, 180));
        Assert.False(IntroOutroService.Fits(series with { Outro = new(20, 30) }, 100));
        var exception = new SkipRules(100, null, null, true);
        Assert.Equal(exception, IntroOutroService.Resolve(exception, season, series, 100));
        Assert.Null(new IntroOutroService().Active(exception, 3, 100));
    }

    [Fact]
    public void ManualSkipOnlyFiresOnceInsideRangeAndNeverTargetsEof()
    {
        var service = new IntroOutroService();
        var rules = new SkipRules(100, new(2, 10), new(90, 100));
        Assert.Null(service.Active(rules, 1.9, 100));
        Assert.Equal((10d, true), service.Active(rules, 2, 100));
        service.Attempt(10);
        Assert.Null(service.Active(rules, 9, 100));
        Assert.Null(service.Active(rules, 10, 100));
        Assert.Equal((10d, true), service.Active(rules, 2, 100));
        Assert.Equal((99.25, false), service.Active(rules, 90, 100));
        Assert.Null(service.Active(rules, 99.25, 100));
    }

    [Fact]
    public void MarkersAndTrackPreferencesSurviveReopeningSqlite()
    {
        using var folder = new EpisodePersistenceTests.Scratch();
        var rule = new SkipRules(100, new(2, 10), new(90, 100));
        var tracks = new TrackPreferences("ja");
        using (var database = new History(folder.Path))
        {
            database.WriteSkip(["media:one", "template:二"], rule);
            database.SaveSettings(new() { Tracks = tracks, SkipMode = SkipMode.Automatic });
        }
        using var reopened = new History(folder.Path);
        Assert.Equal(rule, reopened.ReadSkip("media:one"));
        Assert.Equal(rule, reopened.ReadSkip("template:二"));
        Assert.Equal(tracks, reopened.ReadSettings()!.Tracks);
        Assert.Equal(SkipMode.Automatic, reopened.ReadSettings()!.SkipMode);
        reopened.WriteSkip(["media:one"], null);
        Assert.Null(reopened.ReadSkip("media:one"));
        Assert.Equal(rule, reopened.ReadSkip("template:二"));
    }
}
