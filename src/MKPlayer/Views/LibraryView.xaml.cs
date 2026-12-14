using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;

namespace MKPlayer;

/// <summary>Library page: persistent folder tree (left), movies/series/folder collections (center), details (right).</summary>
public partial class LibraryView : UserControl
{
    private History? database;
    private Preferences preferences = new();
    private ThumbnailCache? thumbnails;
    private Func<string, bool>? switchProfile;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? scan, query;
    private FolderWatcher? watcher;
    private readonly HashSet<string> queuedRoots = new(StringComparer.OrdinalIgnoreCase);
    private LibraryCard[] cards = [];
    private LibraryTile[] tiles = [];
    private LibraryTile? selected;
    private bool initialized, refreshing, disposed;
    private const string AllFolders = "";

    internal event Func<string, Task>? PlayRequested;
    internal event Action? LibraryChanged;

    internal sealed record FolderEntry(string Path, string Name, string Detail, string Glyph, CatalogMedia? Sample = null);

    public LibraryView()
    {
        InitializeComponent();
        SortPicker.ItemsSource = new[] { "Tên", "Xem gần nhất", "Mới thêm", "Thời lượng" };
        SortPicker.SelectedIndex = 0;
        SizeChanged += (_, e) => { if (Math.Abs(e.PreviousSize.Width - e.NewSize.Width) > 40) Rebuild(); };
        Unloaded += (_, _) => { };
        Dispatcher.ShutdownStarted += (_, _) => { disposed = true; lifetime.Cancel(); scan?.Cancel(); query?.Cancel(); watcher?.Dispose(); };
    }

    internal void Attach(History history, Preferences prefs, ThumbnailCache cache, Func<string, bool> profileSwitch)
    {
        database = history;
        preferences = prefs;
        thumbnails = cache;
        switchProfile = profileSwitch;
        refreshing = true;
        (prefs.LibraryGrid ? GridMode : ListMode).IsChecked = true;
        refreshing = false;
        LoadProfiles();
        watcher = new FolderWatcher(recursive: true, TimeSpan.FromSeconds(3));
        watcher.Changed += roots => _ = Scan(roots);
        watcher.Watch(prefs.Folders);
        initialized = true;
    }

    internal async void OnShown()
    {
        if (!initialized) return;
        await Reload();
        // Incremental: unchanged files are skipped, so this only picks up new or changed videos.
        await Scan(preferences.Folders);
    }

    internal void AddFolder() => AddFolderClicked(this, new RoutedEventArgs());

