using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MKPlayer;

internal record Progress(string Path, double Position, double Duration, int Mark, long Size, long Modified, string? MediaId = null, string? Fingerprint = null, bool Ended = false)
{
    public bool Watched(double threshold) => Mark > 0 || (Mark == 0 && (Ended ||
        SeekState.Valid(Position, Duration) && Position / Duration >= threshold));
    public bool Matches(FileInfo file) => file.Exists && Size == file.Length && Modified == file.LastWriteTimeUtc.Ticks;
}

internal sealed partial class History : IDisposable
{
    public static string Data => AppPaths.Data;
    private nint database;

    public History(string? data = null)
    {
        Directory.CreateDirectory(data ?? Data);
        try
        {
            Check(sqlite3_open_v2(Path.Combine(data ?? Data, "history.db"), out database, 6, 0));
            Check(sqlite3_busy_timeout(database, 300));
            var version = SchemaVersion();
            if (version > 5) throw new IOException("Phiên bản cơ sở dữ liệu chưa được hỗ trợ.");
            if (version == 5) return;
            Run("BEGIN IMMEDIATE");
            version = SchemaVersion();
            if (version > 5) throw new IOException("Phiên bản cơ sở dữ liệu chưa được hỗ trợ.");
            if (version < 2)
            {
                Run("""
                    CREATE TABLE IF NOT EXISTS progress (path TEXT PRIMARY KEY, payload TEXT NOT NULL, updated INTEGER NOT NULL);
                    CREATE TABLE media_progress (id TEXT PRIMARY KEY, path TEXT NOT NULL, payload TEXT NOT NULL, updated INTEGER NOT NULL);
                    CREATE INDEX media_progress_path ON media_progress(path, updated);
                    INSERT INTO media_progress SELECT path, path, payload, updated FROM progress;
                    CREATE TABLE episode_metadata (path TEXT PRIMARY KEY, payload TEXT NOT NULL);
                    CREATE TABLE user_settings (id INTEGER PRIMARY KEY CHECK(id = 1), payload TEXT NOT NULL);
                    CREATE TABLE playback_history (id INTEGER PRIMARY KEY, media_id TEXT NOT NULL, position REAL NOT NULL, ended INTEGER NOT NULL, updated INTEGER NOT NULL);
                    PRAGMA user_version=2;
                    """);
            }
            if (version < 3)
                Run("""
                    CREATE TABLE bookmarks (id TEXT PRIMARY KEY, media_id TEXT NOT NULL, seconds REAL NOT NULL CHECK(seconds >= 0), payload TEXT NOT NULL);
                    CREATE INDEX bookmarks_media_time ON bookmarks(media_id, seconds);
                    PRAGMA user_version=3;
                    """);
            if (version < 4) MigrateLibrary();
            if (version < 5) MigrateSkip();
            Run("COMMIT");
        }
        catch { Dispose(); throw; }
    }

    private int SchemaVersion()
    {
        var version = 0;
        Run("PRAGMA user_version", row => version = sqlite3_column_int(row, 0));
        return version;
    }

    public IReadOnlyList<Progress> List()
    {
        var result = new List<Progress>();
        Run($"SELECT w.payload,m.payload,w.media_id FROM profile_progress w LEFT JOIN catalog m ON m.id=w.media_id WHERE w.profile={Quote(ProfileId)} ORDER BY w.updated DESC, w.rowid DESC", row =>
        {
            if (Read<Progress>(row) is not { } item) return;
            if (Read<CatalogMedia>(row, 1) is { } media && (item.Fingerprint is null || item.Fingerprint == media.Fingerprint) &&
                item.Size == media.Size && (item.Modified != media.Modified || !string.Equals(item.Path, media.Path, StringComparison.OrdinalIgnoreCase)))
                item = item with { Path = media.Path, Size = media.Size, Modified = media.Modified, MediaId = media.Id };
            result.Add(item);
        });
        return result;
    }

