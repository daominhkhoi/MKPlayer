using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace MKPlayer;

internal static partial class MediaFiles
{
    public const string Extensions = ".mp4;.mkv;.mov;.avi;.webm;.m4v;.mpeg;.mpg";
    public static bool Supported(string path) => Extensions.Split(';').Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public static string[] Discover(string folder, CancellationToken cancellationToken = default) => Directory.EnumerateFiles(folder).Where(path =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Supported(path);
    })
        .Select(path => (Path: path, Episode: Parse(path)))
        .OrderBy(item => item.Episode?.Series ?? Natural(Path.GetFileNameWithoutExtension(item.Path)), StringComparer.OrdinalIgnoreCase)
        .ThenBy(item => item.Episode?.Season ?? 0)
        .ThenBy(item => item.Episode?.Number ?? 0)
        .ThenBy(item => Natural(Path.GetFileName(item.Path)), StringComparer.OrdinalIgnoreCase)
        .Select(item => item.Path).ToArray();

    public static EpisodeNumber? Parse(string path)
    {
        var name = ReleasePrefix().Replace(Path.GetFileNameWithoutExtension(path).Normalize(), "").Trim();
        var match = ExplicitEpisode().Match(name);
        if (!match.Success) match = DashEpisode().Match(name);
        if (!match.Success) match = ParenthesizedEpisode().Match(name);
        if (!match.Success) match = DotEpisode().Match(name);
        if (!match.Success || !int.TryParse(match.Groups["episode"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return null;
        // Release years and resolutions are not episode numbers.
        if (match.Groups["episode"].Value.Length == 4 && number is >= 1900 and <= 2099) return null;
        if (number is 480 or 576 or 720 or 1080 or 1440 or 2160) return null;
        var season = int.TryParse(match.Groups["season"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 1;
        var title = match.Groups["title"].Value.Trim(' ', '.', '-', '_');
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            var folder = SeasonFolder().Match(Path.GetFileName(directory));
            if (folder.Success)
            {
                if (!match.Groups["season"].Success && int.TryParse(folder.Groups[1].Value, out var folderSeason)) season = folderSeason;
                if (title.Length == 0) title = Path.GetFileName(Path.GetDirectoryName(directory)) ?? "";
            }
        }
        return new(Whitespace().Replace(title.Replace('.', ' ').Replace('_', ' '), " "), season, number);
    }

    public static string SeriesDirectory(string path)
    {
        var directory = Path.GetDirectoryName(path) ?? "";
        return SeasonFolder().IsMatch(Path.GetFileName(directory)) ? Path.GetDirectoryName(directory) ?? directory : directory;
    }

    public static EpisodeNumber? Metadata(string path, IReadOnlyDictionary<string, EpisodeEdit> edits) =>
        edits.TryGetValue(path, out var edit) && edit.Metadata is { } metadata ? metadata : Parse(path);

    public static string[] Order(IEnumerable<string> paths, IReadOnlyDictionary<string, EpisodeEdit> edits, bool byEpisode = true) =>
        paths.OrderBy(path => edits.GetValueOrDefault(path)?.Order ?? int.MaxValue)
            .ThenBy(path => byEpisode ? Metadata(path, edits)?.Season ?? int.MaxValue : 0)
            .ThenBy(path => byEpisode ? Metadata(path, edits)?.Number ?? int.MaxValue : 0)
            .ThenBy(path => Natural(Path.GetFileName(path)), StringComparer.OrdinalIgnoreCase).ToArray();

    public static string[] Related(string anchor, IEnumerable<string> paths, IReadOnlyDictionary<string, EpisodeEdit> edits)
    {
        if (Metadata(anchor, edits) is not { } key) return [];
        var group = paths.Select(path => (Path: path, Episode: Metadata(path, edits)))
            .Where(item => item.Episode is not null &&
                string.Equals(item.Episode.Series, key.Series, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (group.Length < 2 || group.GroupBy(item => (item.Episode!.Season, item.Episode.Number)).Any(slot => slot.Count() > 1))
            return [];
        return Order(group.Select(item => item.Path), edits);
    }

    public static string? Neighbor(string? current, string[] ordered, int step, Func<string, bool> available, bool wrap = false)
    {
        var index = Array.FindIndex(ordered, path => string.Equals(path, current, StringComparison.OrdinalIgnoreCase));
        if (index < 0 || step is not (-1 or 1)) return null;
        for (var offset = 1; offset < ordered.Length; offset++)
        {
            var next = index + offset * step;
            if (!wrap && (next < 0 || next >= ordered.Length)) break;
            var path = ordered[(next + ordered.Length) % ordered.Length];
            if (available(path)) return path;
        }
        return null;
    }

    [GeneratedRegex(@"^(?:Season|Mùa|S)[ ._-]*([0-9]{1,3})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonFolder();

    [GeneratedRegex(@"^(?:\s*\[[^\]]+\]\s*)+")] private static partial Regex ReleasePrefix();
    [GeneratedRegex(@"\s+")] private static partial Regex Whitespace();
    private static string Natural(string name) => Digits().Replace(name, m =>
    {
        var digits = m.Value.TrimStart('0');
        return $"{digits.Length:D9}:{digits}";
    });

    [GeneratedRegex("[0-9]+")] private static partial Regex Digits();
    [GeneratedRegex(@"^(?<title>.*?)(?:^|[ ._-])(?:(?:s(?:eason)?[ ._-]*(?<season>[0-9]+))[ ._-]*)?(?:episode|ep|e|tập|tap)[ ._-]*(?<episode>[0-9]+)(?=$|[ ._\-\[])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex ExplicitEpisode();
    [GeneratedRegex(@"^(?<title>.+?)\s+-\s+(?<episode>[0-9]{1,4})(?:\s*\[[^\]]*\])*\s*$")] private static partial Regex DashEpisode();
    [GeneratedRegex(@"^(?<title>[\p{L}\p{N}'!&]+(?:\.[\p{L}\p{N}'!&]+)*?)\.(?<episode>[0-9]{1,3})(?=$|\.)")] private static partial Regex DotEpisode();
    [GeneratedRegex(@"^(?<title>.+?)\s+\((?<episode>[0-9]{1,3})\)(?:\s*\[[^\]]*\])*\s*$")] private static partial Regex ParenthesizedEpisode();
    public sealed record EpisodeNumber(string Series, int Season, int Number);
}


internal sealed record EpisodeEdit(MediaFiles.EpisodeNumber? Metadata = null, int? Order = null, string? Title = null, string? Path = null);



internal sealed class EndOfFileGate
{
    private IMediaEngine? ended;
    public bool Accept(IMediaEngine engine)
    {
        if (ReferenceEquals(ended, engine)) return false;
        ended = engine;
        return true;
    }
    public void Reset() => ended = null;
}