    /// <summary>Saves the folder in the library (if needed), selects it and scans it, subfolders included.</summary>
    internal async Task OpenFolder(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Register(path)) return;
        RefreshFolders();
        SelectFolder(path);
        await Scan([path]);
    }

    internal void SelectFolder(string folder)
    {
        if (Folders.ItemsSource is IEnumerable<FolderEntry> entries)
            Folders.SelectedItem = entries.FirstOrDefault(entry => Same(entry.Path, folder));
    }

    internal async void ScanAllInBackground()
    {
        if (preferences.Folders.Length > 0) await Scan(preferences.Folders);
    }

    // ---------------- data ----------------
    private void LoadProfiles()
    {
        if (database is null) return;
        var previous = refreshing;
        refreshing = true;
        var profiles = database.Profiles();
        ProfilePicker.ItemsSource = profiles;
        ProfilePicker.SelectedItem = profiles.FirstOrDefault(item => item.Id == database.ProfileId);
        refreshing = previous;
    }

    private async Task Reload()
    {
        if (database is null) return;
        try
        {
            var profile = database.ProfileId;
            var roots = preferences.Folders.ToArray();
            var threshold = preferences.Completion;
            var token = lifetime.Token;
            var snapshot = await Task.Run(() =>
            {
                using var read = new History { ProfileId = profile };
                var progress = read.List();
                var watch = progress.GroupBy(p => p.MediaId ?? p.Path.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First());
                var times = read.LastWatched();
                var edits = read.EpisodeEdits();
                var items = read.Catalog();
                var ids = items.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
                foreach (var item in progress)
                {
                    var id = item.MediaId ?? item.Path.ToUpperInvariant();
                    if (ids.Add(id)) items.Add(new(id, "", item.Path, item.Size, item.Modified, item.Fingerprint, 0, File.Exists(item.Path), item.Duration));
                }
                var registered = roots.ToHashSet(StringComparer.OrdinalIgnoreCase);
                var offline = roots.Where(root => !Directory.Exists(root)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var visible = items.Where(item => item.Root.Length == 0 || registered.Contains(item.Root) || watch.ContainsKey(item.Id) || times.ContainsKey(item.Id)).ToArray();
                var duplicates = visible.Where(item => item.Available && item.Fingerprint is not null).GroupBy(item => item.Fingerprint!)
                    .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
                return (visible.Select(item =>
                {
                    token.ThrowIfCancellationRequested();
                    var saved = watch.GetValueOrDefault(item.Id);
                    var entry = item.Available && (offline.Contains(item.Root) || (item.Root.Length == 0 && !File.Exists(item.Path))) ? item with { Available = false } : item;
                    var group = LibraryIndexer.Group(item, edits);
                    return new LibraryCard(entry, edits.GetValueOrDefault(item.Path)?.Title ?? Path.GetFileNameWithoutExtension(item.Path),
                        group.Series, group.Season, group.Episode, group.Confidence, saved, times.GetValueOrDefault(item.Id),
                        edits.GetValueOrDefault(item.Path)?.Order, threshold, item.Fingerprint is not null && duplicates.Contains(item.Fingerprint));
                }).ToArray(), edits);
            }, token);
            if (disposed || database.ProfileId != profile) return;
            cards = snapshot.Item1;
            tiles = LibraryTiles.Build(cards, snapshot.edits, preferences);
            RefreshFolders();
            Rebuild();
            if (selected is not null) ShowDetails(tiles.FirstOrDefault(t => t.Kind == selected.Kind && t.Title == selected.Title && t.Folder == selected.Folder));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { if (!disposed) ScanStatus.Text = $"Không đọc được thư viện. {ex.Message}"; }
    }

    private void RefreshFolders()
    {
        var previous = (Folders.SelectedItem as FolderEntry)?.Path;
        var entries = new List<FolderEntry> { new(AllFolders, "Tất cả video", $"{cards.Length:N0} video · {cards.Count(c => !c.Media.Available):N0} không khả dụng", "") };
        foreach (var root in preferences.Folders)
        {
            var inside = cards.Where(c => Same(c.Media.Root, root)).ToArray();
            var online = Directory.Exists(root);
            var scanned = preferences.FolderScans.TryGetValue(root, out var ticks) ? new DateTime(ticks, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM HH:mm") : "chưa quét";
            var kind = LibraryTiles.FolderSummary(tiles, root);
            entries.Add(new(root, Path.GetFileName(Path.TrimEndingDirectorySeparator(root)) is { Length: > 0 } n ? n : root,
                online ? $"{inside.Length:N0} video · {kind} · quét {scanned}" : "⚠ Không truy cập được (ổ rời/đã chuyển) · dữ liệu được giữ",
                online ? "" : "", Artwork.Sample(inside.Select(c => c.Media), root)));
        }
        refreshing = true;
        Folders.ItemsSource = entries;
        Folders.SelectedItem = entries.FirstOrDefault(e => e.Path == previous) ?? entries[0];
        refreshing = false;
        UpdateFolderActions();
    }

    private void UpdateFolderActions()
    {
        var root = SelectedRoot;
        FolderActions.Visibility = root is null ? Visibility.Collapsed : Visibility.Visible;
        // Reconnecting only makes sense when the saved folder can no longer be found.
        ReconnectButton.Visibility = root is not null && !Directory.Exists(root) ? Visibility.Visible : Visibility.Collapsed;
        ScanButton.Content = root is null ? "Quét lại tất cả" : "Quét lại thư mục này";
    }

    private string? SelectedRoot => Folders.SelectedItem is FolderEntry { Path.Length: > 0 } entry ? entry.Path : null;

    private void FolderChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateFolderActions();
        if (!refreshing) Rebuild();
    }

    private void FilterChanged(object sender, RoutedEventArgs e) => Rebuild();

    private void ViewChanged(object sender, RoutedEventArgs e)
    {
        if (refreshing || !initialized) return;
        preferences.LibraryGrid = GridMode.IsChecked == true;
        TrySave();
        Rebuild();
    }

    private int FilterIndex => Segments.Children.OfType<RadioButton>().ToList().FindIndex(r => r.IsChecked == true);

    private async void Rebuild()
    {
        if (!initialized || refreshing || disposed) return;
        query?.Cancel();
        using var work = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        query = work;
        var text = Query.Text.Trim();
        var filter = FilterIndex;
        var sort = SortPicker.SelectedIndex;
        var root = SelectedRoot;
        var poster = GridMode.IsChecked == true;
        var columns = poster ? Math.Clamp((int)(Math.Max(300, ActualWidth - 640) / 210), 2, 6) : 1;
        var source = tiles;
        Heading.Text = root is null ? "Thư viện" : Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
        try
        {
            await Task.Delay(80, work.Token);
            var result = await Task.Run(() => LibraryTiles.Query(source, text, filter, sort, root, work.Token)
                .Chunk(columns).Select(chunk => new TileRow(chunk, poster, columns)).ToArray(), work.Token);
            if (query != work || disposed) return;
            Results.ItemsSource = result;
            EmptyState.Visibility = result.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var empty = preferences.Folders.Length == 0 && cards.Length == 0;
            EmptyText.Text = empty ? "Thư viện đang trống" : "Không có mục phù hợp";
            EmptyHint.Text = empty ? "Thêm thư mục chứa phim. MK Player sẽ tự nhận diện phim lẻ, phim bộ và nhóm các tập."
                : "Thử bỏ bộ lọc, đổi từ khóa tìm kiếm hoặc chọn \"Tất cả video\" bên trái.";
            EmptyAdd.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (OperationCanceledException) { }
        finally { if (query == work) query = null; }
    }

    // ---------------- folders ----------------
    private async void AddFolderClicked(object sender, RoutedEventArgs e)
    {
        if (PickFolder() is { } path) await OpenFolder(path);
    }

    private async void ScanSelected(object sender, RoutedEventArgs e) => await Scan(SelectedRoot is { } root ? [root] : preferences.Folders);
    private void CancelScan(object sender, RoutedEventArgs e) => scan?.Cancel();

    private void OpenInExplorer(object sender, RoutedEventArgs e)
    {
        if (SelectedRoot is not { } root) return;
        if (!Directory.Exists(root)) { ScanStatus.Text = "Thư mục hiện không truy cập được."; return; }
        try { Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { root }, UseShellExecute = false }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { ScanStatus.Text = ex.Message; }
    }

    private async void RemoveFolder(object sender, RoutedEventArgs e)
    {
        if (SelectedRoot is not { } root) return;
        if (!Confirm($"Gỡ \"{root}\" khỏi thư viện?\n\nVideo trên máy KHÔNG bị xóa. Lịch sử xem và tiến độ vẫn được giữ.")) return;
        preferences.FolderKinds.Remove(root);
        preferences.FolderScans.Remove(root);
        if (SetFolders(preferences.Folders.Where(path => !Same(path, root)).ToArray())) await Reload();
        LibraryChanged?.Invoke();
    }

    private async void ReconnectFolder(object sender, RoutedEventArgs e) { if (SelectedRoot is { } root) await Reconnect(root); }

    private string? PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Chọn thư mục video" };
        return dialog.ShowDialog(Window.GetWindow(this)) == true ? Path.TrimEndingDirectorySeparator(dialog.FolderName) : null;
    }

    private bool Register(string path) => preferences.Folders.Contains(path, StringComparer.OrdinalIgnoreCase) || SetFolders([.. preferences.Folders, path]);

    private bool SetFolders(string[] folders)
    {
        var previous = preferences.Folders;
        preferences.Folders = folders;
        if (TrySave()) { watcher?.Watch(folders); return true; }
        preferences.Folders = previous;
        return false;
    }

    private bool TrySave()
    {
        try { database?.SaveSettings(preferences); return true; }
        catch (IOException ex) { ScanStatus.Text = ex.Message; return false; }
    }

    private async Task Scan(string[] roots)
    {
        if (roots.Length == 0 || database is null) return;
        if (scan is not null) { queuedRoots.UnionWith(roots); return; } // run after the current scan, never drop it
        using var work = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        scan = work;
        ScanStatus.Text = "Đang quét…";
        ScanProgress.Visibility = CancelScanButton.Visibility = Visibility.Visible;
        ScanButton.IsEnabled = false;
        try
        {
            IProgress<int> progress = new System.Progress<int>(count => { if (scan == work && !disposed) ScanStatus.Text = $"Đang quét · {count:N0} video"; });
            var summary = await Task.Run(() =>
            {
                using var write = new History();
                var total = new IndexReport(0, 0, 0, 0);
                foreach (var root in roots)
                {
                    if (!Directory.Exists(root)) { total = total with { Errors = total.Errors + 1 }; continue; }
                    // One folder at a time, one file at a time: bounded disk load.
                    var report = LibraryIndexer.Scan(write, root, work.Token, progress.Report);
                    total = new(total.Seen + report.Seen, total.Updated + report.Updated, total.Missing + report.Missing, total.Errors + report.Errors);
                }
                return total;
            }, work.Token);
            foreach (var root in roots.Where(Directory.Exists)) preferences.FolderScans[root] = DateTime.UtcNow.Ticks;
            TrySave();
            if (!disposed) ScanStatus.Text = $"{summary.Seen:N0} video · {summary.Updated:N0} cập nhật · {summary.Missing:N0} thiếu · {summary.Errors:N0} lỗi truy cập";
        }
        catch (OperationCanceledException) { if (!disposed) ScanStatus.Text = "Đã hủy quét. Các lô đã ghi vẫn được giữ."; }
        catch (IOException ex) { if (!disposed) ScanStatus.Text = $"Không thể quét. {ex.Message}"; }
        finally
        {
            if (scan == work) scan = null;
            if (!disposed)
            {
                ScanProgress.Visibility = CancelScanButton.Visibility = Visibility.Collapsed;
                ScanButton.IsEnabled = true;
            }
        }
        if (!disposed) { await Reload(); LibraryChanged?.Invoke(); }
        if (!disposed && scan is null && queuedRoots.Count > 0)
        {
            var next = queuedRoots.ToArray();
            queuedRoots.Clear();
            await Scan(next);
        }
    }

    private async Task Reconnect(string oldRoot)
    {
        if (scan is not null || Directory.Exists(oldRoot)) { ScanStatus.Text = "Thư mục cũ vẫn truy cập được hoặc đang quét."; return; }
        var newRoot = PickFolder();
        if (newRoot is null || Same(oldRoot, newRoot) || !Register(newRoot)) return;
        await Scan([oldRoot, newRoot]);
        if (disposed) return;
        var old = cards.Where(card => Same(card.Media.Root, oldRoot) && !card.Media.Available && card.Media.Fingerprint is not null).Select(card => card.Media).ToArray();
        var candidates = cards.Where(card => Same(card.Media.Root, newRoot) && card.Media.Available && card.Media.Fingerprint is not null)
            .GroupBy(card => card.Media.Fingerprint!).ToDictionary(group => group.Key, group => group.ToArray());
        var pairs = old.GroupBy(item => item.Fingerprint!).Where(group => group.Count() == 1 && candidates.TryGetValue(group.Key, out var targets) && targets.Length == 1)
            .Select(group => (Old: group.Single(), Target: candidates[group.Key][0].Media)).ToArray();
        if (pairs.Length == 0) { ScanStatus.Text = "Không có cặp khớp duy nhất. Có thể tìm lại từng tệp."; return; }
        if (!Confirm($"Tìm thấy {pairs.Length} cặp khớp duy nhất. Liên kết lại?")) return;
        var token = lifetime.Token;
        try
        {
            var moved = await Task.Run(() =>
            {
                using var write = new History();
                var count = 0;
                foreach (var pair in pairs)
                {
                    token.ThrowIfCancellationRequested();
                    try { write.Relink(pair.Old, pair.Target); count++; } catch (IOException) { }
                }
                return count;
            }, token);
            if (!disposed) ScanStatus.Text = $"Đã liên kết {moved}/{pairs.Length} video. Trường hợp còn lại cần chọn riêng.";
        }
        catch (OperationCanceledException) { return; }
        catch (IOException ex) { if (!disposed) ScanStatus.Text = ex.Message; }
        await Reload();
    }

    // ---------------- profiles ----------------
    private async void ProfileChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || refreshing || ProfilePicker.SelectedItem is not WatchProfile profile || switchProfile is null) return;
        if (!switchProfile(profile.Id)) { LoadProfiles(); return; }
        await Reload();
    }

    private async void NewProfile(object sender, RoutedEventArgs e)
    {
        if (database is null || switchProfile is null) return;
        var values = Ask("Hồ sơ mới", ("Tên hiển thị", ""), ("Biểu tượng (một ký tự)", "●"));
        if (values is null || string.IsNullOrWhiteSpace(values[0])) return;
        try
        {
            var profile = new WatchProfile(Guid.NewGuid().ToString("N"), values[0], string.IsNullOrWhiteSpace(values[1]) ? "●" : values[1]);
            database.SaveProfile(profile);
            switchProfile(profile.Id);
            LoadProfiles();
            await Reload();
        }
        catch (IOException ex) { ScanStatus.Text = ex.Message; }
    }

    // ---------------- tiles ----------------
    private static LibraryTile? TileOf(object sender) => (sender as FrameworkElement)?.DataContext as LibraryTile;

    private void TileClicked(object sender, RoutedEventArgs e)
    {
        if (TileOf(sender) is not { } tile) return;
        if (tile.Kind == TileKind.Folder) { SelectFolder(tile.Folder!); return; }
        ShowDetails(tile);
    }

    private async void TilePlay(object sender, RoutedEventArgs e)
    {
        e.Handled = true; // do not also open details
        if (TileOf(sender) is { Kind: not TileKind.Folder } tile) await PlayTile(tile);
    }

    private async void TileDoubleClicked(object sender, MouseButtonEventArgs e)
    {
        if (TileOf(sender) is not { } tile || tile.Kind == TileKind.Folder) return;
        e.Handled = true;
        await PlayTile(tile);
    }

    private async Task PlayTile(LibraryTile tile)
    {
        var next = tile.Items.FirstOrDefault(c => c.InProgress && c.Media.Available)
            ?? tile.Items.FirstOrDefault(c => !c.Finished && c.Media.Available) ?? tile.Items.FirstOrDefault(c => c.Media.Available);
        if (next is null) { ScanStatus.Text = "Không có tệp khả dụng. Dùng \"Tìm lại tệp\" hoặc kết nối lại thư mục."; return; }
        await Play(next);
    }

    private async Task Play(LibraryCard card)
    {
        if (!card.Media.Available || !File.Exists(card.Media.Path)) { await FindMoved(card.Media with { Available = false }); return; }
        if (PlayRequested is not null) await PlayRequested(card.Media.Path);
    }

    private void ShowDetails(LibraryTile? tile)
    {
        selected = tile;
        if (tile is null || tile.Kind == TileKind.Folder) { Details.Visibility = Visibility.Collapsed; return; }
        Details.Visibility = Visibility.Visible;
        DetailKind.Text = (tile.Kind == TileKind.Series ? "PHIM BỘ" : "PHIM LẺ") + " · " + tile.ConfidenceText;
        DetailTitle.Text = tile.Title;
        DetailInfo.Text = tile.Subtitle + (tile.Folder is null ? "" : "\n" + tile.Folder);
        DetailActions.Children.Clear();
        var resume = tile.Items.FirstOrDefault(c => c.InProgress && c.Media.Available);
        AddAction(resume is null ? "Phát" : "Tiếp tục xem", "", true, async () => await PlayTile(tile),
            "Phát|Phát tập đang xem dở, hoặc tập chưa xem đầu tiên.");
        if (tile.Kind == TileKind.Series)
            AddAction("Đổi tên / gộp", "", false, async () => await RenameSeries(tile), "Đổi tên hoặc gộp series|Nhập tên series đã có để gộp hai nhóm.");
        AddAction("Thêm…", "", false, () => TileMenuFor(tile, DetailActions), "Thao tác khác|Chọn poster, sửa thông tin, tìm lại tệp.");
        var dir = tile.Folder;
        ReviewBox.Visibility = dir is null ? Visibility.Collapsed : Visibility.Visible;
        ReviewText.Text = tile.Manual ? "Bạn đã xác nhận phân loại của thư mục này." :
            $"Đề xuất: {(tile.Kind == TileKind.Series ? "phim bộ" : "phim lẻ")} · độ tin cậy {tile.Confidence:P0}. Xác nhận hoặc sửa nếu chưa đúng.";
        EpisodesHeading.Text = tile.Kind == TileKind.Series ? $"Các tập ({tile.Items.Count})" : "Tệp";
        DetailEpisodes.ItemsSource = tile.Items;
        DetailEpisodes.ContextMenu = new ContextMenu();
        DetailEpisodes.ContextMenu.Opened += (_, _) => EpisodeMenu();
    }

    private void AddAction(string text, string glyph, bool primary, Action action, string help)
    {
        var button = new Button { Content = text, Tag = glyph, Margin = new Thickness(0, 0, 6, 6) };
        if (primary) button.Style = (Style)FindResource("AccentButton");
        Help.SetText(button, help);
        button.Click += (_, _) => action();
        DetailActions.Children.Add(button);
    }

    private void CloseDetails(object sender, RoutedEventArgs e) => ShowDetails(null);

    private async void EpisodePlay(object sender, MouseButtonEventArgs e) { if (DetailEpisodes.SelectedItem is LibraryCard card) await Play(card); }
    private async void EpisodeKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter && DetailEpisodes.SelectedItem is LibraryCard card) { e.Handled = true; await Play(card); } }

    private void EpisodeMenu()
    {
        var menu = DetailEpisodes.ContextMenu!;
        menu.Items.Clear();
        if (DetailEpisodes.SelectedItem is not LibraryCard card) { menu.Items.Add(new MenuItem { Header = "Chọn một tập trước", IsEnabled = false }); return; }
        Add(menu, "Phát", async () => await Play(card));
        Add(menu, "Sửa mùa, tập, thứ tự…", async () => await EditItem(card));
        Add(menu, "Tách khỏi series (thành phim lẻ)", async () => await Split(card));
        Add(menu, "Chọn poster cục bộ…", async () => await PickPoster(card));
        Add(menu, "Tìm lại tệp…", async () => await FindMoved(card.Media));
    }

    private void TileMenu(object sender, MouseButtonEventArgs e)
    {
        if (TileOf(sender) is not { } tile) return;
        e.Handled = true;
        if (tile.Kind == TileKind.Folder) { SelectFolder(tile.Folder!); return; }
        TileMenuFor(tile, (FrameworkElement)sender);
    }

    private void TileMenuFor(LibraryTile tile, FrameworkElement anchor)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        Add(menu, "Phát", async () => await PlayTile(tile));
        Add(menu, "Xem chi tiết", () => ShowDetails(tile));
        if (tile.Folder is { } dir)
        {
            menu.Items.Add(new Separator());
            Add(menu, "Đánh dấu thư mục là phim lẻ", async () => await SetKind(dir, MediaKind.Movie));
            Add(menu, "Đánh dấu thư mục là phim bộ", async () => await SetKind(dir, MediaKind.Series));
            Add(menu, "Để MK Player tự nhận diện lại", async () => await SetKind(dir, null));
        }
        if (tile.Kind == TileKind.Series) Add(menu, "Đổi tên hoặc gộp series…", async () => await RenameSeries(tile));
        if (tile.Sample is { } sample)
        {
            menu.Items.Add(new Separator());
            Add(menu, "Chọn poster cục bộ…", async () => await PickPoster(sample));
            Add(menu, "Dùng ảnh tự động", async () => await SaveItem(sample.Media with { Poster = null }));
            if (tile.Kind == TileKind.Movie) Add(menu, "Sửa thông tin…", async () => await EditItem(sample));
            Add(menu, "Tìm lại tệp…", async () => await FindMoved(sample.Media));
        }
        menu.IsOpen = true;
    }

    // ---------------- corrections (persisted; scans never overwrite them) ----------------
    private async void ConfirmKind(object sender, RoutedEventArgs e)
    {
        if (selected?.Folder is { } dir) await SetKind(dir, selected.Kind == TileKind.Series ? MediaKind.Series : MediaKind.Movie);
    }
    private async void MarkMovie(object sender, RoutedEventArgs e) { if (selected?.Folder is { } dir) await SetKind(dir, MediaKind.Movie); }
    private async void MarkSeries(object sender, RoutedEventArgs e) { if (selected?.Folder is { } dir) await SetKind(dir, MediaKind.Series); }

    private async Task SetKind(string dir, MediaKind? kind)
    {
        var previous = preferences.FolderKinds.GetValueOrDefault(dir);
        if (kind is { } value) preferences.FolderKinds[dir] = value; else preferences.FolderKinds.Remove(dir);
        if (!TrySave()) { if (previous != MediaKind.Unknown) preferences.FolderKinds[dir] = previous; return; }
        ScanStatus.Text = kind is null ? "Đã trả thư mục về nhận diện tự động." : $"Đã lưu: {MediaClassifier.Label(kind.Value)}.";
        await Reload();
        LibraryChanged?.Invoke();
    }

    private async Task SaveItem(CatalogMedia media)
    {
        if (database is null) return;
        try { database.SaveCatalog([media], CancellationToken.None); await Reload(); }
        catch (IOException ex) { ScanStatus.Text = ex.Message; }
    }

    private async Task PickPoster(LibraryCard card)
    {
        var file = new OpenFileDialog { Filter = "Ảnh|*.jpg;*.jpeg;*.png;*.webp" };
        if (file.ShowDialog(Window.GetWindow(this)) == true) await SaveItem(card.Media with { Poster = file.FileName });
    }

    private async Task EditItem(LibraryCard card)
    {
        if (database is null) return;
        var fields = Ask("Sửa thông tin video", ("Tiêu đề", card.Title), ("Series (bỏ trống để là phim lẻ)", card.Series ?? ""),
            ("Mùa", (card.Season ?? 1).ToString()), ("Tập", (card.Episode ?? 1).ToString()), ("Thứ tự (tùy chọn)", card.Order?.ToString() ?? ""));
        if (fields is null) return;
        if (!int.TryParse(fields[2], out var season) || season < 0 || !int.TryParse(fields[3], out var episode) || episode < 0 ||
            (fields[4].Length > 0 && (!int.TryParse(fields[4], out var order) || order < 0)))
        { ScanStatus.Text = "Nhập mùa, tập và thứ tự bằng số nguyên không âm."; return; }
        try
        {
            database.SaveEpisode(card.Media.Path, new(new(fields[1].Normalize(), season, episode), fields[4].Length > 0 ? int.Parse(fields[4]) : null, fields[0]));
            await Reload();
            LibraryChanged?.Invoke();
        }
        catch (IOException ex) { ScanStatus.Text = ex.Message; }
    }

    private async Task Split(LibraryCard card)
    {
        if (database is null) return;
        try
        {
            database.SaveEpisode(card.Media.Path, new(new("", card.Season ?? 1, card.Episode ?? 0), card.Order, card.Title));
            await Reload();
            LibraryChanged?.Invoke();
        }
        catch (IOException ex) { ScanStatus.Text = ex.Message; }
    }

    private async Task RenameSeries(LibraryTile tile)
    {
        var value = Ask("Đổi tên hoặc gộp series", ("Tên series (nhập tên đã có để gộp)", tile.Title));
        if (value is null || value[0].Length == 0 || value[0] == tile.Title) return;
        var targets = tile.Items;
        if (!Confirm($"Áp dụng tên \"{value[0]}\" cho {targets.Count} tập?")) return;
        try
        {
            await Task.Run(() =>
            {
                using var write = new History();
                write.SaveEpisodeBatch(targets.Select(item => (item.Media.Path, new EpisodeEdit(
                    new(value[0].Normalize(), item.Season ?? 1, item.Episode ?? 0), item.Order, item.Title))));
            }, lifetime.Token);
            if (!disposed) { await Reload(); LibraryChanged?.Invoke(); }
        }
        catch (OperationCanceledException) { }
        catch (IOException ex) { if (!disposed) ScanStatus.Text = ex.Message; }
    }

    private async Task FindMoved(CatalogMedia old)
    {
        if (File.Exists(old.Path)) { ScanStatus.Text = "Tệp gốc vẫn truy cập được."; return; }
        if (old.Fingerprint is null) { ScanStatus.Text = "Tệp chưa có dấu vân tay để đối chiếu an toàn."; return; }
        if (scan is not null) return;
        var root = PickFolder();
        if (root is null) return;
        using var work = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        scan = work;
        ScanStatus.Text = "Đang tìm trong thư mục bạn vừa chọn…";
        try
        {
            var candidates = await Task.Run(() => LibraryIndexer.FindCandidates(old, root, work.Token), work.Token);
            if (disposed) return;
            if (candidates.Count == 0) { ScanStatus.Text = "Không tìm thấy tệp có dấu vân tay trùng khớp."; return; }
            var picker = new ListBox { ItemsSource = candidates, DisplayMemberPath = "Path", MaxHeight = 260, SelectedIndex = candidates.Count == 1 ? 0 : -1 };
            var confirm = new Button { Content = "Liên kết tệp đã chọn", Style = (Style)FindResource("AccentButton"), Margin = new Thickness(0, 10, 0, 0) };
            var panel = new StackPanel { Margin = new Thickness(16), Children = { picker, confirm } };
            var dialog = Dialog("Chọn tệp trùng dấu vân tay", panel);
            confirm.Click += (_, _) => { if (picker.SelectedItem is CatalogMedia) dialog.DialogResult = true; };
            if (dialog.ShowDialog() == true && picker.SelectedItem is CatalogMedia chosen)
            {
                await Task.Run(() => { using var write = new History(); write.Relink(old with { Available = false }, chosen); }, work.Token);
                if (disposed) return;
                ScanStatus.Text = "Đã liên kết. Tiến độ được giữ.";
                await Reload();
            }
        }
        catch (OperationCanceledException) { if (!disposed) ScanStatus.Text = "Đã hủy tìm tệp."; }
        catch (IOException ex) { if (!disposed) ScanStatus.Text = ex.Message; }
        finally { if (scan == work) scan = null; }
    }

    // ---------------- helpers ----------------
    private string[]? Ask(string heading, params (string Label, string Value)[] fields)
    {
        var panel = new StackPanel { Margin = new Thickness(18) };
        var entries = fields.Select(field =>
        {
            var input = new TextBox { Text = field.Value, MaxLength = 160, Margin = new Thickness(0, 4, 0, 10) };
            panel.Children.Add(new TextBlock { Text = field.Label });
            panel.Children.Add(input);
            return input;
        }).ToArray();
        var save = new Button { Content = "Lưu", IsDefault = true, Style = (Style)FindResource("AccentButton"), HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(save);
        var dialog = Dialog(heading, panel);
        save.Click += (_, _) => dialog.DialogResult = true;
        return dialog.ShowDialog() == true ? entries.Select(input => input.Text.Trim()).ToArray() : null;
    }

    private Window Dialog(string title, UIElement content)
    {
        var owner = Window.GetWindow(this);
        var dialog = new Window
        {
            Title = title, Owner = owner, Width = 460, SizeToContent = SizeToContent.Height, Content = content,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, FontFamily = owner?.FontFamily ?? FontFamily
        };
        dialog.SetResourceReference(BackgroundProperty, "WindowBrush");
        dialog.SetResourceReference(ForegroundProperty, "TextBrush");
        return dialog;
    }

    private bool Confirm(string message) => MessageBox.Show(Window.GetWindow(this)!, message, "Thư viện", MessageBoxButton.YesNo,
        MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private static void Add(ItemsControl parent, string title, Action action)
    {
        var item = new MenuItem { Header = title };
        item.Click += (_, _) => action();
        parent.Items.Add(item);
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
