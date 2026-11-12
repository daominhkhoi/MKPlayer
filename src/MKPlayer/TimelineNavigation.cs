namespace MKPlayer;

internal sealed record Bookmark(string Id, string MediaId, double Seconds, string Title, string Description,
    DateTimeOffset Created, string? ThumbnailReference = null);


internal static class TimelineNavigation
{
    public static bool ValidLoop(double? start, double? end, double duration) =>
        start is double a && end is double b && SeekState.Valid(a, duration) && SeekState.Valid(b, duration) && a < b;

    public static double MarkerOffset(double seconds, double duration, double width, double thumb) =>
        SeekState.Valid(seconds, duration) ? thumb / 2 + Math.Max(0, width - thumb) * (seconds / duration) : double.NaN;
}

internal sealed record TimelineBands(double Played, double Buffered);
