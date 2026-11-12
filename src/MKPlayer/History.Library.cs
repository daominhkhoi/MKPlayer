using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MKPlayer;

internal sealed record WatchProfile(string Id, string Name, string Icon)
{
    public string Label => $"{Icon} {Name}";
    public override string ToString() => Label;
}

internal sealed record CatalogMedia(string Id, string Root, string Path, long Size, long Modified, string? Fingerprint,
    long Added, bool Available, double Duration = 0, int Width = 0, int Height = 0, string? Codec = null,
    string? Poster = null, MediaFiles.EpisodeNumber? Inferred = null);

internal sealed partial class History
{
    public const string DefaultProfile = "default";
    public string ProfileId { get; set; } = DefaultProfile;

    private void MigrateLibrary() => Run("""
        CREATE TABLE profiles (id TEXT PRIMARY KEY, payload TEXT NOT NULL);
        INSERT INTO profiles VALUES ('default','{"Id":"default","Name":"Mặc định","Icon":"●"}');
        CREATE TABLE profile_progress (profile TEXT NOT NULL, media_id TEXT NOT NULL, path TEXT NOT NULL, payload TEXT NOT NULL,
            updated INTEGER NOT NULL, PRIMARY KEY(profile,media_id));
        CREATE INDEX profile_recent ON profile_progress(profile,updated DESC);
        INSERT INTO profile_progress SELECT 'default',id,path,payload,updated FROM media_progress;
        CREATE TABLE profile_events (id INTEGER PRIMARY KEY, profile TEXT NOT NULL, media_id TEXT NOT NULL,
            position REAL NOT NULL, ended INTEGER NOT NULL, updated INTEGER NOT NULL);
        CREATE INDEX profile_event_recent ON profile_events(profile,updated DESC);
        INSERT INTO profile_events SELECT id,'default',media_id,position,ended,updated FROM playback_history;
        CREATE TABLE catalog (id TEXT PRIMARY KEY, root TEXT NOT NULL, path TEXT NOT NULL, payload TEXT NOT NULL);
        CREATE INDEX catalog_root ON catalog(root);
        CREATE INDEX catalog_path ON catalog(path);
        PRAGMA user_version=4;
        """);

    public IReadOnlyList<WatchProfile> Profiles()
    {
        var result = new List<WatchProfile>();
        Run("SELECT payload FROM profiles ORDER BY rowid", row =>
        {
            if (Read<WatchProfile>(row) is { } profile) result.Add(profile);
        });
        return result;
    }

