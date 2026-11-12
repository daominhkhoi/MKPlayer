using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace MKPlayer;

public partial class MainWindow
{
    private bool focusMode;
    internal static readonly int[] SeekSteps = [5, 10, 30, 60, 600];
    internal static string SeekLabel(int seconds) => seconds < 60 ? $"{seconds} giây" : $"{seconds / 60} phút";

    /// <summary>Left/Right = 5s, Shift = 10s, Alt = 30s, Ctrl+Alt = 1m, Ctrl+Shift+Alt = 10m. Ctrl alone is reserved.</summary>
    internal static int? QuickSeekStep(ModifierKeys modifiers) => modifiers switch
    {
        ModifierKeys.None => 5,
        ModifierKeys.Shift => 10,
        ModifierKeys.Alt => 30,
        ModifierKeys.Control | ModifierKeys.Alt => 60,
        ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt => 600,
        _ => null
    };

    /// <summary>Clamped target; requested/in-flight targets accumulate so rapid presses never restart from a stale position.</summary>
    internal static double SeekTarget(double from, int direction, int step, double duration) =>
        Math.Clamp(from + direction * step, 0, Math.Max(0, duration - 0.5));

    private void QuickSeek(int direction, int? step = null)
    {
        if (!Timeline.IsEnabled) { if (engine is null) Status.Text = "Hãy mở video trước."; return; }
        var from = seek.Requested ?? seek.InFlight ?? position;
        if (double.IsFinite(from)) Queue(SeekTarget(from, direction, step ?? preferences.SeekSeconds, duration));
    }

    private void SeekBack(object sender, RoutedEventArgs e) => QuickSeek(-1);
    private void SeekForward(object sender, RoutedEventArgs e) => QuickSeek(1);

    private void ChooseSeek(object sender, RoutedEventArgs e)
    {
        var menu = Popover(SeekInterval);
        menu.Items.Add(new MenuItem { Header = "Bước tua cho nút ⟲ ⟳", IsEnabled = false });
        foreach (var seconds in SeekSteps)
        {
            var item = new MenuItem { Header = SeekLabel(seconds), IsCheckable = true, IsChecked = preferences.SeekSeconds == seconds,
                InputGestureText = QuickSeekGesture(seconds) };
            item.Click += (_, _) => SetSeekInterval(seconds);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private static string QuickSeekGesture(int seconds) => seconds switch
    {
        5 => "← →", 10 => "Shift+← →", 30 => "Alt+← →", 60 => "Ctrl+Alt+← →", _ => "Ctrl+Shift+Alt+← →"
    };

    internal void SetSeekInterval(int seconds)
    {
        var previous = preferences.SeekSeconds;
        preferences.SeekSeconds = seconds;
        try { PersistSettings(preferences); }
        catch (Exception ex) { preferences.SeekSeconds = previous; Error("Không lưu được bước tua.", ex); return; }
        SeekInterval.Content = SeekLabel(seconds);
        Status.Text = $"Bước tua: {SeekLabel(seconds)}";
    }

    // ---------- Always on Top ----------
    private void TogglePin(object sender, RoutedEventArgs e)
    {
        preferences.MiniTopmost = !preferences.MiniTopmost;
        TrySaveSettings();
        ApplyTopmost();
        Status.Text = preferences.MiniTopmost ? "Đã bật Luôn trên cùng." : "Đã tắt Luôn trên cùng.";
    }

    /// <summary>One preference shared by normal, mini and fullscreen modes (fullscreen is also topmost while active).</summary>
    internal void ApplyTopmost()
    {
        if (fullscreen) beforeFullscreenTopmost = preferences.MiniTopmost;
        else if (Topmost != preferences.MiniTopmost) Topmost = preferences.MiniTopmost;
        SyncToggles();
    }

    // ToggleButton handlers use Checked/Unchecked (not Click) so mouse, keyboard and UI Automation all work.
    private bool syncingToggles;
    private void PinToggled(object sender, RoutedEventArgs e)
    {
        if (!syncingToggles && PinButton.IsChecked != preferences.MiniTopmost) TogglePin(sender, e);
    }
    private void FocusToggled(object sender, RoutedEventArgs e)
    {
        if (!syncingToggles && FocusButton.IsChecked != focusMode) ToggleFocus();
    }
    private void ListToggled(object sender, RoutedEventArgs e)
    {
        if (!syncingToggles && PlaylistButton.IsChecked != (Sidebar.Visibility == Visibility.Visible)) ToggleList(sender, e);
    }

    // ---------- Focus Mode ----------

    private void ToggleFocus()
    {
        // Session toggle only; "start in Focus Mode" is a separate preference in Settings.
        focusMode = !focusMode;
        ApplyFocus();
        Status.Text = focusMode ? "Chế độ tập trung · Esc hoặc Ctrl+F để thoát" : "Đã thoát chế độ tập trung";
    }

    private void ApplyFocus()
    {
        // Focus Mode only reshapes the player; other pages always keep navigation.
        NavRail.Visibility = (focusMode && page == Page.Player) || fullscreen || miniMode ? Visibility.Collapsed : Visibility.Visible;
        Header.Visibility = fullscreen || miniMode ? Visibility.Collapsed : Visibility.Visible;
        foreach (var element in new UIElement[] { SpeedButton, AudioButton, PlaylistButton, MiniButton })
            element.Visibility = focusMode || miniMode ? Visibility.Collapsed : Visibility.Visible;
        ApplySidebar();
        ApplyAmbientLook();
        Controls.Visibility = Visibility.Visible;
        if (!preferences.ReduceMotion && Tag is true)
            Surface.BeginAnimation(OpacityProperty, new DoubleAnimation(.85, 1, TimeSpan.FromMilliseconds(220)));
        SyncToggles();
        Reveal();
    }

    // ---------- helpers ----------
    private void SyncToggles()
    {
        if (PinButton is null) return;
        syncingToggles = true;
        PinButton.IsChecked = preferences.MiniTopmost;
        PinButton.Content = preferences.MiniTopmost ? "" : "";
        FocusButton.IsChecked = focusMode;
        PlaylistButton.IsChecked = Sidebar.Visibility == Visibility.Visible;
        FullscreenButton.Content = fullscreen ? "" : "";
        MiniButton.Content = miniMode ? "" : "";
        syncingToggles = false;
    }

    private void SetPlayGlyph(bool isPaused)
    {
        var glyph = isPaused ? "" : "";
        if (PlayButton.Content as string != glyph) PlayButton.Content = glyph;
        System.Windows.Automation.AutomationProperties.SetName(PlayButton, isPaused ? "Phát" : "Tạm dừng");
    }

    internal bool TrySaveSettings()
    {
        try { PersistSettings(preferences); return true; }
        catch (Exception ex) { Error("Không lưu được cài đặt.", ex); return false; }
    }
}
