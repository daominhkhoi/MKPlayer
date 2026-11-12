using System.IO;
using System.Text.Json;

namespace MKPlayer;

/// <summary>
/// Data location for MK Player (formerly NEXUS Player).
/// New: %LOCALAPPDATA%\MKPlayer. Legacy: %LOCALAPPDATA%\NEXUSPlayer (read once, never modified).
/// Overrides: MK_DATA_DIR, or the pre-rebrand NEXUS_DATA_DIR used by existing QA scripts.
/// </summary>
internal static class AppPaths
{
    public const string FolderName = "MKPlayer";
    public const string LegacyFolderName = "NEXUSPlayer";
    private static string LocalData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string DefaultData => Path.Combine(LocalData, FolderName);
    public static string LegacyData => Path.Combine(LocalData, LegacyFolderName);

    public static string? Override =>
        Environment.GetEnvironmentVariable("MK_DATA_DIR") is { Length: > 0 } mk ? Path.GetFullPath(mk) :
        Environment.GetEnvironmentVariable("NEXUS_DATA_DIR") is { Length: > 0 } legacy ? Path.GetFullPath(legacy) : null;

    private static string? data;
    /// <summary>Resolved once per process; startup may redirect it to the legacy folder if migration fails.</summary>
    public static string Data { get => data ??= Override ?? DefaultData; set => data = value; }

    /// <summary>Message for the UI after a migration attempt (null when nothing happened).</summary>
    public static string? MigrationNotice { get; set; }
}

internal sealed record MigrationResult(string Status, IReadOnlyDictionary<string, long> Counts, string? Backup, string Message);

/// <summary>
/// One-time, non-destructive move from the NEXUS Player data folder to MK Player:
/// 1) locate legacy data, 2) back it up, 3) copy into a staging folder and validate (integrity_check + upgrade),
/// 4) verify every legacy table keeps its row count, 5) promote staging, 6) write a marker so it never repeats.
/// The legacy folder is never written to or deleted.
/// </summary>
internal static class DataMigration
{
    public const string Marker = "migration-from-nexus.json";
    private static readonly string[] Files = ["history.db", "history.db-wal", "history.db-shm", "settings.json", "diagnostics.jsonl"];

    public static MigrationResult Run(string legacy, string target)
    {
        var empty = new Dictionary<string, long>();
        if (File.Exists(Path.Combine(target, "history.db")) || File.Exists(Path.Combine(target, Marker)))
            return new("skipped", empty, null, "Đã có dữ liệu MK Player.");
        if (!File.Exists(Path.Combine(legacy, "history.db")) && !File.Exists(Path.Combine(legacy, "settings.json")))
            return new("none", empty, null, "Không có dữ liệu NEXUS Player cũ.");

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var backup = Path.Combine(target, "migration-backup", stamp);
        var staging = Path.Combine(target, ".migrating-" + stamp);
        try
        {
            Directory.CreateDirectory(backup);
            Directory.CreateDirectory(staging);
            foreach (var name in Files.Where(name => File.Exists(Path.Combine(legacy, name))))
            {
                File.Copy(Path.Combine(legacy, name), Path.Combine(backup, name));
                File.Copy(Path.Combine(legacy, name), Path.Combine(staging, name));
            }
            var counts = new Dictionary<string, long>();
            if (File.Exists(Path.Combine(staging, "history.db")))
            {
                counts = History.TableCounts(Path.Combine(backup, "history.db"));
                using (var upgraded = new History(staging))
                {
                    if (!upgraded.IntegrityOk()) throw new IOException("Cơ sở dữ liệu cũ không qua kiểm tra toàn vẹn.");
                }
                var after = History.TableCounts(Path.Combine(staging, "history.db"));
                foreach (var (table, rows) in counts)
                    if (after.GetValueOrDefault(table, -1) != rows)
                        throw new IOException($"Số bản ghi bảng {table} không khớp ({rows} → {after.GetValueOrDefault(table, -1)}).");
            }
            foreach (var file in Directory.GetFiles(staging))
                File.Move(file, Path.Combine(target, Path.GetFileName(file)));
            Directory.Delete(staging);
            File.WriteAllText(Path.Combine(target, Marker), JsonSerializer.Serialize(new
            {
                from = legacy, at = DateTimeOffset.Now, backup, counts,
                note = "Thư mục NEXUSPlayer cũ được giữ nguyên. Có thể xóa thủ công sau khi kiểm tra MK Player."
            }, new JsonSerializerOptions { WriteIndented = true }));
            return new("migrated", counts, backup, $"Đã chuyển dữ liệu NEXUS Player sang MK Player ({counts.GetValueOrDefault("profile_progress")} mục tiến độ).");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch (IOException) { }
            return new("failed", empty, backup, "Chưa chuyển được dữ liệu cũ, tạm dùng thư mục NEXUS Player. " + ex.Message);
        }
    }
}