    public Progress Save(Progress progress, bool manual = false, bool record = false, string? previousPath = null)
    {
        if (!SeekState.Valid(progress.Position, progress.Duration) &&
            !(progress.Position == 0 && progress.Duration == 0))
            throw new ArgumentOutOfRangeException(nameof(progress));
        var path = Quote(progress.Path.ToUpperInvariant());
        var id = Quote(progress.MediaId ?? progress.Path.ToUpperInvariant());
        var updated = DateTime.UtcNow.Ticks;
        Run("BEGIN IMMEDIATE");
        try
        {
            Progress? previous = null;
            Run($"SELECT payload FROM profile_progress WHERE profile={Quote(ProfileId)} AND media_id={id}", row => previous = Read<Progress>(row));
            if (previous is not null)
            {
                progress = manual
                    ? previous with { Path = progress.Path, Mark = progress.Mark, Fingerprint = progress.Fingerprint ?? previous.Fingerprint }
                    : progress with { Mark = previous.Mark, Ended = previous.Ended || progress.Ended };
            }
            var payload = Quote(JsonSerializer.Serialize(progress));
            Run($"INSERT INTO profile_progress VALUES ({Quote(ProfileId)},{id},{path},{payload},{updated}) ON CONFLICT(profile,media_id) DO UPDATE SET path=excluded.path, payload=excluded.payload, updated=excluded.updated");
            if (previousPath is not null && !string.Equals(previousPath, progress.Path, StringComparison.OrdinalIgnoreCase))
            {
                var oldKey = Quote(previousPath.ToUpperInvariant());
                EpisodeEdit? edit = null;
                Run($"SELECT payload FROM episode_metadata WHERE path={oldKey}", row => edit = Read<EpisodeEdit>(row));
                if (edit is not null)
                {
                    var newKey = Quote(progress.Path.ToUpperInvariant());
                    EpisodeEdit? existing = null;
                    Run($"SELECT payload FROM episode_metadata WHERE path={newKey}", row => existing = Read<EpisodeEdit>(row));
                    if (existing is null || (existing.Metadata is null && existing.Order is null && existing.Title is null))
                        SaveEpisode(progress.Path, edit);
                    Run($"DELETE FROM episode_metadata WHERE path={oldKey}");
                }
            }
            if (record)
                Run(FormattableString.Invariant($"INSERT INTO profile_events(profile,media_id,position,ended,updated) VALUES ({Quote(ProfileId)},{id},{progress.Position:R},{(progress.Ended ? 1 : 0)},{updated})"));
            Run("COMMIT");
            return progress;
        }
        catch
        {
            try { Run("ROLLBACK"); } catch (IOException) { }
            throw;
        }
    }

    public Dictionary<string, EpisodeEdit> EpisodeEdits()
    {
        var result = new Dictionary<string, EpisodeEdit>(StringComparer.OrdinalIgnoreCase);
        Run("SELECT payload,path FROM episode_metadata", row =>
        {
            if (Read<EpisodeEdit>(row) is { } edit && Marshal.PtrToStringUTF8(sqlite3_column_text(row, 1)) is { } path)
                result[edit.Path ?? path] = edit;
        });
        return result;
    }

    public void RememberEpisodes(IEnumerable<string> paths)
    {
        var inserts = paths.Select(path => $"INSERT OR IGNORE INTO episode_metadata VALUES ({Quote(path.ToUpperInvariant())},{Quote(JsonSerializer.Serialize(new EpisodeEdit(Path: path)))});");
        Run("BEGIN IMMEDIATE");
        try
        {
            Run(string.Concat(inserts));
            Run("COMMIT");
        }
        catch
        {
            try { Run("ROLLBACK"); } catch (IOException) { }
            throw;
        }
    }

    public void SaveEpisode(string path, EpisodeEdit edit) =>
        Run($"INSERT INTO episode_metadata VALUES ({Quote(path.ToUpperInvariant())},{Quote(JsonSerializer.Serialize(edit with { Path = path }))}) ON CONFLICT(path) DO UPDATE SET payload=excluded.payload");

    public IReadOnlyList<Bookmark> Bookmarks(string mediaId)
    {
        var list = new List<Bookmark>();
        Run($"SELECT payload FROM bookmarks WHERE media_id={Quote(mediaId)} ORDER BY seconds, rowid", row =>
        {
            if (Read<Bookmark>(row) is { } item) list.Add(item);
        });
        return list;
    }

    public void SaveBookmark(Bookmark bookmark, double duration)
    {
        if (!SeekState.Valid(bookmark.Seconds, duration)) throw new ArgumentOutOfRangeException(nameof(bookmark));
        Run(FormattableString.Invariant($"INSERT INTO bookmarks VALUES ({Quote(bookmark.Id)},{Quote(bookmark.MediaId)},{bookmark.Seconds:R},{Quote(JsonSerializer.Serialize(bookmark))}) ON CONFLICT(id) DO UPDATE SET seconds=excluded.seconds,payload=excluded.payload WHERE media_id=excluded.media_id"));
    }

