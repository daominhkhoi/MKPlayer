using System.Text.Json;

namespace MKPlayer;

internal enum SkipMode { Button, Automatic, Manual }
internal record SkipRange(double Start, double End);
internal record SkipRules(double Duration, SkipRange? Intro, SkipRange? Outro, bool Excluded = false);

internal sealed class IntroOutroService
{
    private double? attemptedEnd;

    public void Reset() => attemptedEnd = null;

    public static bool Valid(SkipRange range, double duration) =>
        double.IsFinite(duration) && double.IsFinite(range.Start) && double.IsFinite(range.End) &&
        range.Start >= 0 && range.Start < range.End && range.End <= duration &&
        range.Start < Math.Min(range.End, duration - .75);

    public static bool Fits(SkipRules rules, double duration) =>
        double.IsFinite(rules.Duration) && Math.Abs(rules.Duration - duration) <= Math.Max(3, rules.Duration * .05) &&
        (rules.Intro is not { } intro || Valid(intro, duration) && intro.End <= Math.Min(240, duration * .35)) &&
        (rules.Outro is not { } outro || Valid(outro, duration) && outro.Start >= duration * .65);

    public static SkipRules? Resolve(SkipRules? episode, SkipRules? season, SkipRules? series, double duration) =>
        episode ?? (season is not null && Fits(season, duration) ? season :
            series is not null && Fits(series, duration) ? series : null);

    public (double End, bool Intro)? Active(SkipRules? rules, double position, double duration)
    {
        if (rules is null || rules.Excluded || !double.IsFinite(position)) return null;
        if (Inside(rules.Intro, true) is { } intro) return Filter(intro);
        if (Inside(rules.Outro, false) is { } outro) return Filter(outro);
        Reset();
        return null;

        (double End, bool Intro)? Filter((double End, bool Intro) segment) =>
            attemptedEnd == segment.End ? null : segment;

        (double End, bool Intro)? Inside(SkipRange? range, bool isIntro)
        {
            if (range is null || !Valid(range, duration)) return null;
            var end = Math.Min(range.End, duration - .75);
            return position >= range.Start && position < end ? (end, isIntro) : null;
        }
    }

    public void Attempt(double end) => attemptedEnd = end;
}

internal sealed partial class History
{
    private void MigrateSkip() => Run("""
        CREATE TABLE IF NOT EXISTS skip_markers (scope TEXT PRIMARY KEY, payload TEXT NOT NULL);
        PRAGMA user_version=5;
        """);

    public SkipRules? ReadSkip(string key)
    {
        SkipRules? rules = null;
        Run($"SELECT payload FROM skip_markers WHERE scope={Quote(key)}", row => rules = Read<SkipRules>(row));
        return rules;
    }

    public void WriteSkip(IEnumerable<string> keys, SkipRules? rules)
    {
        var payload = rules is null ? null : Quote(JsonSerializer.Serialize(rules));
        var statements = keys.Distinct().Select(key => payload is null
            ? $"DELETE FROM skip_markers WHERE scope={Quote(key)};"
            : $"INSERT INTO skip_markers VALUES ({Quote(key)},{payload}) ON CONFLICT(scope) DO UPDATE SET payload=excluded.payload;");
        Run("BEGIN IMMEDIATE");
        try { Run(string.Concat(statements)); Run("COMMIT"); }
        catch { Run("ROLLBACK"); throw; }
    }
}
