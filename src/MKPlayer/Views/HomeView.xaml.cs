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

    internal sealed record HomeItem(string Path, string Title, string Series, string Remaining, string State, double Bar, bool Resume)
    {
        public override string ToString() => Title; // accessible name of list/card items
    }

    public HomeView() => InitializeComponent();

    internal void Show(IReadOnlyCollection<Progress> history, IReadOnlyDictionary<string, EpisodeEdit> edits, ISet<string> missing, Preferences preferences)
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
            Directory.Exists(f) ? (preferences.FolderScans.ContainsKey(f) ? "đã quét" : "chưa quét") : "không truy cập được", 0, false)).ToArray();
        FolderList.ItemsSource = folders;
        FoldersEmpty.Visibility = folders.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        // Recently added: unwatched items, newest first (history order is by last activity).
        var added = available.Where(p => p.Position <= 0 && p.Mark >= 0 && File.Exists(p.Path)).Take(8).Select(Item).ToArray();
        AddedList.ItemsSource = added;
        AddedSection.Visibility = added.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        var hour = DateTime.Now.Hour;
        Greeting.Text = hour < 11 ? "Chào buổi sáng" : hour < 18 ? "Chào buổi chiều" : "Chào buổi tối";
        Summary.Text = $"{history.Count:N0} video trong lịch sử · {resume.Length} đang xem dở · {preferences.Folders.Length} thư mục đã lưu"
            + (AppPaths.MigrationNotice is { } notice ? "\n" + notice : "");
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
