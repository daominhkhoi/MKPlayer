using System.IO;
using System.Windows;

namespace MKPlayer;

public partial class MainWindow
{
    private void ReloadWatchHistory()
    {
        if (database is null) return;
        try
        {
            var recent = database.List();
            var edits = database.EpisodeEdits();
            history.Clear();
            foreach (var item in recent) history.TryAdd(item.Path, item);
            episodeEdits.Clear();
            foreach (var edit in edits) episodeEdits[edit.Key] = edit.Value;
            catalog = database.Catalog();
            RebuildEpisodes();
            Refresh();
            RefreshHome();
        }
        catch (IOException ex) { Error("Không cập nhật được lịch sử thư viện.", ex); }
    }

    private bool SwitchWatchProfile(string id)
    {
        if (database is null) return false;
        if (database.ProfileId == id) return true;
        if (!Save(pendingEof && completionAtEof, checkpoint: true)) return false;
        var previous = preferences.WatchProfile;
        preferences.WatchProfile = id;
        try { PersistSettings(preferences); }
        catch (IOException ex)
        {
            preferences.WatchProfile = previous;
            Error("Không lưu được hồ sơ đang chọn.", ex);
            return false;
        }
        autoAdvance?.Cancel();
        ++generation;
        Release();
        current = null;
        saved = null;
        files = folderFiles = relatedFiles = [];
        playingFolder.Watch([]);
        recentView = false;
        MediaTitle.Text = "Chưa mở video";
        ApplySidebar();
        database.ProfileId = id;
        history.Clear();
        ReloadWatchHistory();
        return true;
    }
}

