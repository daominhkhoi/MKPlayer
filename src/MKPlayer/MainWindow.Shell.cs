using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace MKPlayer;

internal enum Page { Home, Library, Player, Settings }

public partial class MainWindow
{
    private Page page = Page.Home;
    private bool navigating;

    private void InitializeShell()
    {
        focusMode = preferences.FocusMode;
        sidebarOpen = preferences.SidebarOpen;
        HomePage.Thumbnails = thumbnailCache;
        HomePage.UpdateRequested += () => _ = InstallUpdate();
        HomePage.UpdateNotesRequested += () => { if (availableUpdate is { } update) Launch(update.PageUrl); };
        HomePage.OpenVideoRequested += () => OpenVideo(this, new RoutedEventArgs());
        HomePage.OpenFolderRequested += () => OpenFolder(this, new RoutedEventArgs());
        HomePage.PlayRequested += async (path, resume) => await OpenPath(path, resume);
        HomePage.AddFolderRequested += () => { ShowPage(Page.Library); LibraryPage.AddFolder(); };
        HomePage.OpenFolderInLibrary += folder => { ShowPage(Page.Library); LibraryPage.SelectFolder(folder); };
        if (database is not null) LibraryPage.Attach(database, preferences, thumbnailCache, SwitchWatchProfile);
        LibraryPage.PlayRequested += async path => { ReloadWatchHistory(); await OpenPath(path); };
        LibraryPage.LibraryChanged += ReloadWatchHistory;
        SettingsPage.Attach(this);
        Surface.SizeChanged += (_, _) => LayoutVideo();
        ShowPage(Page.Home);
        ApplyFocus();
        if (AppPaths.MigrationNotice is { } notice) Status.Text = notice;
    }

    internal void ShowPage(Page target, string? settingsCategory = null)
    {
        if (fullscreen && target != Page.Player) ToggleFullscreen();
        if (miniMode && target != Page.Player) ToggleMini();
        page = target;
        HomePage.Visibility = target == Page.Home ? Visibility.Visible : Visibility.Collapsed;
        LibraryPage.Visibility = target == Page.Library ? Visibility.Visible : Visibility.Collapsed;
        PlayerPage.Visibility = target == Page.Player ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = target == Page.Settings ? Visibility.Visible : Visibility.Collapsed;
        navigating = true;
        (target switch { Page.Home => NavHome, Page.Library => NavLibrary, Page.Player => NavPlayer, _ => NavSettings }).IsChecked = true;
        navigating = false;
        var shown = target switch { Page.Home => (FrameworkElement)HomePage, Page.Library => LibraryPage, Page.Player => PlayerPage, _ => SettingsPage };
        if (Tag is true && !preferences.ReduceMotion)
            shown.BeginAnimation(OpacityProperty, new DoubleAnimation(0.6, 1, TimeSpan.FromMilliseconds(160)));
        if (target == Page.Home) RefreshHome();
        if (target == Page.Library) LibraryPage.OnShown();
        if (target == Page.Settings) SettingsPage.OnShown(settingsCategory);
        if (target == Page.Player) LayoutVideo();
        NavRail.Visibility = (focusMode && target == Page.Player) || fullscreen || miniMode ? Visibility.Collapsed : Visibility.Visible;
    }

    private void NavChanged(object sender, RoutedEventArgs e)
    {
        if (navigating || sender is not RadioButton { IsChecked: true } button) return;
        ShowPage(button == NavHome ? Page.Home : button == NavLibrary ? Page.Library : button == NavPlayer ? Page.Player : Page.Settings);
    }

    private void BackToLibrary(object sender, RoutedEventArgs e) => ShowPage(Page.Library);

    internal void ApplyTheme()
    {
        var motion = !preferences.ReduceMotion && !preferences.Video.LowPower;
        ThemeEngine.Apply(Application.Current.Resources, preferences.Theme, motion);
        Application.Current.Resources["TooltipDelay"] = Math.Clamp(preferences.TooltipDelay, 0, 3000);
        // Match the Windows title bar to the theme (dark title bar for dark themes, Windows 10 20H1+).
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        var dark = preferences.Theme.Light ? 0 : 1;
        _ = DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    private void ShowShortcuts(object sender, RoutedEventArgs e)
    {
        var rows = new (string Keys, string Action)[]
        {
            ("Space", "Phát / tạm dừng"), ("← →", "Tua 5 giây"), ("Shift + ← →", "Tua 10 giây"), ("Alt + ← →", "Tua 30 giây"),
            ("Ctrl + Alt + ← →", "Tua 1 phút"), ("Ctrl + Shift + Alt + ← →", "Tua 10 phút"), ("↑ ↓ / lăn chuột", "Âm lượng"),
            ("M", "Tắt / bật tiếng"), ("N / P", "Tập tiếp / tập trước"), ("F11, F, nhấp đúp", "Toàn màn hình"), ("Esc", "Thoát toàn màn hình, cửa sổ nhỏ hoặc tập trung"),
            ("Ctrl + T", "Luôn trên cùng"), ("Ctrl + F", "Chế độ tập trung"), ("Ctrl + I", "Cửa sổ nhỏ"), ("Ctrl + L", "Danh sách tập"),
            ("Ctrl + O / Ctrl + Shift + O", "Mở video / chọn thư mục"), ("Ctrl + S", "Chụp ảnh khung hình"), ("Ctrl + 1 / 2 / 3 / ,", "Trang chủ / Thư viện / Trình phát / Cài đặt"),
            ("Alt + ←", "Về thư viện từ trình phát"), ("F1", "Bảng này")
        };
        var grid = new Grid { Margin = new Thickness(20) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var key = new TextBlock { Text = rows[i].Keys, FontFamily = new System.Windows.Media.FontFamily("Consolas"), Margin = new Thickness(0, 4, 12, 4) };
            key.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            var action = new TextBlock { Text = rows[i].Action, Margin = new Thickness(0, 4, 0, 4), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(key, i); Grid.SetRow(action, i); Grid.SetColumn(action, 1);
            grid.Children.Add(key); grid.Children.Add(action);
        }
        var dialog = Dialog("Phím tắt", new ScrollViewer { Content = grid, MaxHeight = 560, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Width = 520;
        dialog.ShowDialog();
    }

    // ---------- Settings host ----------
    internal Preferences Prefs => preferences;
    internal void SaveSettings() => TrySaveSettings();
    internal void ApplyPlaybackSettings()
    {
        Tag = !preferences.ReduceMotion && !preferences.Video.LowPower && SystemParameters.ClientAreaAnimation;
        thumbnailCache.SetLimit(Math.Clamp(preferences.ThumbnailCacheMiB, 0, 64) * 1024 * 1024);
        SeekInterval.Content = SeekLabel(preferences.SeekSeconds);
        Refresh();
    }
    internal void ApplyAudioPreset()
    {
        if (engine is null) return;
        try { AudioPresets.Apply(engine, preferences.AudioPreset); Status.Text = "Chế độ âm thanh: " + AudioPresets.Find(preferences.AudioPreset).Name; }
        catch (Exception ex) { Error("Không áp dụng được chế độ âm thanh.", ex); }
    }
    internal void ClearThumbnails() { CloseThumbnail(); thumbnailCache.Clear(); }
    internal void OpenVideoQuality() => EditVideoQuality();
    internal void LaunchTarget(string target) => Launch(target);
    internal void ShowError(string message, Exception e) => Error(message, e);
    internal static string DataFolder => History.Data;
}
