using System.Globalization;
using System.IO;

namespace MKPlayer;

internal sealed record LibraryRow(LibraryCard[] Items, bool Poster);

internal sealed record LibraryCard(CatalogMedia Media, string Title, string? Series, int? Season, int? Episode,
    string Confidence, Progress? Progress, long WatchedAt, int? Order, double Threshold, bool Duplicate)
{
    public bool Finished => Progress?.Watched(Threshold) == true;
    public bool InProgress => Progress is { Position: > 0 } && !Finished && Progress.Mark >= 0;
    public double Duration => Media.Duration > 0 ? Media.Duration : Progress?.Duration ?? 0;
    public string Display => Series is null ? Title : $"Mùa {Season} · Tập {Episode} — {Title}";
    public double Fraction => Progress is { Duration: > 0 } p ? Math.Clamp(p.Position / p.Duration, 0, 1) : 0;
    public string Details => string.Join(" · ", new[]
    {
        !Media.Available ? "Tệp không khả dụng" : Finished ? "Đã xem" : InProgress ? "Đang xem" : "Chưa xem",
        Series is null ? null : $"Mùa {Season} / Tập {Episode} · {Confidence}",
        Progress is { Duration: > 0 } p ? $"{Math.Clamp(p.Position / p.Duration, 0, 1):P0}" : null,
        Duration > 0 ? SeekState.Format(Duration) : null,
        Media.Width > 0 ? $"{Media.Width}×{Media.Height}" : null,
        Media.Codec,
        Duplicate ? "Trùng dấu vân tay" : null
    }.OfType<string>());

    public static IEnumerable<LibraryCard> Query(IEnumerable<LibraryCard> source, string text, int filter, int sort,
        string? series, string? season, CancellationToken token)
    {
        bool Matches(string? value) => value is not null &&
            CultureInfo.CurrentCulture.CompareInfo.IndexOf(value, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        var filtered = source.Where(card =>
        {
            token.ThrowIfCancellationRequested();
            if (series is not null && !string.Equals(series, card.Series, StringComparison.OrdinalIgnoreCase)) return false;
            if (season is not null && season != $"Mùa {card.Season}") return false;
            if (text.Length > 0 && !Matches(card.Title) && !Matches(card.Series) && !Matches(Path.GetFileName(card.Media.Path))) return false;
            return filter switch
            {
                1 => card.WatchedAt > 0,
                2 => card.InProgress && card.Media.Available,
                3 => card.Series is null && card.InProgress,
                4 => card.Series is null && card.Finished,
                5 => card.Series is not null,
                6 => card.Media.Added > 0,
                7 => !card.Media.Available,
                _ => true
            };
        });
        var mode = sort == 0 ? filter == 1 ? 1 : filter == 6 ? 2 : filter == 5 ? 4 : 0 : sort;
        return (mode switch
        {
            1 => filtered.OrderByDescending(card => card.WatchedAt),
            2 => filtered.OrderByDescending(card => card.Media.Added),
            3 => filtered.OrderByDescending(card => card.Duration),
            4 => filtered.OrderBy(card => card.Series, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(card => card.Season).ThenBy(card => card.Episode),
            5 => filtered.OrderBy(card => card.Order ?? int.MaxValue),
            _ => filtered.OrderBy(card => card.Title, StringComparer.CurrentCultureIgnoreCase)
        }).ThenBy(card => card.Title, StringComparer.CurrentCultureIgnoreCase);
    }
}

internal enum TileKind { Movie, Series, Folder }

/// <summary>One card in the library grid: a movie, a series (episodes aggregated) or a saved folder.</summary>
internal sealed record LibraryTile(TileKind Kind, string Title, string Subtitle, string Badge, double Progress,
    LibraryCard? Sample, IReadOnlyList<LibraryCard> Items, string? Folder, double Confidence, bool Manual)
{
    public bool HasProgress => Progress > 0;
    public double ProgressWidth => Math.Round(Math.Clamp(Progress, 0, 1) * 200);
    public string Glyph => Kind switch { TileKind.Series => "", TileKind.Folder => "", _ => "" };
    public string ConfidenceText => Manual ? "Đã xác nhận" : Confidence >= .8 ? "Tin cậy cao" : Confidence >= .55 ? "Tin cậy vừa" : "Cần xác nhận";
    public bool NeedsReview => !Manual && Kind != TileKind.Folder && Confidence < .55;
    public override string ToString() => Title;
}

internal sealed record TileRow(LibraryTile[] Items, bool Poster, int Columns);
