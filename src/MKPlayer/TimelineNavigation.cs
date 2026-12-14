namespace MKPlayer;

internal sealed record Bookmark(string Id, string MediaId, double Seconds, string Title, string Description,
    DateTimeOffset Created, string? ThumbnailReference = null);


internal sealed record TimelineBands(double Played, double Buffered);
