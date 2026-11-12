using System.Globalization;
using System.IO;

namespace MKPlayer;

/// <summary>Turns indexed cards into movie / series / folder tiles using manual edits first, then the classifier.</summary>
internal static class LibraryTiles
{
    public static LibraryTile[] Build(IReadOnlyList<LibraryCard> cards, IReadOnlyDictionary<string, EpisodeEdit> edits, Preferences preferences)
    {
        var series = new Dictionary<string, (List<LibraryCard> Items, string? Folder, double Confidence, bool Manual)>(StringComparer.CurrentCultureIgnoreCase);
        var movies = new List<LibraryTile>();
        bool Edited(LibraryCard c, out EpisodeEdit edit) => edits.TryGetValue(c.Media.Path, out edit!) && edit.Metadata is not null;

        // 1) Manual corrections always win and are never overwritten by scans.
        foreach (var card in cards.Where(c => Edited(c, out _)))
        {
            Edited(card, out var edit);
            if (edit.Metadata!.Series.Length == 0) { movies.Add(Movie(card, Dir(card), 1, true)); continue; }
            Merge(series, edit.Metadata.Series, card, Dir(card), 1, true);
        }

        // 2) Automatic classification per series directory (Season NN folders roll up to their parent).
        foreach (var group in cards.Where(c => !Edited(c, out _)).GroupBy(Dir, StringComparer.OrdinalIgnoreCase))
        {
            var manual = preferences.FolderKinds.TryGetValue(group.Key, out var kind) ? kind : (MediaKind?)null;
            var byPath = group.ToDictionary(c => c.Media.Path, StringComparer.OrdinalIgnoreCase);
            var result = MediaClassifier.Classify(group.Key, group.Select(c => (c.Media.Path, c.Duration)), manual);
            foreach (var g in result.Groups)
            {
                var members = g.Files.Select(f => byPath[f.Path]).ToList();
                if (g.Kind == MediaKind.Series)
                    foreach (var card in members) Merge(series, g.Title, card, group.Key, g.Confidence, result.Manual);
                else
                    foreach (var card in members) movies.Add(Movie(card, group.Key, result.Manual ? 1 : g.Confidence, result.Manual));
            }
        }

        var tiles = new List<LibraryTile>(movies);
        foreach (var (title, value) in series)
        {
            var items = value.Items.OrderBy(c => c.Season ?? 1).ThenBy(c => c.Order ?? int.MaxValue).ThenBy(c => c.Episode ?? int.MaxValue)
                .ThenBy(c => Path.GetFileName(c.Media.Path), StringComparer.CurrentCultureIgnoreCase).ToList();
            var watched = items.Count(c => c.Finished);
            var seasons = Math.Max(1, items.Select(c => c.Season ?? 1).Distinct().Count());
            var progress = items.Count == 0 ? 0 : (watched + items.Where(c => c.InProgress).Sum(c => c.Fraction)) / items.Count;
            var sample = items.FirstOrDefault(c => c.InProgress) ?? items.FirstOrDefault(c => c.Media.Available) ?? items.FirstOrDefault();
            var missing = items.Count(c => !c.Media.Available);
            tiles.Add(new(TileKind.Series, title,
                $"{seasons} mùa · {items.Count} tập · đã xem {watched}/{items.Count}{(missing > 0 ? $" · thiếu {missing}" : "")}",
                value.Confidence < .55 && !value.Manual ? "Phim bộ · cần xác nhận" : "Phim bộ",
                progress, sample, items, value.Folder, value.Confidence, value.Manual));
        }
        foreach (var root in preferences.Folders)
        {
            var inside = cards.Where(c => InRoot(c, root)).ToList();
            tiles.Add(new(TileKind.Folder, Path.GetFileName(Path.TrimEndingDirectorySeparator(root)) is { Length: > 0 } n ? n : root,
                Directory.Exists(root) ? $"{inside.Count} video" : "Không truy cập được", "Thư mục", 0,
                inside.FirstOrDefault(c => c.Media.Available), inside, root, 1, true));
        }
        return tiles.ToArray();
    }

