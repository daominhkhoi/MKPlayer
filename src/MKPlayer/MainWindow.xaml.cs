using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MKPlayer;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly SeekState seek = new();
    private readonly Dictionary<string, Progress> history = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EpisodeEdit> episodeEdits = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> missingFiles = new(StringComparer.OrdinalIgnoreCase);
    private string[] folderFiles = [], relatedFiles = [];
    private readonly FolderWatcher playingFolder = new(recursive: false, TimeSpan.FromSeconds(1.5));
    private List<CatalogMedia> catalog = [];
    private readonly EndOfFileGate eofGate = new();
    private bool pendingEof, completionAtEof, resumeAfterEarlyEnd;
    private double durationCandidate = double.NaN;
    private long durationChanged;
    private readonly HashSet<string> hidden = new(StringComparer.OrdinalIgnoreCase);
    private Preferences preferences = new();
    private History? database;
    private IMediaEngine? engine;
    private VideoHost? host;
    private string? current;
    private string[] files = [];
    private bool recentView, loopPlaylist, confirmedZero;
    private CancellationTokenSource? autoAdvance;

    private Progress? saved;
    private double duration = double.NaN, position = double.NaN;
    private double? resume;
    private bool ready, dragging, updating, paused, resumePending, dirty, fullscreen, muted, pauseOnLoad, keyframeSeek, protectResumeProgress;
    private long generation;
    private string? lastPlaybackError;
    private string SeekPhase => engine is null ? "Chờ mở tệp" : !ready ? "Đang tải" :
        seek.TimedOut ? "Chờ phản hồi tua" : seek.InFlight.HasValue ? "Đang tua" :
        seek.Requested.HasValue ? "Chờ tua" : !double.IsFinite(position) ? "Sẵn sàng" : paused ? "Tạm dừng" : "Đang phát";
    private long seekStarted, lastSave, lastInteraction;
    private double dragStart;
    private string? errorPath;

    public MainWindow()
    {
        InitializeComponent();
        try { preferences = Preferences.Load(); } catch (Exception e) { Error("Không đọc được cài đặt.", e); }
        try
        {
            database = new();
            preferences = database.ReadSettings() ?? preferences;
            database.ProfileId = database.Profiles().Any(profile => profile.Id == preferences.WatchProfile)
                ? preferences.WatchProfile : History.DefaultProfile;
            foreach (var item in database.List()) history.TryAdd(item.Path, item);
            foreach (var edit in database.EpisodeEdits()) episodeEdits[edit.Key] = edit.Value;
            catalog = database.Catalog();
        }
        catch (Exception e) { Error("Không đọc được lịch sử xem.", e); }

        Tag = !preferences.ReduceMotion && !preferences.Video.LowPower && SystemParameters.ClientAreaAnimation;
        ApplyTheme();
        thumbnailCache.SetLimit(Math.Clamp(preferences.ThumbnailCacheMiB, 0, 64) * 1024 * 1024);
        Volume.Value = double.IsFinite(preferences.Volume) ? Math.Clamp(preferences.Volume, 0, 100) : 80;
        Timeline.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (!Timeline.IsEnabled) return;
            e.Handled = true;
            Timeline.Focus();
            dragging = Timeline.CaptureMouse();
            dragStart = Timeline.Value;
            PreviewTimeline(e.GetPosition(Timeline).X);
            if (!dragging) Queue(Timeline.Value);
        };
        Timeline.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!dragging) return;
            e.Handled = true;
            PreviewTimeline(e.GetPosition(Timeline).X);
            dragging = false;
            Timeline.ReleaseMouseCapture();
            Queue(Timeline.Value);
        };
        Timeline.LostMouseCapture += (_, _) =>
        {
            if (!dragging) return;
            dragging = false;
            if (Timeline.Value != dragStart) Queue(Timeline.Value);
        };
        Timeline.ValueChanged += (_, _) => { if (!updating && !dragging) Queue(Timeline.Value); };
        Timeline.MouseMove += (_, e) =>
        {
            var x = e.GetPosition(Timeline).X;
            UpdateThumbnail(x);
            if (dragging) PreviewTimeline(x);
        };
        PreviewMouseWheel += (_, e) =>
        {
            if (!PlayerPage.IsVisible || e.OriginalSource is ListBoxItem || Episodes.IsMouseOver || Sidebar.IsMouseOver) return;
            Volume.Value += Math.Sign(e.Delta) * 5;
            e.Handled = true;
        };
        PreviewKeyDown += Keys;
        Timeline.MouseLeave += (_, _) => CloseThumbnail();
        Timeline.IsVisibleChanged += (_, _) => { if (!Timeline.IsVisible) CloseThumbnail(); };
        Timeline.SizeChanged += (_, _) => RenderMarkers();
        PreviewMouseMove += (_, _) => RevealFromPointer();
        PreviewGotKeyboardFocus += (_, _) => Reveal();
        Activated += (_, _) => { if (fullscreen) Topmost = true; };
        // Fullscreen is topmost only while active, unless the user pinned the window.
        Deactivated += (_, _) => { if (fullscreen) Topmost = preferences.MiniTopmost; };
        SizeChanged += (_, _) => ApplySidebar();
        DragOver += (_, e) => e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        Drop += async (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths) await OpenPath(paths[0]); };
        Loaded += async (_, _) =>
        {
            InitializeShell();
            Refresh();
            ApplyTopmost();
            SeekInterval.Content = SeekLabel(preferences.SeekSeconds);
            timer.Tick += Tick;
            timer.Start();
            var arguments = Environment.GetCommandLineArgs();
            if (arguments.Length > 1) await OpenPath(arguments[1]);
            else if (preferences.RescanOnStart) LibraryPage.ScanAllInBackground();
            if (preferences.CheckUpdates) await CheckForUpdates(manual: false);
        };
        Closing += ClosePlayer;
        // New downloads in the playing folder show up in the episode list without reopening the video.
        playingFolder.Changed += changed => { if (current is not null) _ = Discover(current, generation); };
        Episodes.ContextMenu = new ContextMenu();
        Episodes.ContextMenu.Opened += (_, _) => EpisodeMenu();
    }

    private double PointerTime(double x) => SeekState.FromPointer(x - 6, Timeline.ActualWidth - 12, duration);
    private void PreviewTimeline(double x)
    {
        var target = PointerTime(x);
        if (!SeekState.Valid(target, duration)) return;
        updating = true;
        Timeline.Value = target;
        updating = false;
    }

    private async Task OpenPath(string path, bool? restart = null)
    {
        autoAdvance?.Cancel();
        var request = ++generation;
        try
        {
            path = Path.GetFullPath(path);
            if (Directory.Exists(path))
            {
                // One folder flow everywhere: save it in the library, scan subfolders too, let the user pick.
                ShowPage(Page.Library);
                await LibraryPage.OpenFolder(path);
                return;
            }

            var file = new FileInfo(path);
            if (!file.Exists || !MediaFiles.Supported(path))
            {
                if (!file.Exists && MediaFiles.Supported(path))
                {
                    missingFiles.Add(path);
                    RebuildEpisodes();
                }
                Status.Text = "Không tìm thấy video hoặc định dạng chưa được hỗ trợ.";
                return;
            }

            var fingerprint = await Task.Run(() => MediaIdentity.Sample(file));
            if (request != generation) return;
            if (!Save(pendingEof && completionAtEof, checkpoint: true)) return;
            var resolved = MediaIdentity.Resolve(file, fingerprint, history, database?.Indexed(path),
                allowMove: database?.ProfileId is null or History.DefaultProfile);
            var oldPath = history.Values.FirstOrDefault(item => item.MediaId == resolved.MediaId)?.Path;
            Release();
            current = path;
            resumeAfterEarlyEnd = false;
            recentView = confirmedZero = false;

            saved = resolved;
            if (oldPath is not null && !string.Equals(oldPath, path, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    if (database is null) throw new IOException("Không mở được cơ sở dữ liệu.");
                    saved = database.Save(resolved, previousPath: oldPath);
                    history.Remove(oldPath);
                    history[path] = saved;
                    missingFiles.Remove(oldPath);
                    if (episodeEdits.Remove(oldPath, out var edit))
                    {
                        var targetEdit = episodeEdits.GetValueOrDefault(path);
                        if (targetEdit is null || (targetEdit.Metadata is null && targetEdit.Order is null && targetEdit.Title is null))
                            episodeEdits[path] = edit with { Path = path };
                    }
                }
                catch (Exception ex) { Error("Không lưu được vị trí tệp đã di chuyển.", ex); }
            }
            position = duration = durationCandidate = double.NaN;
            durationChanged = Stopwatch.GetTimestamp();
            confirmedZero = restart == true;
            resume = null;
            resumePending = false;
            dirty = false;
            paused = true;
            pauseOnLoad = protectResumeProgress = false;
            lastPlaybackError = null;
            errorPath = null;
            MediaTitle.Text = Path.GetFileNameWithoutExtension(path);
            Status.Text = "Đang mở video…";
            Empty.Visibility = Visibility.Collapsed;
            ShowPage(Page.Player);
            host = new VideoHost();
            host.DoubleClick += ToggleFullscreen;
            Surface.Children.Add(host);
            Surface.UpdateLayout();
            if (host.Window == 0) throw new InvalidOperationException("Không thể tạo cửa sổ video.");
            engine = new MpvEngine(host.Window, preferences.Hardware, preferences.Video);
            engine.Command("set", "volume", Volume.Value.ToString(CultureInfo.InvariantCulture));
            if (muted) engine.Command("set", "mute", "yes");
            preferences.Tracks.Apply(engine);
            AudioPresets.Apply(engine, preferences.AudioPreset);
            engine.Command("set", "speed", speed.ToString(CultureInfo.InvariantCulture));
            engine.Command("loadfile", path);
            StartAmbient();
            files = folderFiles = relatedFiles = [];
            Episodes.SelectedItem = null;
            ApplySidebar();
            Refresh();
            _ = Discover(path, request);
            playingFolder.Watch([Path.GetDirectoryName(path)!]);
            if (restart == true) saved = saved is null ? null : saved with { Position = 0 };
            if (restart == false && saved is { Position: > 0 } && saved.Position < saved.Duration) resume = saved.Position;
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            if (request != generation) return;
            Release();
            Error("Không mở được video. Kiểm tra libmpv x64 và quyền truy cập tệp.", e);
        }

    }

    private async Task Discover(string path, long request)
    {
        try
        {
            var found = await Task.Run(() => MediaFiles.Discover(Path.GetDirectoryName(path)!));
            if (request != generation) return;
            folderFiles = found;
            foreach (var known in history.Keys.Concat(episodeEdits.Keys)
                .Where(p => string.Equals(Path.GetDirectoryName(p), Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase)))
                if (!found.Contains(known, StringComparer.OrdinalIgnoreCase)) missingFiles.Add(known);
            foreach (var existing in found) missingFiles.Remove(existing);
            RebuildEpisodes();
            var unknown = relatedFiles.Where(p => !episodeEdits.ContainsKey(p)).ToArray();
            if (unknown.Length > 0 && database is not null)
            {
                database.RememberEpisodes(unknown);
                foreach (var episode in unknown) episodeEdits[episode] = new();
            }
        }
        catch (Exception e) { if (request == generation) Error("Không đọc được thư mục video.", e); }
    }

    private void LoadedMedia(IMediaEngine player)
    {
        duration = player.Number("duration");
        RefreshSkipRules();
        LayoutVideo();
        var candidate = saved?.Position ?? 0;
        if (resume is null && candidate >= 5 && saved?.Watched(preferences.Completion) == false && SeekState.Valid(candidate, duration))
        {
            var restore = preferences.AutoResume || PromptResume(candidate);
            if (engine != player) return;
            if (restore) resume = candidate;
            else confirmedZero = true;
        }
        ready = true;
        if (saved is { } opened)
        {
            try { database?.RecordOpened(opened, duration); }
            catch (IOException ex) { Error("Không ghi được lịch sử mở video.", ex); }
        }
        if (resume is double target && SeekState.Valid(target, duration) && target < duration && player.Read("seekable") == "yes")
        {
            resumePending = true; seek.Queue(target, duration);
        }
        else
        {
            protectResumeProgress = resume.HasValue;
            player.Command("set", "pause", pauseOnLoad ? "yes" : "no");
        }
        Status.Text = resumePending ? "Đang khôi phục vị trí…" :
            protectResumeProgress ? "Video không hỗ trợ khôi phục vị trí đã lưu." : "Đã mở video";
    }

    private bool PromptResume(double candidate)
    {
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock
        {
            Text = $"Bạn muốn tiếp tục xem từ {SeekState.Format(candidate)}?",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 18)
        });
        var buttons = new WrapPanel();
        var resumeButton = new Button { Content = "Tiếp tục xem", IsDefault = true, Style = (Style)FindResource("PlayerButton") };
        var restartButton = new Button { Content = "Xem lại từ đầu", IsCancel = true, Style = (Style)FindResource("PlayerButton") };
        buttons.Children.Add(resumeButton);
        buttons.Children.Add(restartButton);
        panel.Children.Add(buttons);
        var dialog = Dialog("Tiếp tục xem", panel);
        dialog.Background = Background;
        dialog.Foreground = Foreground;
        resumeButton.Click += (_, _) => dialog.DialogResult = true;
        return dialog.ShowDialog() == true;
    }

    private bool processingEvents, waitingSeekPosition, activeKeyframeSeek;
    private void Tick(object? sender, EventArgs e)
    {
        if (fullscreen || focusMode)
        {
            CheckNativePointer();
            if (paused || !ready) Controls.Visibility = Visibility.Visible;
        }
        var player = engine;
        if (player is null || processingEvents) return;
        processingEvents = true;
        try
        {
            if (pendingEof)
            {
                if (Stopwatch.GetElapsedTime(lastSave).TotalSeconds >= 5 && Save(completionAtEof)) FinishEof();
                return;
            }
            var confirmedThisTick = false;
            for (var i = 0; i < 128; i++)
            {
                var ev = player.Poll();
                if (ev.Id == 0) break;
                if (ev.Id == 8) LoadedMedia(player);
                if (engine != player) return;
                if (seek.OnEvent(ev))
                    FinishSeek(false, $"Không tua được video (libmpv {ev.Error}).");
                else if (ev.Id == 5 && ev.Error < 0 && ev.Request == 0)
                    Status.Text = lastPlaybackError = $"Lệnh phát thất bại (libmpv {ev.Error}).";
                if (ev.Id == 3 && ev.Request == MpvEngine.SeekPositionRequest)
                {
                    waitingSeekPosition = false;
                    if (seek.CanConfirm && seek.InFlight is double requestedTarget && ev.Position is double actual &&
                        SeekState.Valid(actual, duration) && SeekState.FellShort(requestedTarget, actual, activeKeyframeSeek))
                    {
                        Save();
                        PlaybackInterrupted($"Không đọc được mốc {SeekState.Format(requestedTarget)}; bộ phát chỉ tới {SeekState.Format(actual)}. Tệp có thể thiếu dữ liệu hoặc lỗi chỉ mục. Bấm Phát để trở lại vị trí đã lưu.");
                        return;
                    }
                    if (seek.CanConfirm && ev.Position is double sample && SeekState.Valid(sample, duration)
                        && (sample > 0 || seek.InFlight <= .5 || activeKeyframeSeek))
                    {
                        position = sample;
                        confirmedZero = sample == 0;
                        dirty = confirmedThisTick = true;
                        protectResumeProgress = false;
                        var timedOut = seek.TimedOut;
                        seek.Confirm(sample);
                        FinishSeek(true, timedOut ? "Đã nhận được vị trí tua." : null);
                    }
                }
                if (ev.Id != 7) continue;
                if (ev.Reason == 4)
                {
                    errorPath = current;
                    Save();
                    PlaybackInterrupted($"Không phát được video (libmpv {ev.Error}). Bấm Phát để thử lại vị trí đã lưu.");
                    return;
                }
                if (ev.Reason == 0 && ready && eofGate.Accept(player))
                {
                    pendingEof = true;
                    completionAtEof = !loopEnabled && !resumePending &&
                        SeekState.CompletesAt(seek.Requested ?? seek.InFlight, player.LastDecodedPosition, position, duration);
                    if (Save(completionAtEof)) FinishEof();
                    return;
                }
            }
            if (!ready) return;

            var measuredDuration = player.ObservedNumber("duration");
            if (double.IsFinite(measuredDuration) && measuredDuration > 0)
            {
                duration = measuredDuration;
                if (durationCandidate != measuredDuration)
                {
                    durationCandidate = measuredDuration;
                    durationChanged = Stopwatch.GetTimestamp();
                }
            }
            var measuredPosition = player.ObservedNumber("time-pos");
            if (seek.InFlight.HasValue)
            {
                if (seek.CanConfirm && !waitingSeekPosition && player.ObservedFlag("seeking") != true)
                {
                    try
                    {
                        player.RequestSeekPosition();
                        waitingSeekPosition = true;
                    }
                    catch (InvalidOperationException)
                    {
                        seek.Timeout();
                        Status.Text = lastPlaybackError = "Không đọc được vị trí sau khi tua. Hãy mở lại video nếu cần.";
                        if (resumePending) FinishSeek(false, Status.Text);
                    }
                }
                if (!seek.TimedOut && Stopwatch.GetElapsedTime(seekStarted).TotalSeconds > 15)
                {
                    seek.Timeout();
                    Status.Text = lastPlaybackError = "Tua phản hồi chậm. Có thể dừng hoặc mở lại video nếu cần.";
                    if (resumePending)
                    {
                        resumePending = false;
                        protectResumeProgress = true;
                        player.Command("set", "pause", pauseOnLoad ? "yes" : "no");
                    }
                }
            }
            if (engine != player) return;
            if (seek.Begin() is double target)
            {

                seekStarted = lastInteraction = Stopwatch.GetTimestamp();
                activeKeyframeSeek = keyframeSeek && !resumePending && !queuedExact;
                try { seek.Bind(player.Seek(target, activeKeyframeSeek)); }
                catch (InvalidOperationException ex) { FinishSeek(false, "Không gửi được lệnh tua."); Error("Không gửi được lệnh tua.", ex); }
            }
            if (!confirmedThisTick && !seek.Busy && !resumePending && SeekState.Valid(measuredPosition, duration)
                && (double.IsNaN(position) || measuredPosition > 0 || position == 0))
            {
                if (position != measuredPosition) dirty = true;
                position = measuredPosition;
            }

            updating = true;
            Timeline.IsEnabled = !resumePending && !seek.TimedOut && double.IsFinite(duration) && duration > 0 && player.ObservedFlag("seekable") == true;
            if (Timeline.IsEnabled)
            {
                Timeline.Maximum = duration;
                var cached = player.ObservedNumber("demuxer-cache-time");
                var buffered = SeekState.Valid(cached, duration) ? cached : 0d;
                var played = SeekState.Valid(position, duration) ? position : 0d;
                if (Timeline.Tag is not TimelineBands bands || bands.Played != played || bands.Buffered != buffered)
                    Timeline.Tag = new TimelineBands(played, buffered);
                if (!dragging) Timeline.Value = seek.Display(Timeline.Value, false, double.IsFinite(position) ? position : 0);
            }
            updating = false;
            Clock.Text = SeekState.Format(position);
            DurationText.Text = SeekState.Format(duration);
            var wasPaused = paused;
            paused = player.ObservedFlag("pause") ?? paused;
            SetPlayGlyph(paused);
            if (!wasPaused && paused) Save(checkpoint: true);
            else if (Stopwatch.GetElapsedTime(lastSave).TotalSeconds >= 5) Save();
            UpdateSkip();
            if ((fullscreen || focusMode) && !paused && !dragging && !Controls.IsMouseOver && !Header.IsMouseOver && SkipButton.Visibility != Visibility.Visible &&
                !(keyboardControls && Controls.IsKeyboardFocusWithin) && !AnyMenuOpen &&
                Stopwatch.GetElapsedTime(lastReveal).TotalSeconds > 3)
            {
                if (Controls.IsKeyboardFocusWithin) Keyboard.Focus(this);
                Controls.Visibility = Visibility.Collapsed;
                if (focusMode) Header.Visibility = Visibility.Collapsed;
            }
        }
        catch (Exception ex)
        {
            updating = false;
            Error("Lỗi khi điều khiển phát video.", ex);
            Release();
        }
        finally { processingEvents = false; }
    }

    private void FinishSeek(bool success, string? message = null)
    {
        seek.Finish();
        Status.Text = message ?? "Sẵn sàng";
        if (!success) lastPlaybackError = Status.Text;
        if (!resumePending) return;
        resumePending = false;
        protectResumeProgress = !success;
        engine?.Command("set", "pause", pauseOnLoad ? "yes" : "no");
    }
    private bool queuedExact;

    private void Queue(double target, bool exact = false)
    {
        if (!ready || resumePending || seek.TimedOut) return;
        if (engine?.ObservedFlag("seekable") != true || !SeekState.Valid(target, duration))
        {
            Status.Text = "Video hiện tại không hỗ trợ tua đến vị trí này.";
            return;
        }
        if (loopEnabled && (target < loopA || target >= loopB)) ApplyLoop(false);
        queuedExact = exact;
        seek.Queue(target, duration);
        Status.Text = "Đang tua…";
    }

    private void FinishEof()
    {
        var completed = completionAtEof;
        var wasSeeking = seek.Busy || resumePending;
        var advance = completed && preferences.AutoNext && !dragging
            && Stopwatch.GetElapsedTime(lastInteraction).TotalSeconds > 2;
        if (!completed)
        {
            PlaybackInterrupted(wasSeeking
                ? "Tệp kết thúc trước mốc tua, có thể thiếu dữ liệu hoặc lỗi chỉ mục. Bấm Phát để trở lại vị trí đã lưu."
                : "Tệp kết thúc trước thời lượng khai báo, có thể thiếu dữ liệu. Đã giữ tiến độ; bấm Phát để thử lại.");
            return;
        }
        // Stay on the player with the folder list instead of dropping to an empty screen.
        Release(keepPresentation: true);
        EmptyTitle.Text = "Đã xem hết video";
        EmptyHint.Text = "Bấm Phát để xem lại từ đầu, hoặc chọn video khác trong danh sách.";
        Refresh();
        if (advance) _ = AutoAdvance();
    }

    private void PlaybackInterrupted(string message)
    {
        Release(keepPresentation: true);
        resumeAfterEarlyEnd = true;
        EmptyTitle.Text = "Không đọc được đoạn video này";
        EmptyHint.Text = message;
        Status.Text = lastPlaybackError = message;
        Refresh();
    }

    private bool Save(bool eof = false, bool checkpoint = false)
    {
        if (!ready || resumePending || (protectResumeProgress && !eof) || saved is null) return true;
        if (!eof && (!dirty || !SeekState.CanPersist(position, duration, saved.Position, false, confirmedZero))) return true;
        if (!eof && Stopwatch.GetElapsedTime(durationChanged).TotalSeconds < 1 && position > 0 &&
            position / duration >= preferences.Completion) return true;
        try
        {
            var total = double.IsFinite(duration) && duration > 0 ? duration : 0;
            var item = saved with { Position = eof ? total : position, Duration = total, Ended = saved.Ended || eof };
            saved = Write(item, record: eof || checkpoint);
            dirty = false;
            lastSave = Stopwatch.GetTimestamp();
            return true;
        }
        catch (Exception e)
        {
            Error("Không lưu được tiến độ xem. Hãy thử lại.", e);
            lastSave = Stopwatch.GetTimestamp();
            return false;
        }
    }

    private Progress Write(Progress item, bool manual = false, bool record = false)
    {
        if (database is null) throw new IOException("Không mở được cơ sở dữ liệu.");
        item = database.Save(item, manual, record);
        history[item.Path] = item;
        Refresh();
        return item;
    }

    private void Release(bool keepPresentation = false)
    {
        ResetTimelineExtras();
        ready = pendingEof = false;
        eofGate.Reset();
        seek.Reset();
        waitingSeekPosition = false;
        resumePending = dragging = false;
        Timeline.IsEnabled = false;
        Timeline.Tag = null;
        resumeAfterEarlyEnd = false;
        if (keepPresentation)
        {
            if (!SeekState.Valid(position, duration) && saved is not null)
            { position = saved.Position; duration = saved.Duration; }
            Timeline.Maximum = double.IsFinite(duration) && duration > 0 ? duration : 1;
            Timeline.Value = double.IsFinite(position) ? position : 0;
            Clock.Text = SeekState.Format(position);
            DurationText.Text = SeekState.Format(duration);
        }
        else
        {
            Timeline.Value = 0;
            Clock.Text = DurationText.Text = "–:–:–";
            duration = position = double.NaN;
        }
        SetPlayGlyph(true);
        StopAmbient();
        if (Timeline.IsMouseCaptured) Timeline.ReleaseMouseCapture();
        engine?.Dispose();
        engine = null;
        if (host is not null)
        {
            Surface.Children.Remove(host);
            host.Dispose();
            host = null;
        }
        Empty.Visibility = Visibility.Visible;
        if (!keepPresentation) MediaTitle.Text = "Chưa mở video";
        EmptyTitle.Text = "Chưa có video đang phát";
        EmptyHint.Text = "Mở một video, kéo thả tệp vào đây hoặc chọn từ thư viện.";
        activeSkip = null;
        SkipButton.Visibility = Visibility.Collapsed;
        Controls.Visibility = Visibility.Visible;
        ApplySidebar();
        RefreshHome();
    }

    private async void ClosePlayer(object? sender, CancelEventArgs e)
    {
        if (!previewDrained)
        {
            e.Cancel = true;
            if (closingPreview) return;
            closingPreview = true;
            CloseThumbnail();
            await System.Windows.Threading.Dispatcher.Yield();
            await thumbnailCache.DrainAsync();
            previewDrained = true;
            Close();
            return;
        }
        closingPreview = previewDrained = false;
        if (!Save(pendingEof && completionAtEof, checkpoint: true) && MessageBox.Show(this, "Không lưu được tiến độ. Bạn vẫn muốn thoát?",
                "Tiến độ chưa lưu", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        ++generation;
        timer.Stop();
        videoDiagnostics?.Stop();
        autoAdvance?.Cancel();
        playingFolder.Dispose();
        updateLifetime.Cancel();

        preferences.Volume = Volume.Value;
        ThemeEngine.StopCycle();
        try { PersistSettings(preferences); } catch (Exception ex) { Error("Không lưu được cài đặt.", ex); }
        Release();
        database?.Dispose();
    }

    private void PersistSettings(Preferences value)
    {
        if (database is null) value.Save();
        else database.SaveSettings(value);
    }

    private void RebuildEpisodes()
    {
        if (current is null) return;
        var candidates = folderFiles.Concat(missingFiles.Where(p => string.Equals(Path.GetDirectoryName(p),
            Path.GetDirectoryName(current), StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase);
        var ordered = MediaFiles.Order(candidates, episodeEdits, byEpisode: false);
        relatedFiles = MediaFiles.Related(current, ordered, episodeEdits);
        files = relatedFiles.Length > 0 ? relatedFiles : ordered;
        Refresh();
    }

    internal sealed record Episode(string Path, string Title, string Details, double Bar)
    {
        public string Label => Title;
    }
    private void Refresh()
    {
        if (Episodes is null || Search is null) return;
        var selected = (Episodes.SelectedItem as Episode)?.Path ?? current;
        IEnumerable<string> source = !recentView && files.Length > 0 ? files : history.Keys;
        var entries = source.Where(p => !hidden.Contains(p) && Path.GetFileName(p).Contains(Search.Text, StringComparison.CurrentCultureIgnoreCase))
            .Select(p =>
            {
                history.TryGetValue(p, out var progress);
                var metadata = MediaFiles.Metadata(p, episodeEdits);
                var title = episodeEdits.GetValueOrDefault(p)?.Title ?? Path.GetFileNameWithoutExtension(p);
                var prefix = metadata is null ? "" : $"Mùa {metadata.Season} · Tập {metadata.Number} · ";
                var state = missingFiles.Contains(p) || (!files.Contains(p, StringComparer.OrdinalIgnoreCase) && !File.Exists(p))
                    ? "Tệp không khả dụng" : p == errorPath ? "Lỗi phát"
                    : progress?.Mark > 0 ? "Đánh dấu đã xem"
                    : progress?.Watched(preferences.Completion) == true ? "Đã xem"
                    : progress?.Mark < 0 || progress?.Position is null or <= 0 ? "Chưa xem" : "Đang xem";
                var details = progress is not null && SeekState.Valid(progress.Position, progress.Duration)
                    ? $" · {progress.Position / progress.Duration:P0} · {SeekState.Format(progress.Duration)}" : "";
                var fraction = progress is not null && SeekState.Valid(progress.Position, progress.Duration) ? progress.Position / progress.Duration : 0;
                return new Episode(p, $"{(p == current && engine is not null ? "▶ " : "")}{prefix}{title}", state + details, Math.Round(Math.Clamp(fraction, 0, 1) * 250));
            }).ToArray();
        ListTitle.Text = !recentView && files.Length > 0 ? (relatedFiles.Length > 0 ? "Danh sách tập" : "Video trong thư mục") : "Xem gần đây";
        Episodes.ItemsSource = entries;
        Episodes.SelectedItem = entries.FirstOrDefault(p => p.Path == selected);
        RefreshHome();
    }

    private bool EpisodeAvailable(string path) => !hidden.Contains(path) && !missingFiles.Contains(path) && File.Exists(path);

    private async void Navigate(int step)
    {
        if (MediaFiles.Neighbor(current, files, step, EpisodeAvailable) is { } path) await OpenPath(path);
    }

    private void SaveEpisodeEdit(string path, EpisodeEdit edit)
    {
        if (database is null) throw new IOException("Không mở được cơ sở dữ liệu.");
        database.SaveEpisode(path, edit);
        episodeEdits[path] = edit;
    }

    private void EditEpisode(string path)
    {
        var edit = episodeEdits.GetValueOrDefault(path) ?? new EpisodeEdit();
        var metadata = MediaFiles.Metadata(path, episodeEdits);
        var series = new TextBox { Text = metadata?.Series ?? "" };
        var season = new TextBox { Text = (metadata?.Season ?? 1).ToString() };
        var number = new TextBox { Text = metadata?.Number.ToString() ?? "" };
        var title = new TextBox { Text = edit.Title ?? Path.GetFileNameWithoutExtension(path) };
        var order = new TextBox { Text = edit.Order?.ToString() ?? "" };
        var button = new Button { Content = "Lưu", IsDefault = true };
        var panel = new StackPanel { Margin = new Thickness(16) };
        foreach (var (label, field) in new[] { ("Tên nhóm", series), ("Mùa", season), ("Tập", number), ("Tiêu đề", title), ("Thứ tự ưu tiên (tùy chọn)", order) })
        {
            panel.Children.Add(new TextBlock { Text = label });
            panel.Children.Add(field);
        }
        panel.Children.Add(button);
        var dialog = Dialog("Sửa thông tin tập", panel);
        button.Click += (_, _) =>
        {
            var rank = 0;
            if (!int.TryParse(season.Text, out var seasonNumber) || seasonNumber < 0 ||
                !int.TryParse(number.Text, out var episodeNumber) || episodeNumber < 0 ||
                (order.Text.Length > 0 && (!int.TryParse(order.Text, out rank) || rank < 0)))
            {
                MessageBox.Show(dialog, "Nhập mùa, tập và thứ tự bằng số nguyên không âm.");
                return;
            }
            try
            {
                SaveEpisodeEdit(path, new(new(series.Text.Trim().Normalize(), seasonNumber, episodeNumber),
                    order.Text.Length == 0 ? null : rank, title.Text.Trim()));
                RebuildEpisodes();
                dialog.Close();
            }
            catch (Exception ex) { Error("Không lưu được thông tin tập.", ex); }
        };
        dialog.ShowDialog();
    }

    private void EpisodeMenu()
    {
        var menu = Episodes.ContextMenu!;
        menu.Items.Clear();
        if (Episodes.SelectedItem is not Episode item) return;
        Add(menu, "Sửa thông tin và thứ tự tập…", () => EditEpisode(item.Path));
        Add(menu, "Phát", async () => await OpenPath(item.Path));
        Add(menu, "Tiếp tục xem", async () => await OpenPath(item.Path, false));
        Add(menu, "Xem lại từ đầu", async () => await OpenPath(item.Path, true));
        Add(menu, "Đánh dấu đã xem", () => Mark(item.Path, 1));
        Add(menu, "Đánh dấu chưa xem", () => Mark(item.Path, -1));
        Add(menu, "Mở thư mục chứa tệp", () => Launch(Path.GetDirectoryName(item.Path)!));
        Add(menu, "Sao chép đường dẫn", () => Clipboard.SetText(item.Path));
        Add(menu, "Ẩn khỏi danh sách phiên này", () => { hidden.Add(item.Path); Refresh(); });
    }

    private void Mark(string path, int mark)
    {
        var file = new FileInfo(path);
        if (!file.Exists) { Status.Text = "Không tìm thấy tệp."; return; }
        try
        {
            var item = path == current && saved is not null ? saved : MediaIdentity.Resolve(file, MediaIdentity.Sample(file), history, database?.Indexed(path), allowMove: database?.ProfileId is null or History.DefaultProfile);
            item = item with { Mark = mark };
            item = Write(item, manual: true);
            if (path == current) saved = item;
        }
        catch (Exception e) { Error("Không cập nhật được trạng thái.", e); }
    }

    private async void OpenVideo(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Video|" + string.Join(";", MediaFiles.Extensions.Split(';').Select(x => "*" + x)) };
        if (dialog.ShowDialog(this) == true) await OpenPath(dialog.FileName);
    }
    private void OpenFolder(object sender, RoutedEventArgs e)
    {
        ShowPage(Page.Library);
        LibraryPage.AddFolder();
    }
    private async void ChooseEpisode(object sender, MouseButtonEventArgs e) { if (Episodes.SelectedItem is Episode item) await OpenPath(item.Path); }
    private async void EpisodeKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter && Episodes.SelectedItem is Episode item) await OpenPath(item.Path); }
    private void Filter(object sender, TextChangedEventArgs e) => Refresh();
    private void ToggleList(object sender, RoutedEventArgs e)
    {
        if (miniMode || focusMode) { SyncToggles(); return; }
        if (fullscreen) playlistOpenedInFullscreen = !playlistOpenedInFullscreen;
        else
        {
            sidebarOpen = Sidebar.Visibility != Visibility.Visible;
            narrowSidebarOverride = sidebarOpen;
            preferences.SidebarOpen = sidebarOpen;
            TrySaveSettings();
        }
        ApplySidebar(animate: true);
    }
    private void Previous(object sender, RoutedEventArgs e) => Navigate(-1);
    private void Next(object sender, RoutedEventArgs e) => Navigate(1);
    private async void PlayPause(object sender, RoutedEventArgs e)
    {
        if (engine is null && current is not null) await OpenPath(current, resumeAfterEarlyEnd ? false : null);
        else if (engine is null) { Status.Text = "Hãy mở video trước."; }
        else if (!ready || resumePending)
        {
            pauseOnLoad = !pauseOnLoad;
            SetPlayGlyph(pauseOnLoad);
        }
        else Command("cycle", "pause");
    }
    private void Stop(object sender, RoutedEventArgs e) { autoAdvance?.Cancel(); if (!Save(pendingEof && completionAtEof, checkpoint: true)) return; ++generation; Release(); Status.Text = "Đã dừng"; }
    private void VolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (engine is not null) Command("set", "volume", e.NewValue.ToString(CultureInfo.InvariantCulture));
        if (MuteButton is not null) MuteButton.Content = muted || e.NewValue <= 0 ? "\uE74F" : "\uE767";
    }
    private void ToggleMute(object sender, RoutedEventArgs e)
    {
        muted = !muted;
        Command("set", "mute", muted ? "yes" : "no");
        MuteButton.Content = muted || Volume.Value <= 0 ? "\uE74F" : "\uE767";
    }
    private void Fullscreen(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void Keys(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        if (key == Key.Tab && (fullscreen || focusMode)) { keyboardControls = true; Reveal(); }
        if (key == Key.Escape && autoAdvance is not null) { autoAdvance.Cancel(); e.Handled = true; return; }
        if (key == Key.Escape && (fullscreen || miniMode || focusMode))
        {
            if (fullscreen) ToggleFullscreen(); else if (miniMode) ToggleMini(); else ToggleFocus();
            e.Handled = true; return;
        }
        if (key == Key.F1) { ShowShortcuts(this, e); e.Handled = true; return; }
        if (key == Key.F11) { ToggleFullscreen(); e.Handled = true; return; }
        if (mods == ModifierKeys.Control)
        {
            Page? page = key switch { Key.D1 => Page.Home, Key.D2 => Page.Library, Key.D3 => Page.Player, Key.OemComma => Page.Settings, _ => null };
            if (page is { } target) { ShowPage(target); e.Handled = true; return; }
            if (key == Key.I) { ToggleMini(); e.Handled = true; return; }
            if (key == Key.T) { TogglePin(this, e); e.Handled = true; return; }
            if (key == Key.F && PlayerPage.IsVisible) { ToggleFocus(); e.Handled = true; return; }
            if (key == Key.O) { OpenVideo(this, e); e.Handled = true; return; }
        }
        if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.O) { OpenFolder(this, e); e.Handled = true; return; }
        if (mods == ModifierKeys.Alt && key == Key.Left && PlayerPage.IsVisible && !fullscreen) { ShowPage(Page.Library); e.Handled = true; return; }
        // Playback shortcuts only apply on the player page and never steal typing.
        if (!PlayerPage.IsVisible || e.OriginalSource is TextBox || e.OriginalSource is ComboBox || (key == Key.Space && e.OriginalSource is ButtonBase)) return;
        switch (key)
        {
            case Key.Space when mods == ModifierKeys.None: PlayPause(this, e); break;
            case Key.Left:
            case Key.Right:
                if (QuickSeekStep(mods) is not int step) return;
                if (Timeline.IsEnabled) QuickSeek(key == Key.Left ? -1 : 1, step);
                else if (ready && !resumePending && !seek.TimedOut) Status.Text = "Video hiện tại không hỗ trợ tua.";
                break;
            case Key.Up when mods == ModifierKeys.None: Volume.Value += 5; break;
            case Key.Down when mods == ModifierKeys.None: Volume.Value -= 5; break;
            case Key.F when mods == ModifierKeys.None: ToggleFullscreen(); break;
            case Key.L when mods == ModifierKeys.Control: ToggleList(this, e); break;
            case Key.S when mods == ModifierKeys.Control: Screenshot(this, e); break;
            case Key.OemPeriod when mods == ModifierKeys.None: Command("frame-step"); break;
            case Key.M when mods == ModifierKeys.None: ToggleMute(this, e); break;
            case Key.N when mods == ModifierKeys.None: Navigate(1); break;
            case Key.P when mods == ModifierKeys.None: Navigate(-1); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Jump(object sender, RoutedEventArgs e)
    {
        if (!Timeline.IsEnabled) { Status.Text = "Video hiện tại không hỗ trợ tua."; return; }
        var entry = new TextBox { Text = SeekState.Format(position), Margin = new Thickness(12) };
        var panel = new StackPanel();
        panel.Children.Add(entry);
        var ok = new Button { Content = "Tua", IsDefault = true, Margin = new Thickness(12) };
        panel.Children.Add(ok);
        var dialog = Dialog("Nhập hh:mm:ss", panel);
        ok.Click += (_, _) =>
        {
            var parts = entry.Text.Split(':');
            if (parts.Length == 3 && parts.All(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            {
                var seconds = int.Parse(parts[0]) * 3600d + int.Parse(parts[1]) * 60d + int.Parse(parts[2]);
                if (int.Parse(parts[1]) < 60 && int.Parse(parts[2]) < 60 && SeekState.Valid(seconds, duration)) { Queue(seconds); dialog.Close(); return; }
            }
            MessageBox.Show(dialog, "Thời điểm không hợp lệ.");
        };
        dialog.ShowDialog();
    }

    private double speed = 1;
    private void Speed(object sender, RoutedEventArgs e)
    {
        var menu = Popover((FrameworkElement)sender);
        menu.Items.Add(new MenuItem { Header = "Tốc độ phát", IsEnabled = false });
        foreach (var value in new[] { 2, 1.75, 1.5, 1.25, 1, 0.75, 0.5, 0.25 })
        {
            var item = new MenuItem { Header = value.ToString("0.0#", CultureInfo.CurrentCulture) + "×", IsCheckable = true, IsChecked = Math.Abs(speed - value) < .001 };
            item.Click += (_, _) => SetSpeed(value);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void SetSpeed(double value)
    {
        speed = value;
        SpeedButton.Content = value.ToString("0.0#", CultureInfo.InvariantCulture) + "×";
        if (engine is not null) Command("set", "speed", value.ToString(CultureInfo.InvariantCulture));
    }

    private void Screenshot(object sender, RoutedEventArgs e)
    {
        if (!ready) { Status.Text = "Hãy mở video trước."; return; }
        var dialog = new SaveFileDialog { Filter = "Ảnh PNG|*.png", FileName = "MKPlayer.png" };
        if (dialog.ShowDialog(this) == true) Command("screenshot-to-file", dialog.FileName, "subtitles");
    }

    private async Task AutoAdvance()
    {
        using var pending = new CancellationTokenSource();
        autoAdvance = pending;
        try
        {
            var next = MediaFiles.Neighbor(current, relatedFiles, 1, EpisodeAvailable, loopPlaylist);
            if (next is null) return;
            for (var i = Math.Clamp(preferences.NextDelay, 0, 30); i > 0; i--)
            {
                Status.Text = $"Tập tiếp theo sau {i} giây · Esc để hủy";
                await Task.Delay(1000, pending.Token);
            }
            pending.Token.ThrowIfCancellationRequested();
            autoAdvance = null;
            await OpenPath(next);
        }
        catch (OperationCanceledException) { Status.Text = "Đã hủy phát tập tiếp theo."; }
        finally { if (autoAdvance == pending) autoAdvance = null; }
    }

    private void PlaybackOptions(object sender, RoutedEventArgs e)
    {
        var menu = Popover((FrameworkElement)sender);
        var playback = new MenuItem { Header = "Phát" };
        AddItem(playback, "Tốc độ…", () => Speed(SpeedButton, e));
        AddItem(playback, "Đến thời điểm…", () => Jump(this, e));
        AddItem(playback, keyframeSeek ? "Chuyển sang tua chính xác" : "Tua nhanh theo keyframe", () =>
        {
            keyframeSeek = !keyframeSeek;
            Status.Text = keyframeSeek ? "Chế độ tua nhanh theo keyframe." : "Chế độ tua chính xác.";
        });
        AddItem(playback, "Tiến một khung hình", () => Command("frame-step"));
        AddItem(playback, "Bật/tắt lặp video", () => Command("cycle-values", "loop-file", "inf", "no"));
        AddItem(playback, loopPlaylist ? "Tắt lặp danh sách tập" : "Lặp danh sách tập", () => loopPlaylist = !loopPlaylist);
        AddItem(playback, "Dừng phát", () => Stop(this, e));
        menu.Items.Add(playback);
        var segments = new MenuItem { Header = "Mở đầu và phần kết" };
        foreach (var item in SkipMenuItems()) segments.Items.Add(item);
        menu.Items.Add(segments);
        var loop = new MenuItem { Header = "Lặp đoạn A–B" };
        AddItem(loop, $"Đặt A tại vị trí đang phát{PointLabel(loopA)}", () => SetLoopPoint(true));
        AddItem(loop, $"Đặt B tại vị trí đang phát{PointLabel(loopB)}", () => SetLoopPoint(false));
        AddItem(loop, loopEnabled ? "Tắt lặp A–B" : "Bật lặp A–B", () => ApplyLoop(!loopEnabled));
        AddItem(loop, "Xóa khoảng lặp", () => { ApplyLoop(false); loopA = loopB = null; RenderMarkers(); });
        menu.Items.Add(loop);
        var picture = new MenuItem { Header = "Hình ảnh" };
        AddItem(picture, "Chất lượng hình ảnh…", EditVideoQuality);
        AddItem(picture, "Tỷ lệ gốc", () => Command("set", "video-aspect-override", "-1"));
        AddItem(picture, "Tỷ lệ 16:9", () => Command("set", "video-aspect-override", "16:9"));
        AddItem(picture, "Tỷ lệ 4:3", () => Command("set", "video-aspect-override", "4:3"));
        AddItem(picture, "Chụp ảnh màn hình", () => Screenshot(this, e));
        menu.Items.Add(picture);
        menu.Items.Add(new Separator());
        Add(menu, "Chẩn đoán phát", PlaybackDiagnostics);
        Add(menu, "Cài đặt trình phát…", () => ShowPage(Page.Settings, "Phát"));
        menu.IsOpen = true;
    }

    /// <summary>Anchored popover menu: opens above controls in the player bar, auto-flips at screen edges.</summary>
    private ContextMenu Popover(FrameworkElement anchor)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = anchor.IsDescendantOf(Controls) ? PlacementMode.Top : PlacementMode.Bottom };
        menu.Opened += (_, _) => openMenus++;
        menu.Closed += (_, _) => { openMenus = Math.Max(0, openMenus - 1); Reveal(); };
        return menu;
    }
    private int openMenus;
    private bool AnyMenuOpen => openMenus > 0;

    private Window Dialog(string title, UIElement content) => new()
    {
        Title = title, Owner = this, Width = 390, SizeToContent = SizeToContent.Height,
        Background = Background, Foreground = Foreground, FontFamily = FontFamily, Tag = Tag,
        WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = content, ResizeMode = ResizeMode.NoResize
    };

    private static void Add(ContextMenu menu, string title, Action action)
    {
        var item = new MenuItem { Header = title };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    private void Launch(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception e) { Error("Không mở được mục đã chọn.", e); }
    }

    private void Command(params string[] command)
    {
        if (engine is null) { if (IsLoaded) Status.Text = "Hãy mở video trước."; return; }
        try { engine.Command(command); }
        catch (Exception e) { Error("Lệnh phát thất bại.", e); }
    }

    private void Error(string message, Exception e)
    {
        Status.Text = lastPlaybackError = message;
        Trace.TraceError("{0} {1} 0x{2:X8}", message, e.GetType().Name, e.HResult);
        if (!preferences.Diagnostics) return;
        try
        {
            Directory.CreateDirectory(History.Data);
            var log = new FileInfo(Path.Combine(History.Data, "diagnostics.jsonl"));
            if (log.Exists && log.Length > 512 * 1024) File.Move(log.FullName, log.FullName + ".old", true);
            var entry = new { time = DateTimeOffset.UtcNow, level = "error", message, type = e.GetType().Name, code = e.HResult };
            File.AppendAllText(log.FullName, System.Text.Json.JsonSerializer.Serialize(entry) + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}






























