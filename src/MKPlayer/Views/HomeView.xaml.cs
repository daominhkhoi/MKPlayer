using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MKPlayer;

/// <summary>Home dashboard: continue watching, recent, series in progress, saved folders, recently added.</summary>
public partial class HomeView : UserControl
{
    internal event Action? OpenVideoRequested, OpenFolderRequested, AddFolderRequested;
    internal event Func<string, bool?, Task>? PlayRequested;
    internal event Action<string>? OpenFolderInLibrary;

    internal sealed record HomeItem(string Path, string Title, string Series, string Remaining, string State, double Bar, bool Resume,
        CatalogMedia? Art = null, bool Folder = false)
    {
        public override string ToString() => Title; // accessible name of list/card items
    }

    internal ThumbnailCache? Thumbnails { get; set; }
    internal event Action? UpdateRequested, UpdateNotesRequested;

    internal void ShowUpdate(UpdateInfo? info, string? progress = null)
    {
        UpdateBanner.Visibility = info is null ? Visibility.Collapsed : Visibility.Visible;
        if (info is null) return;
        UpdateTitle.Text = $"Có bản mới: MK Player {info.Version.ToString(3)}";
        UpdateDetail.Text = progress ?? $"Bạn đang dùng {Updater.Current.ToString(3)} · tải {info.Size / 1048576.0:0} MB · giữ nguyên thư viện và tiến độ xem";
        UpdateButton.IsEnabled = progress is null;
    }

    private void UpdateClicked(object sender, RoutedEventArgs e) => UpdateRequested?.Invoke();
    private void UpdateNotesClicked(object sender, RoutedEventArgs e) => UpdateNotesRequested?.Invoke();

    public HomeView() => InitializeComponent();

