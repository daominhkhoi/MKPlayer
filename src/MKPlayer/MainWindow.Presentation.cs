using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MKPlayer;

public partial class MainWindow
{
    private bool miniMode, sidebarOpen = true, playlistOpenedInFullscreen, narrowSidebarOverride;
    private bool keyboardControls;
    private long lastReveal;
    private Point lastPointer;
    private WindowPlacement normalPlacement;
    private WindowPlacement beforeFullscreen;
    private WindowStyle beforeFullscreenStyle;
    private ResizeMode beforeFullscreenResize;
    private bool beforeFullscreenTopmost;

    private void ApplySidebar(bool animate = false)
    {
        if (Sidebar is null) return;
        var visible = !focusMode && !miniMode &&
            (fullscreen ? playlistOpenedInFullscreen :
                (engine is not null || current is not null || recentView) && sidebarOpen && (ActualWidth >= 980 || narrowSidebarOverride));
        var visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        // Progressive disclosure: narrow windows move secondary controls into the More menu.
        if (SecondaryGroup is not null)
        {
            var narrow = Controls.ActualWidth is > 0 and < 760;
            foreach (var element in new UIElement[] { SpeedButton, MiniButton })
                element.Visibility = narrow || focusMode || miniMode ? Visibility.Collapsed : Visibility.Visible;
            Volume.Visibility = Controls.ActualWidth is > 0 and < 620 ? Visibility.Collapsed : Visibility.Visible;
        }
        if (Sidebar.Visibility != visibility)
        {
            Sidebar.Visibility = visibility;
            Sidebar.BeginAnimation(OpacityProperty, null);
            if (visible && animate && !preferences.ReduceMotion && !preferences.Video.LowPower && SystemParameters.ClientAreaAnimation)
                Sidebar.BeginAnimation(OpacityProperty, new DoubleAnimation(.78, 1, TimeSpan.FromMilliseconds(140)));
        }
        SyncToggles();
        LayoutVideo();
    }

    private void Reveal()
    {
        lastReveal = Stopwatch.GetTimestamp();
        if (fullscreen || focusMode) Controls.Visibility = Visibility.Visible;
        if (focusMode && !fullscreen && !miniMode) Header.Visibility = Visibility.Visible;
    }

    private void RevealFromPointer()
    {
        keyboardControls = false;
        Reveal();
    }

    private void CheckNativePointer()
    {
        if (!GetCursorPos(out var point)) return;
        var screen = new Point(point.X, point.Y);
        if (screen == lastPointer) return;
        lastPointer = screen;
        var local = PointFromScreen(screen);
        if (local.X >= 0 && local.Y >= 0 && local.X < ActualWidth && local.Y < ActualHeight) RevealFromPointer();
    }

    private void ToggleFullscreen()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0) return;
        if (fullscreen)
        {
            fullscreen = false;
            Topmost = beforeFullscreenTopmost;
            WindowStyle = beforeFullscreenStyle;
            ResizeMode = beforeFullscreenResize;
            SetWindowPlacement(hwnd, ref beforeFullscreen);
            ApplyFocus();
            Keyboard.Focus(PlayButton);
            return;
        }
        if (engine is null) { Status.Text = "Hãy mở video trước khi bật toàn màn hình."; return; }
        if (miniMode) ToggleMini();
        if (!ReadPlacement(hwnd, out beforeFullscreen) || !ReadMonitor(hwnd, out var monitor)) return;
        beforeFullscreenStyle = WindowStyle;
        beforeFullscreenResize = ResizeMode;
        beforeFullscreenTopmost = preferences.MiniTopmost;
        fullscreen = true;
        playlistOpenedInFullscreen = keyboardControls = false;
        ShowPage(Page.Player);
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        Topmost = true;
        if (!MoveWindow(hwnd, monitor.Bounds))
        {
            ToggleFullscreen();
            Status.Text = "Không thể chuyển sang toàn màn hình.";
            return;
        }
        ApplyFocus();
        Keyboard.Focus(this);
        Reveal();
    }

    private void MiniPlayer(object sender, RoutedEventArgs e) => ToggleMini();

    private void ToggleMini()
    {
        if (fullscreen) ToggleFullscreen();
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0) return;
        if (!miniMode)
        {
            if (engine is null) { Status.Text = "Hãy mở video trước khi chuyển sang cửa sổ nhỏ."; return; }
            if (!ReadPlacement(hwnd, out normalPlacement) || !ReadMonitor(hwnd, out var monitor)) return;
            miniMode = true;
            ShowPage(Page.Player);
            WindowState = WindowState.Normal;
            MinWidth = 360;
            MinHeight = 260;
            var scale = VisualTreeHelper.GetDpi(this);
            var width = Math.Min((int)Math.Round(520 * scale.DpiScaleX), monitor.Work.Right - monitor.Work.Left);
            var height = Math.Min((int)Math.Round(380 * scale.DpiScaleY), monitor.Work.Bottom - monitor.Work.Top);
            var right = monitor.Work.Right - 12;
            var bottom = monitor.Work.Bottom - 12;
            if (!MoveWindow(hwnd, new NativeRect { Left = right - width, Top = bottom - height, Right = right, Bottom = bottom }))
            {
                ToggleMini();
                Status.Text = "Không thể chuyển sang cửa sổ nhỏ.";
                return;
            }
        }
        else
        {
            miniMode = false;
            MinWidth = 720;
            MinHeight = 520;
            SetWindowPlacement(hwnd, ref normalPlacement);
        }
        // Mini Player inherits the single Always on Top preference.
        Topmost = preferences.MiniTopmost;
        foreach (var button in new UIElement[] { PreviousButton, NextButton, FullscreenButton, PlaybackOptionsButton, SeekInterval })
            button.Visibility = miniMode ? Visibility.Collapsed : Visibility.Visible;
        ApplyFocus();
        Keyboard.Focus(PlayButton);
    }

    private void RefreshHome()
    {
        if (HomePage is null || !HomePage.IsVisible) return;
        HomePage.Show(history.Values.ToArray(), catalog, episodeEdits, missingFiles, preferences);
    }

    private Progress? ResumeCandidate() => history.Values.FirstOrDefault(p =>
        p.Position > 0 && p.Position < p.Duration && !p.Watched(preferences.Completion) && File.Exists(p.Path));

    private static bool ReadPlacement(nint hwnd, out WindowPlacement placement)
    {
        placement = new WindowPlacement { Length = Marshal.SizeOf<WindowPlacement>() };
        return GetWindowPlacement(hwnd, ref placement);
    }

    private static bool ReadMonitor(nint hwnd, out MonitorInfo monitor)
    {
        monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref monitor);
    }

    private static bool MoveWindow(nint hwnd, NativeRect rect) =>
        SetWindowPos(hwnd, 0, rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top, 0x24);

    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public NativeRect Bounds, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct WindowPlacement
    {
        public int Length, Flags, ShowCommand;
        public NativePoint Min, Max;
        public NativeRect Normal;
    }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(nint hwnd, ref WindowPlacement placement);
    [DllImport("user32.dll")] private static extern bool SetWindowPlacement(nint hwnd, ref WindowPlacement placement);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
}