    public void SaveProfile(WatchProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.Name)) throw new ArgumentException("Tên hồ sơ không hợp lệ.");
        Run($"INSERT INTO profiles VALUES ({Quote(profile.Id)},{Quote(JsonSerializer.Serialize(profile))}) ON CONFLICT(id) DO UPDATE SET payload=excluded.payload");
    }

    public List<CatalogMedia> Catalog()
    {
        var result = new List<CatalogMedia>();
        Run("SELECT payload FROM catalog", row =>
        {
            if (Read<CatalogMedia>(row) is { } media) result.Add(media);
        });
        return result;
    }

    public CatalogMedia? Indexed(string path)
    {
        CatalogMedia? result = null;
        Run($"SELECT payload FROM catalog WHERE path={Quote(path.ToUpperInvariant())} ORDER BY rowid DESC LIMIT 1", row => result = Read<CatalogMedia>(row));
        return result;
    }

    public void RecordOpened(Progress media, double duration)
    {
        if (media.MediaId is not { } id) return;
        Run("BEGIN IMMEDIATE");
        try
        {
            if (Indexed(media.Path) is not { } item || item.Id != id)
                SaveCatalogItem(new(id, "", media.Path, media.Size, media.Modified, media.Fingerprint, 0, true,
                    double.IsFinite(duration) && duration > 0 ? duration : 0, Inferred: MediaFiles.Parse(media.Path)));
            else if (item.Duration <= 0 && double.IsFinite(duration) && duration > 0)
                SaveCatalogItem(item with { Duration = duration });
            Run($"INSERT INTO profile_events(profile,media_id,position,ended,updated) VALUES ({Quote(ProfileId)},{Quote(id)},0,0,{DateTime.UtcNow.Ticks})");
            Run("COMMIT");
        }
        catch
        {
            try { Run("ROLLBACK"); } catch (IOException) { }
            throw;
        }
    }
    public Dictionary<string, long> LastWatched()
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        var profile = Quote(ProfileId);
        Run($"SELECT media_id,MAX(updated) FROM (SELECT media_id,updated FROM profile_progress WHERE profile={profile} UNION ALL SELECT media_id,updated FROM profile_events WHERE profile={profile}) GROUP BY media_id", row =>
        {
            if (Marshal.PtrToStringUTF8(sqlite3_column_text(row, 0)) is { } id)
                result[id] = sqlite3_column_int64(row, 1);
        });
        return result;
    }

    public List<Progress> IdentityHistory()
    {
        var result = new List<Progress>();
        Run("SELECT payload,media_id FROM profile_progress GROUP BY media_id", row =>
        {
            if (Read<Progress>(row) is { } item && Marshal.PtrToStringUTF8(sqlite3_column_text(row, 1)) is { } id)
                result.Add(item with { MediaId = id });
        });
        return result;
    }

    public void SaveCatalog(IEnumerable<CatalogMedia> items, CancellationToken token)
    {
        foreach (var batch in items.Chunk(100))
        {
            token.ThrowIfCancellationRequested();
            Run("BEGIN IMMEDIATE");
            try
            {
                foreach (var item in batch)
                {
                    token.ThrowIfCancellationRequested();
                    SaveCatalogItem(item);
                }
                Run("COMMIT");
            }
            catch
            {
                try { Run("ROLLBACK"); } catch (IOException) { }
                throw;
            }
        }
    }

    private void SaveCatalogItem(CatalogMedia item)
    {
        var id = Quote(item.Id);
        var path = Quote(item.Path.ToUpperInvariant());
        Run($"INSERT INTO catalog VALUES ({id},{Quote(item.Root.ToUpperInvariant())},{path},{Quote(JsonSerializer.Serialize(item))}) ON CONFLICT(id) DO UPDATE SET root=excluded.root,path=excluded.path,payload=excluded.payload");
    }

    public void SaveEpisodeBatch(IEnumerable<(string Path, EpisodeEdit Edit)> edits)
    {
        Run("BEGIN IMMEDIATE");
        try
        {
            foreach (var edit in edits) SaveEpisode(edit.Path, edit.Edit);
            Run("COMMIT");
        }
        catch
        {
            try { Run("ROLLBACK"); } catch (IOException) { }
            throw;
        }
    }
    public void Relink(CatalogMedia old, CatalogMedia candidate)
    {
        if (old.Available || old.Fingerprint is null || old.Size != candidate.Size || old.Fingerprint != candidate.Fingerprint)
            throw new IOException("Dấu vân tay tệp không khớp.");
        var file = new FileInfo(candidate.Path);
        if (File.Exists(old.Path) || !file.Exists || file.Length != old.Size || MediaIdentity.Sample(file) != old.Fingerprint)
            throw new IOException("Tệp nguồn hoặc tệp đích đã thay đổi trong lúc chọn.");
        candidate = candidate with { Modified = file.LastWriteTimeUtc.Ticks };
        Run("BEGIN IMMEDIATE");
        try
        {
            if (Indexed(candidate.Path) is { } indexed && indexed.Id != old.Id)
            {
                var occupied = false;
                var candidateId = Quote(indexed.Id);
                Run($"SELECT 1 FROM profile_progress WHERE media_id={candidateId} UNION SELECT 1 FROM bookmarks WHERE media_id={candidateId}", _ => occupied = true);
                if (occupied || indexed.Fingerprint != old.Fingerprint)
                    throw new IOException("Đường dẫn đích đã thuộc một video khác có dữ liệu xem.");
                Run($"DELETE FROM catalog WHERE id={candidateId}");
            }
            SaveCatalogItem(old with { Root = candidate.Root, Path = candidate.Path, Modified = candidate.Modified, Available = true });
            EpisodeEdit? edit = null;
            Run($"SELECT payload FROM episode_metadata WHERE path={Quote(old.Path.ToUpperInvariant())}", row => edit = Read<EpisodeEdit>(row));
            if (edit is not null) SaveEpisode(candidate.Path, edit);
            Run("COMMIT");
        }
        catch
        {
            try { Run("ROLLBACK"); } catch (IOException) { }
            throw;
        }
    }

    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)]
    private static extern long sqlite3_column_int64(nint db, int index);
}