    private static string Dir(LibraryCard card) => MediaFiles.SeriesDirectory(card.Media.Path);

    private static LibraryTile Movie(LibraryCard card, string folder, double confidence, bool manual)
    {
        var status = !card.Media.Available ? "Tệp không khả dụng" : card.Finished ? "Đã xem" : card.InProgress ? $"Đang xem {card.Fraction:P0}" : "Chưa xem";
        var parts = new[] { card.Duration > 0 ? SeekState.Format(card.Duration) : null, status,
            card.Media.Width > 0 ? $"{card.Media.Height}p" : null }.OfType<string>();
        return new(TileKind.Movie, card.Title, string.Join(" · ", parts),
            confidence < .55 && !manual ? "Phim lẻ · cần xác nhận" : "Phim lẻ", card.Finished ? 1 : card.Fraction, card, [card], folder, confidence, manual);
    }

    private static void Merge(Dictionary<string, (List<LibraryCard> Items, string? Folder, double Confidence, bool Manual)> series,
        string title, LibraryCard card, string folder, double confidence, bool manual)
    {
        if (!series.TryGetValue(title, out var entry)) entry = ([], folder, confidence, manual);
        entry.Items.Add(card);
        series[title] = (entry.Items, entry.Folder, Math.Max(entry.Confidence, confidence), entry.Manual || manual);
    }

    public static bool InRoot(LibraryCard card, string root) =>
        string.Equals(card.Media.Root, root, StringComparison.OrdinalIgnoreCase) ||
        card.Media.Path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static string FolderSummary(IEnumerable<LibraryTile> tiles, string root)
    {
        var inside = tiles.Where(t => t.Kind != TileKind.Folder && t.Items.Any(c => InRoot(c, root))).ToList();
        var movies = inside.Count(t => t.Kind == TileKind.Movie);
        var series = inside.Count(t => t.Kind == TileKind.Series);
        return movies + series == 0 ? "chưa phân loại" : string.Join(", ", new[] { movies > 0 ? $"{movies} phim lẻ" : null, series > 0 ? $"{series} phim bộ" : null }.OfType<string>());
    }

    /// <summary>filter: 0 all, 1 movies, 2 series, 3 folders, 4 in progress, 5 watched, 6 needs review.</summary>
    public static IEnumerable<LibraryTile> Query(IEnumerable<LibraryTile> source, string text, int filter, int sort, string? root, CancellationToken token)
    {
        bool Matches(string? value) => value is not null &&
            CultureInfo.CurrentCulture.CompareInfo.IndexOf(value, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        var filtered = source.Where(tile =>
        {
            token.ThrowIfCancellationRequested();
            if (root is not null && (tile.Kind == TileKind.Folder ? !string.Equals(tile.Folder, root, StringComparison.OrdinalIgnoreCase) : !tile.Items.Any(c => InRoot(c, root)))) return false;
            if (text.Length > 0 && !Matches(tile.Title) && !tile.Items.Any(c => Matches(c.Title) || Matches(Path.GetFileName(c.Media.Path)))) return false;
            return filter switch
            {
                1 => tile.Kind == TileKind.Movie,
                2 => tile.Kind == TileKind.Series,
                3 => tile.Kind == TileKind.Folder,
                4 => tile.Kind != TileKind.Folder && tile.Items.Any(c => c.InProgress),
                5 => tile.Kind != TileKind.Folder && tile.Items.Count > 0 && tile.Items.All(c => c.Finished),
                6 => tile.NeedsReview,
                _ => tile.Kind != TileKind.Folder
            };
        });
        return (sort switch
        {
            1 => filtered.OrderByDescending(t => t.Items.Select(c => c.WatchedAt).DefaultIfEmpty().Max()),
            2 => filtered.OrderByDescending(t => t.Items.Select(c => c.Media.Added).DefaultIfEmpty().Max()),
            3 => filtered.OrderByDescending(t => t.Items.Sum(c => c.Duration)),
            _ => filtered.OrderBy(t => t.Kind == TileKind.Folder ? 1 : 0).ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase)
        }).ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase);
    }
}