    public void DeleteBookmark(string mediaId, string id) =>
        Run($"DELETE FROM bookmarks WHERE media_id={Quote(mediaId)} AND id={Quote(id)}");

    public Preferences? ReadSettings()
    {
        Preferences? preferences = null;
        Run("SELECT payload FROM user_settings WHERE id=1", row => preferences = Read<Preferences>(row));
        return preferences;
    }

    public void SaveSettings(Preferences preferences) =>
        Run($"INSERT INTO user_settings VALUES (1,{Quote(JsonSerializer.Serialize(preferences))}) ON CONFLICT(id) DO UPDATE SET payload=excluded.payload");

    private static T? Read<T>(nint row, int column = 0) =>
        Marshal.PtrToStringUTF8(sqlite3_column_text(row, column)) is { } value ? JsonSerializer.Deserialize<T>(value) : default;

    private static string Quote(string value) => "'" + value.Replace("'", "''") + "'";
    private void Run(string query, Action<nint>? row = null)
    {
        if (row is null) { Check(sqlite3_exec(database, query, 0, 0, 0)); return; }
        Check(sqlite3_prepare_v2(database, query, -1, out var statement, 0));
        try
        {
            int code;
            while ((code = sqlite3_step(statement)) == 100) row(statement);
            if (code != 101) Check(code);
        }
        finally { sqlite3_finalize(statement); }
    }

    private void Check(int code)
    {
        if (code != 0) throw new IOException($"SQLite ({code}): {Marshal.PtrToStringUTF8(sqlite3_errmsg(database))}");
    }

    public void Dispose()
    {
        if (database != 0) sqlite3_close(database);
        database = 0;
    }

    private const string Sqlite = "winsqlite3.dll";
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out nint db, int flags, nint vfs);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_busy_timeout(nint db, int ms);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_exec(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, nint callback, nint arg, nint error);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_prepare_v2(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out nint statement, nint tail);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_step(nint statement);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_column_int(nint statement, int index);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern nint sqlite3_column_text(nint statement, int index);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_finalize(nint statement);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern nint sqlite3_errmsg(nint db);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_close(nint db);
}

internal sealed class Preferences
{
    public TrackPreferences Tracks { get; set; } = new();
    public SkipMode SkipMode { get; set; }
    public int SeekSeconds { get; set; } = 5;
    public bool AutoResume { get; set; }
    public bool Diagnostics { get; set; }
    public bool ReduceMotion { get; set; }
    public bool MiniTopmost { get; set; }
    public string WatchProfile { get; set; } = History.DefaultProfile;
    public int ThumbnailCacheMiB { get; set; } = 12;
    public string[] Folders { get; set; } = [];
    public int NextDelay { get; set; }
    public double Volume { get; set; } = 80;
    public bool AutoNext { get; set; } = true;
    public VideoQuality Video { get; set; } = new();
    public bool Hardware { get; set; } = true;
    public double Completion { get; set; } = .95;
    // 2.1 UI/UX settings. Stored inside the existing user_settings JSON payload: no schema change needed.
    public string ThemeName { get; set; } = ThemeEngine.Presets[0].Name;
    public ThemeSpec? CustomTheme { get; set; }
    public List<ThemeSpec> SavedThemes { get; set; } = [];
    public AmbientSettings Ambient { get; set; } = AmbientSettings.Balanced;
    public string AudioPreset { get; set; } = MKPlayer.AudioPresets.Default;
    public bool FocusMode { get; set; }
    public bool SidebarOpen { get; set; } = true;
    public bool LibraryGrid { get; set; } = true;
    public bool RescanOnStart { get; set; } = true;
    public bool CheckUpdates { get; set; } = true;
    public int TooltipDelay { get; set; } = 450;
    public Dictionary<string, MediaKind> FolderKinds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, long> FolderScans { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public ThemeSpec Theme => ThemeName == ThemeEngine.CustomName && CustomTheme is not null ? CustomTheme
        : SavedThemes.FirstOrDefault(t => t.Name == ThemeName) ?? ThemeEngine.Presets.FirstOrDefault(t => t.Name == ThemeName) ?? ThemeEngine.Presets[0];
    private static string FilePath => Path.Combine(History.Data, "settings.json");
    public static Preferences Load() => File.Exists(FilePath) ? JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FilePath)) ?? new() : new();
    public void Save()
    {
        Directory.CreateDirectory(History.Data);
        File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this));
        File.Move(FilePath + ".tmp", FilePath, true);
    }
}












