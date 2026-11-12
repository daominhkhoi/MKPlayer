using System.IO;
using System.Security.Cryptography;

namespace MKPlayer;

internal static class MediaIdentity
{
    private const int SampleSize = 64 * 1024;

    public static string? Sample(FileInfo file)
    {
        try
        {
            using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.Read);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var count = (int)Math.Min(stream.Length, SampleSize);
            var buffer = new byte[count];
            foreach (var offset in new[] { 0, (stream.Length - count) / 2, stream.Length - count }.Distinct())
            {
                stream.Position = offset;
                stream.ReadExactly(buffer);
                hash.AppendData(buffer);
            }
            return $"{stream.Length}:{Convert.ToHexString(hash.GetHashAndReset())}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public static Progress Resolve(FileInfo file, string? fingerprint, IReadOnlyDictionary<string, Progress> history, CatalogMedia? indexed = null, bool allowMove = true)
    {
        if (history.TryGetValue(file.FullName, out var exact) && exact.Matches(file)
            && (fingerprint is null || exact.Fingerprint is null || exact.Fingerprint == fingerprint))
            return exact with { Fingerprint = fingerprint ?? exact.Fingerprint, MediaId = exact.MediaId ?? exact.Path.ToUpperInvariant() };

        if (indexed is not null && indexed.Size == file.Length && indexed.Modified == file.LastWriteTimeUtc.Ticks &&
            (indexed.Fingerprint is null || fingerprint is null || indexed.Fingerprint == fingerprint))
            return new(file.FullName, 0, 0, 0, file.Length, file.LastWriteTimeUtc.Ticks, indexed.Id, fingerprint);

        if (allowMove && fingerprint is not null)
        {
            var matches = history.Values.Where(item => item.Fingerprint == fingerprint && item.MatchesTimestamp(file)).Take(2).ToArray();
            if (matches.Length == 1 && IsMissing(matches[0].Path))
            {
                var prior = matches[0];
                return prior with { Path = file.FullName, MediaId = prior.MediaId ?? prior.Path.ToUpperInvariant() };
            }
        }

        return new(file.FullName, 0, 0, 0, file.Length, file.LastWriteTimeUtc.Ticks, Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(FormattableString.Invariant($"{file.FullName.ToUpperInvariant()}|{file.Length}|{file.LastWriteTimeUtc.Ticks}|{fingerprint}")))), fingerprint);
    }

    private static bool MatchesTimestamp(this Progress item, FileInfo file) =>
        item.Size == file.Length && item.Modified == file.LastWriteTimeUtc.Ticks;

    private static bool IsMissing(string path)
    {
        if (!Directory.Exists(Path.GetDirectoryName(path))) return false;
        try { File.GetAttributes(path); return false; }
        catch (FileNotFoundException) { return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}


