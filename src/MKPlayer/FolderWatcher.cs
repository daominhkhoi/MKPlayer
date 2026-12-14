using System.IO;
using System.Windows.Threading;

namespace MKPlayer;

/// <summary>
/// Watches folders for videos being added, removed or renamed and reports each changed folder once
/// the changes settle, so a download that is still being written triggers one update, not hundreds.
/// </summary>
internal sealed class FolderWatcher : IDisposable
{
    private readonly Dictionary<string, FileSystemWatcher> watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> dirty = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer settle;
    private readonly bool recursive;
    private bool disposed;

    /// <summary>Raised on the creating thread with the watched roots that changed.</summary>
    public event Action<string[]>? Changed;

    public FolderWatcher(bool recursive, TimeSpan settleDelay)
    {
        this.recursive = recursive;
        settle = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = settleDelay };
        settle.Tick += (_, _) =>
        {
            settle.Stop();
            var roots = dirty.ToArray();
            dirty.Clear();
            if (roots.Length > 0 && !disposed) Changed?.Invoke(roots);
        };
    }

    public void Watch(IEnumerable<string> folders)
    {
        if (disposed) return;
        var wanted = folders.Where(Directory.Exists).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var gone in watchers.Keys.Where(folder => !wanted.Contains(folder)).ToArray())
        {
            watchers[gone].Dispose();
            watchers.Remove(gone);
        }
        foreach (var folder in wanted.Where(folder => !watchers.ContainsKey(folder)))
        {
            try
            {
                var watcher = new FileSystemWatcher(folder)
                {
                    IncludeSubdirectories = recursive,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite,
                    InternalBufferSize = 64 * 1024
                };
                watcher.Created += (_, e) => Touch(folder, e.FullPath);
                watcher.Deleted += (_, e) => Touch(folder, e.FullPath);
                watcher.Changed += (_, e) => Touch(folder, e.FullPath);
                // Browsers download to .crdownload/.part and rename to .mkv at the end.
                watcher.Renamed += (_, e) => { Touch(folder, e.FullPath); Touch(folder, e.OldFullPath); };
                // Buffer overflow or lost drive: refresh the whole folder.
                watcher.Error += (_, _) => Touch(folder, null);
                watcher.EnableRaisingEvents = true;
                watchers[folder] = watcher;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
        }
    }

    // Folder events count too: a "Season 2" folder moved in brings its episodes with it.
    internal static bool Relevant(string? path, bool recursive) =>
        path is null || MediaFiles.Supported(path) || (recursive && (!Path.HasExtension(path) || Directory.Exists(path)));

    private void Touch(string folder, string? path)
    {
        if (!Relevant(path, recursive)) return;
        dispatcher.BeginInvoke(() =>
        {
            if (disposed) return;
            dirty.Add(folder);
            settle.Stop();
            settle.Start();
        });
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        settle.Stop();
        foreach (var watcher in watchers.Values) watcher.Dispose();
        watchers.Clear();
        dirty.Clear();
    }
}