    internal void Show(IReadOnlyCollection<Progress> history, IReadOnlyList<CatalogMedia> catalog, IReadOnlyDictionary<string, EpisodeEdit> edits,
        ISet<string> missing, Preferences preferences)
    {
        var threshold = preferences.Completion;
        HomeItem Item(Progress p)
        {
            var meta = MediaFiles.Metadata(p.Path, edits);
            var title = edits.GetValueOrDefault(p.Path)?.Title ?? Path.GetFileNameWithoutExtension(p.Path);
            var fraction = SeekState.Valid(p.Position, p.Duration) ? Math.Clamp(p.Position / p.Duration, 0, 1) : 0;
            var series = meta is { Series.Length: > 0 } ? $"{meta.Series} · Mùa {meta.Season} · Tập {meta.Number}" : "Phim lẻ";
            var remaining = p.Duration > 0 ? $"{fraction:P0} · còn {SeekState.Format(Math.Max(0, p.Duration - p.Position))}" : "";
            var state = missing.Contains(p.Path) || !File.Exists(p.Path) ? "Tệp không khả dụng" : p.Watched(threshold) ? "Đã xem" : fraction > 0 ? $"{fraction:P0}" : "Chưa xem";
            return new(p.Path, title, series, remaining, state, Math.Round(fraction * 270), fraction > 0 && !p.Watched(threshold));
        }
        var available = history.Where(p => !missing.Contains(p.Path)).ToList();
        var resume = available.Where(p => p.Position > 0 && p.Position < p.Duration && !p.Watched(threshold) && File.Exists(p.Path)).Take(6).Select(Item).ToArray();
        ContinueList.ItemsSource = resume;
        ContinueSection.Visibility = resume.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        var recent = history.Take(12).Select(Item).ToArray();
        RecentList.ItemsSource = recent;
        RecentEmpty.Visibility = recent.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var series = resume.Where(i => !i.Series.StartsWith("Phim lẻ", StringComparison.Ordinal))
            .Select(i => i with { Series = i.Series.Split(" · ")[0] }).DistinctBy(i => i.Series).Take(5).ToArray();
        SeriesList.ItemsSource = series;
        SeriesEmpty.Visibility = series.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var folders = preferences.Folders.Reverse().Take(6).Select(f => new HomeItem(f, Path.GetFileName(Path.TrimEndingDirectorySeparator(f)) is { Length: > 0 } n ? n : f, f, "",
            FolderState(f, catalog, preferences), 0, false, Artwork.Sample(catalog, f), Folder: true)).ToArray();
        FolderList.ItemsSource = folders;
        FoldersEmpty.Visibility = folders.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        // Recently added: newest files found in saved folders that have not been started yet.
        var byPath = history.GroupBy(p => p.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var added = RecentlyAdded(catalog, byPath, preferences.Folders).Where(c => File.Exists(c.Path)).Take(8)
            .Select(c => Item(byPath.GetValueOrDefault(c.Path) ?? new Progress(c.Path, 0, c.Duration, 0, c.Size, c.Modified, c.Id)) with { Art = c }).ToArray();
        AddedList.ItemsSource = added;
        AddedSection.Visibility = added.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        var hour = DateTime.Now.Hour;
        Greeting.Text = hour < 11 ? "Chào buổi sáng" : hour < 18 ? "Chào buổi chiều" : "Chào buổi tối";
        Summary.Text = $"{history.Count:N0} video trong lịch sử · {resume.Length} đang xem dở · {preferences.Folders.Length} thư mục đã lưu"
            + (AppPaths.MigrationNotice is { } notice ? "\n" + notice : "");
    }

    internal static IEnumerable<CatalogMedia> RecentlyAdded(IEnumerable<CatalogMedia> catalog, IReadOnlyDictionary<string, Progress> history, IEnumerable<string> roots)
    {
        var saved = roots.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return catalog.Where(c => c.Available && saved.Contains(c.Root) &&
                !(history.TryGetValue(c.Path, out var p) && (p.Position > 0 || p.Mark != 0 || p.Ended)))
            .OrderByDescending(c => c.Added);
    }

    internal static string FolderState(string root, IEnumerable<CatalogMedia> catalog, Preferences preferences)
    {
        if (!Directory.Exists(root)) return "không truy cập được";
        if (!preferences.FolderScans.TryGetValue(root, out var ticks)) return "chưa quét";
        var count = catalog.Count(c => c.Available && string.Equals(c.Root, root, StringComparison.OrdinalIgnoreCase));
        return $"{count:N0} video · quét {new DateTime(ticks, DateTimeKind.Utc).ToLocalTime():dd/MM HH:mm}";
    }

    private async void ArtLoaded(object sender, RoutedEventArgs e)
    {
        var image = (System.Windows.Controls.Image)sender;
        if (Thumbnails is null || image.DataContext is not HomeItem item) return;
        image.Source = null;
        try
        {
            var load = item.Folder ? Artwork.ForFolder(item.Path, item.Art, Thumbnails, CancellationToken.None)
                : item.Art is { } media ? Artwork.ForMedia(media, Thumbnails, CancellationToken.None) : null;
            if (load is null) return;
            var frame = await load;
            if (image.DataContext == item) image.Source = frame; // the template may have been recycled meanwhile
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException or
            NotSupportedException or FormatException or System.ComponentModel.Win32Exception) { }
    }

    private void OpenVideo(object sender, RoutedEventArgs e) => OpenVideoRequested?.Invoke();
    private void OpenFolder(object sender, RoutedEventArgs e) => OpenFolderRequested?.Invoke();
    private void AddFolder(object sender, RoutedEventArgs e) => AddFolderRequested?.Invoke();

    private async void Resume(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is HomeItem item && PlayRequested is not null)
            await PlayRequested(item.Path, item.Resume ? false : null);
    }

    private async void RecentOpen(object sender, MouseButtonEventArgs e)
    {
        if (RecentList.SelectedItem is HomeItem item && PlayRequested is not null) await PlayRequested(item.Path, null);
    }

    private void RecentKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        RecentOpen(sender, null!);
        e.Handled = true;
    }

    private void FolderClicked(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is HomeItem item) OpenFolderInLibrary?.Invoke(item.Path);
    }
}
