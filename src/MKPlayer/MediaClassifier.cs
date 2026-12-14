using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace MKPlayer;

public enum MediaKind { Unknown, Movie, Series, Season, MovieCollection, Mixed }

internal sealed record ClassifiedFile(string Path, double Duration, MediaFiles.EpisodeNumber? Episode);

internal sealed record MediaGroup(MediaKind Kind, string Title, IReadOnlyList<ClassifiedFile> Files, double Confidence, int Seasons)
{
    public string KindLabel => MediaClassifier.Label(Kind);
    public string ConfidenceLabel => Confidence >= .8 ? "Tin cậy cao" : Confidence >= .55 ? "Tin cậy vừa" : "Tin cậy thấp";
}

internal sealed record FolderClassification(string Folder, MediaKind Kind, double Confidence, IReadOnlyList<MediaGroup> Groups, bool Manual);

/// <summary>
/// Classification pipeline for one folder (or one series folder with Season subfolders):
/// enumerate → normalize → parse season/episode → common title tokens → similarity → duration → folder structure → confidence.
/// Duration is one signal among several; it never decides on its own.
/// </summary>
internal static partial class MediaClassifier
{
    public static string Label(MediaKind kind) => kind switch
    {
        MediaKind.Movie => "Phim lẻ",
        MediaKind.Series => "Phim bộ",
        MediaKind.Season => "Mùa phim",
        MediaKind.MovieCollection => "Bộ sưu tập phim",
        MediaKind.Mixed => "Hỗn hợp",
        _ => "Chưa rõ"
    };

