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

}