    /// <summary>Normalizes a file name: strips release groups, bracket tags, resolutions, codecs, years, separators.</summary>
    public static string Normalize(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName).Normalize(NormalizationForm.FormC);
        name = Brackets().Replace(name, " ");
        name = Noise().Replace(name, " ");
        name = name.Replace('.', ' ').Replace('_', ' ');
        return Spaces().Replace(name, " ").Trim(' ', '-').ToLowerInvariant();
    }

    public static bool HasYear(string fileName) => Year().IsMatch(Path.GetFileNameWithoutExtension(fileName));

    /// <summary>Token-set similarity (0..1) on normalized titles with digits removed.</summary>
    public static double Similarity(string a, string b)
    {
        static HashSet<string> Tokens(string s) => Digits().Replace(Normalize(s), " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t is not ("episode" or "ep" or "tập" or "tap" or "e" or "s" or "season" or "mùa")).ToHashSet();
        var (x, y) = (Tokens(a), Tokens(b));
        if (x.Count == 0 && y.Count == 0) return 1;
        if (x.Count == 0 || y.Count == 0) return 0;
        return (double)x.Intersect(y).Count() / x.Union(y).Count();
    }

    public static FolderClassification Classify(string folder, IEnumerable<(string Path, double Duration)> items, MediaKind? manual = null)
    {
        var files = items.Select(i => new ClassifiedFile(i.Path, i.Duration, MediaFiles.Parse(i.Path))).ToList();
        // "Show 10.mkv" next to "Show (1).mkv"/"Show - 02.mkv": a bare trailing number joins only an already-detected sibling series.
        var titles = files.Where(f => f.Episode is { Series.Length: > 0 }).Select(f => f.Episode!.Series).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        for (var i = 0; i < files.Count; i++)
        {
            if (files[i].Episode is not null) continue;
            var match = TrailingNumber().Match(Path.GetFileNameWithoutExtension(files[i].Path).Normalize());
            if (!match.Success || !int.TryParse(match.Groups[2].Value, out var number) || number is 0 or > 999) continue;
            var title = Spaces().Replace(Brackets().Replace(match.Groups[1].Value, " "), " ").Trim(' ', '.', '-', '_');
            var sibling = titles.FirstOrDefault(t => Same(t, title));
            if (sibling is not null) files[i] = files[i] with { Episode = new(sibling, 1, number) };
        }
        if (files.Count == 0) return new(folder, MediaKind.Unknown, 0, [], manual is not null);
        var groups = Group(files);
        var (kind, confidence) = Decide(files, groups);
        if (manual is MediaKind forced and not MediaKind.Unknown)
        {
            groups = forced switch
            {
                MediaKind.Movie or MediaKind.MovieCollection => files.Select(f => new MediaGroup(MediaKind.Movie, Title(f.Path), [f], 1, 0)).ToList(),
                MediaKind.Series or MediaKind.Season => [new MediaGroup(MediaKind.Series, SeriesTitle(folder, files), Ordered(files), 1, Seasons(files))],
                _ => groups
            };
            return new(folder, forced, 1, groups, true);
        }
        return new(folder, kind, confidence, groups, false);
    }

    private static List<MediaGroup> Group(List<ClassifiedFile> files)
    {
        var result = new List<MediaGroup>();
        var episodic = files.Where(f => f.Episode is not null).ToList();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Group episodes by similar series title (tolerates "Name - 01" vs "Name.02").
        foreach (var file in episodic)
        {
            if (used.Contains(file.Path)) continue;
            var title = file.Episode!.Series;
            var members = episodic.Where(other => !used.Contains(other.Path) &&
                (Same(other.Episode!.Series, title) || Similarity(other.Episode!.Series + ".x", title + ".x") >= .6)).ToList();
            foreach (var m in members) used.Add(m.Path);
            var duplicateSlots = members.GroupBy(m => (m.Episode!.Season, m.Episode.Number)).Any(g => g.Count() > 1);
            if (members.Count >= 2 && !duplicateSlots)
            {
                var conf = Math.Min(1, .6 + .1 * members.Count) - (title.Length == 0 ? .1 : 0);
                result.Add(new(MediaKind.Series, title.Length > 0 ? title : SeriesTitle(Path.GetDirectoryName(file.Path) ?? "", members),
                    Ordered(members), Math.Round(conf, 2), Seasons(members)));
            }
            else foreach (var m in members) { used.Remove(m.Path); }
        }
        foreach (var file in files.Where(f => !used.Contains(f.Path)))
            result.Add(new(MediaKind.Movie, Title(file.Path), [file], file.Episode is null ? .7 : .45, 0));
        return result;
    }

    private static (MediaKind, double) Decide(List<ClassifiedFile> files, List<MediaGroup> groups)
    {
        var series = groups.Where(g => g.Kind == MediaKind.Series).ToList();
        var singles = groups.Where(g => g.Kind == MediaKind.Movie).ToList();
        if (files.Count == 1)
        {
            var f = files[0];
            // One file: a movie unless the name clearly says "episode".
            return f.Episode is null ? (MediaKind.Movie, .85) : (MediaKind.Movie, .55);
        }
        if (series.Count == 1 && singles.Count == 0)
        {
            var s = series[0];
            var conf = s.Confidence;
            // Two long "episodes" is weaker evidence (could be Part 1/2 of a movie).
            if (s.Files.Count == 2 && s.Files.All(f => f.Duration >= 70 * 60)) conf -= .2;
            return (MediaKind.Series, Math.Clamp(conf, .3, 1));
        }
        if (series.Count == 0)
        {
            var known = files.Where(f => f.Duration > 0).ToList();
            var longShare = known.Count == 0 ? .5 : known.Count(f => f.Duration >= 60 * 60) / (double)known.Count;
            var years = files.Count(f => HasYear(f.Path)) / (double)files.Count;
            var score = .45 + .3 * longShare + .25 * years;
            return score >= .6 ? (MediaKind.MovieCollection, Math.Round(score, 2)) : (MediaKind.Mixed, .5);
        }
        return (MediaKind.Mixed, .5);
    }

    private static IReadOnlyList<ClassifiedFile> Ordered(IEnumerable<ClassifiedFile> files) =>
        files.OrderBy(f => f.Episode?.Season ?? 0).ThenBy(f => f.Episode?.Number ?? 0)
            .ThenBy(f => Path.GetFileName(f.Path), StringComparer.CurrentCultureIgnoreCase).ToList();

    private static int Seasons(IEnumerable<ClassifiedFile> files) => Math.Max(1, files.Select(f => f.Episode?.Season ?? 1).Distinct().Count());

    private static string Title(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var clean = Spaces().Replace(Brackets().Replace(name, " ").Replace('.', ' ').Replace('_', ' '), " ").Trim(' ', '-');
        return clean.Length > 0 ? clean : name;
    }

    private static string SeriesTitle(string folder, IEnumerable<ClassifiedFile> files)
    {
        var named = files.Select(f => f.Episode?.Series).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
        if (named is not null) return named;
        var dir = folder;
        if (SeasonDir().IsMatch(Path.GetFileName(dir))) dir = Path.GetDirectoryName(dir) ?? dir;
        return Path.GetFileName(Path.TrimEndingDirectorySeparator(dir)) is { Length: > 0 } n ? n : dir;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|\{[^}]*\}")] private static partial Regex Brackets();
    [GeneratedRegex(@"(?i)\b(?:2160p|1440p|1080p|720p|576p|480p|4k|uhd|hdr10?|x26[45]|h\.?26[45]|hevc|avc|aac|ac3|dts|10bit|8bit|web-?dl|webrip|bluray|bdrip|hdtv|remux|dual|multi)\b")]
    private static partial Regex Noise();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"^(.+?)[ ._]+([0-9]{1,3})$")] private static partial Regex TrailingNumber();
    [GeneratedRegex(@"[0-9]+")] private static partial Regex Digits();
    [GeneratedRegex(@"(?:^|[\s.(\[_-])(?:19|20)[0-9]{2}(?:$|[\s.)\]_-])")] private static partial Regex Year();
    [GeneratedRegex(@"^(?:Season|Mùa|S)[ ._-]*[0-9]{1,3}$", RegexOptions.IgnoreCase)] private static partial Regex SeasonDir();
}

/// <summary>Ambient background preferences.</summary>
internal sealed record AmbientSettings(bool Enabled = true, string Preset = "Cân bằng", double Strength = .7, double Blur = 60,
    double Saturation = 1.15, double Spread = .07, int SmoothnessMs = 700, bool Dynamic = true, bool PowerSaving = false)
{
    public static readonly AmbientSettings Subtle = new(Preset: "Nhẹ nhàng", Strength: .4, Blur: 80, Saturation: .9, Spread: .05, SmoothnessMs: 1000);
    public static readonly AmbientSettings Balanced = new();
    public static readonly AmbientSettings Cinematic = new(Preset: "Điện ảnh", Strength: .85, Blur: 55, Saturation: 1.25, Spread: .1, SmoothnessMs: 600);
    public static readonly AmbientSettings Vivid = new(Preset: "Rực rỡ", Strength: 1, Blur: 40, Saturation: 1.6, Spread: .12, SmoothnessMs: 400);
    public static readonly AmbientSettings[] Presets = [Subtle, Balanced, Cinematic, Vivid];
}
