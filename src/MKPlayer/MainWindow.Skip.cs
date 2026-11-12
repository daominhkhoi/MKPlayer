using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace MKPlayer;

public partial class MainWindow
{
    private readonly IntroOutroService skipController = new();
    private SkipRules? episodeSkip, seasonSkip, seriesSkip;
    private (double End, bool Intro)? activeSkip;

    private string? EpisodeSkipKey => saved?.MediaId is { } id ? "media:" + id : null;

    private string? TemplateKey(bool season)
    {
        if (current is null || MediaFiles.Metadata(current, episodeEdits) is not { } episode) return null;
        var folder = MediaFiles.SeriesDirectory(current);
        var title = episode.Series.Normalize().ToUpperInvariant();
        return $"template:{folder.Length}:{folder.ToUpperInvariant()}:{title.Length}:{title}:{(season ? episode.Season : -1)}";
    }

    private void RefreshSkipRules()
    {
        episodeSkip = seasonSkip = seriesSkip = null;
        skipController.Reset();
        activeSkip = null;
        SkipButton.Visibility = Visibility.Collapsed;
        try
        {
            if (EpisodeSkipKey is { } key) episodeSkip = database?.ReadSkip(key);
            if (TemplateKey(true) is { } season) seasonSkip = database?.ReadSkip(season);
            if (TemplateKey(false) is { } series) seriesSkip = database?.ReadSkip(series);
        }
        catch (Exception ex) { Error("Không đọc được mốc mở đầu và kết.", ex); }
    }

    private void UpdateSkip()
    {
        activeSkip = Timeline.IsEnabled && !seek.Busy && !seek.TimedOut && !dragging && !resumePending && !loopEnabled && !pendingEof
            ? skipController.Active(IntroOutroService.Resolve(episodeSkip, seasonSkip, seriesSkip, duration), position, duration)
            : null;
        if (activeSkip is { } segment && preferences.SkipMode == SkipMode.Automatic && !paused)
        {
            SkipSegment(this, new RoutedEventArgs());
            return;
        }
        SkipButton.Visibility = activeSkip is not null && preferences.SkipMode != SkipMode.Manual ? Visibility.Visible : Visibility.Collapsed;
        if (activeSkip is not { } visible || SkipButton.Visibility != Visibility.Visible) return;
        SkipButton.Content = visible.Intro ? "▶ Bỏ qua mở đầu" : "▶ Bỏ qua phần kết";
        if (fullscreen && Controls.Visibility != Visibility.Visible) Reveal();
    }

    private void SkipSegment(object sender, RoutedEventArgs e)
    {
        if (activeSkip is not { } segment || seek.Busy || loopEnabled || !Timeline.IsEnabled) return;
        skipController.Attempt(segment.End);
        activeSkip = null;
        SkipButton.Visibility = Visibility.Collapsed;
        Queue(segment.End, exact: true);
    }

    private IEnumerable<object> SkipMenuItems()
    {
        var menu = new MenuItem();
        foreach (var (mode, label) in new[] { (SkipMode.Button, "Hiện nút bỏ qua"),
            (SkipMode.Automatic, "Tự bỏ qua đoạn đã xác nhận"), (SkipMode.Manual, "Chỉ bỏ qua qua menu") })
        {
            var item = new MenuItem { Header = label, IsCheckable = true, IsChecked = preferences.SkipMode == mode };
            item.Click += (_, _) =>
            {
                var old = preferences.SkipMode;
                preferences.SkipMode = mode;
                try { PersistSettings(preferences); }
                catch (Exception ex) { preferences.SkipMode = old; Error("Không lưu được chế độ bỏ qua.", ex); }
            };
            menu.Items.Add(item);
        }
        if (activeSkip is { } segment)
            AddItem(menu, segment.Intro ? "Bỏ qua mở đầu" : "Bỏ qua phần kết", () => SkipSegment(this, new RoutedEventArgs()));
        if (ready && duration > 0 && database is not null && EpisodeSkipKey is { } episode)
        {
            AddItem(menu, "Sửa mốc tập này…", () => EditSkip(episode, episodeSkip ?? IntroOutroService.Resolve(null, seasonSkip, seriesSkip, duration), false));
            AddItem(menu, "Xóa mốc riêng của tập", () => SaveSkip([episode], null));
            AddItem(menu, "Loại trừ tập này khỏi mẫu", () => SaveSkip([episode], new(duration, null, null, true)));
            if (TemplateKey(true) is { } season) AddItem(menu, "Sửa mẫu theo mùa…", () => EditSkip(season, seasonSkip, true));
            if (TemplateKey(false) is { } series) AddItem(menu, "Sửa mẫu theo loạt phim…", () => EditSkip(series, seriesSkip, true));
            if (relatedFiles.Any(path => !string.Equals(path, current, StringComparison.OrdinalIgnoreCase)))
                AddItem(menu, "Áp dụng mốc cho các tập đã chọn…", ApplySkipToEpisodes);
        }
        if (!ready) menu.Items.Add(new MenuItem { Header = "Mở video để đặt mốc mở đầu / phần kết", IsEnabled = false });
        var items = menu.Items.Cast<object>().ToList();
        menu.Items.Clear();
        return items;
    }

    private bool SaveSkip(IEnumerable<string> keys, SkipRules? rules)
    {
        if (database is null) return false;
        try { database.WriteSkip(keys, rules); RefreshSkipRules(); return true; }
        catch (Exception ex) { Error("Không lưu được mốc bỏ qua.", ex); return false; }
    }

    private void EditSkip(string key, SkipRules? rules, bool template)
    {
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = "Nhập giây. Bỏ trống cả hai ô để xóa đoạn.", TextWrapping = TextWrapping.Wrap });
        TextBox Field(string name, double? seconds)
        {
            panel.Children.Add(new TextBlock { Text = name });
            var field = new TextBox { Text = seconds?.ToString("0.###", CultureInfo.CurrentCulture) ?? "" };
            System.Windows.Automation.AutomationProperties.SetName(field, name);
            panel.Children.Add(field);
            var use = new Button { Content = "Lấy vị trí đang phát", HorizontalAlignment = HorizontalAlignment.Left };
            use.Click += (_, _) => { if (double.IsFinite(position)) field.Text = position.ToString("0.###", CultureInfo.CurrentCulture); };
            panel.Children.Add(use);
            return field;
        }
        var a = Field("Mở đầu · bắt đầu", rules?.Intro?.Start);
        var b = Field("Mở đầu · kết thúc", rules?.Intro?.End);
        var c = Field("Phần kết · bắt đầu", rules?.Outro?.Start);
        var d = Field("Phần kết · kết thúc", rules?.Outro?.End);
        var save = new Button { Content = "Lưu mốc", IsDefault = true };
        panel.Children.Add(save);
        var dialog = Dialog("Mốc mở đầu và phần kết", new ScrollViewer { Content = panel, MaxHeight = 480, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var mediaGeneration = generation;
        var mediaDuration = duration;
        save.Click += (_, _) =>
        {
            if (mediaGeneration != generation) { dialog.Close(); return; }
            bool Parse(TextBox start, TextBox end, out SkipRange? range)
            {
                range = null;
                if (string.IsNullOrWhiteSpace(start.Text) && string.IsNullOrWhiteSpace(end.Text)) return true;
                if (!double.TryParse(start.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var from) ||
                    !double.TryParse(end.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var to)) return false;
                range = new(from, to);
                return IntroOutroService.Valid(range, mediaDuration);
            }
            if (!Parse(a, b, out var intro) || !Parse(c, d, out var outro) ||
                (intro is not null && outro is not null && intro.End > outro.Start))
            {
                MessageBox.Show(dialog, "Các mốc phải nằm trong video, theo thứ tự và không chồng lấn.");
                return;
            }
            var next = new SkipRules(mediaDuration, intro, outro);
            if (template && !IntroOutroService.Fits(next, mediaDuration))
            {
                MessageBox.Show(dialog, "Mẫu phải có đoạn mở đầu trong 35% đầu (tối đa 240 giây) và phần kết trong 35% cuối.");
                return;
            }
            if (SaveSkip([key], intro is null && outro is null ? null : next)) dialog.Close();
        };
        dialog.ShowDialog();
    }

    private void ApplySkipToEpisodes()
    {
        var rules = IntroOutroService.Resolve(episodeSkip, seasonSkip, seriesSkip, duration);
        if (rules is null || rules.Excluded || rules.Intro is null && rules.Outro is null || database is null)
        {
            Status.Text = "Hãy lưu mốc trước khi áp dụng cho tập khác.";
            return;
        }
        var mediaGeneration = generation;
        var candidates = relatedFiles.Where(path => !string.Equals(path, current, StringComparison.OrdinalIgnoreCase))
            .Select(path =>
            {
                var indexed = database.Indexed(path);
                var progress = history.GetValueOrDefault(path);
                return (Path: path, Id: indexed?.Id ?? progress?.MediaId, Duration: indexed is { Duration: > 0 } ? indexed.Duration : progress?.Duration ?? 0);
            })
            .Where(item => item.Id is not null && IntroOutroService.Fits(rules, item.Duration))
            .ToArray();
        if (candidates.Length == 0) { Status.Text = "Chưa có tập khác với thời lượng đã biết và phù hợp."; return; }
        var list = new ListBox { SelectionMode = SelectionMode.Extended, MaxHeight = 300 };
        foreach (var item in candidates) list.Items.Add(new ListBoxItem { Content = Path.GetFileName(item.Path), Tag = "media:" + item.Id });
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = "Chọn các tập phù hợp. Mốc riêng của tập đã chọn sẽ được thay thế.", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(list);
        var apply = new Button { Content = "Áp dụng", IsDefault = true };
        panel.Children.Add(apply);
        var dialog = Dialog("Áp dụng mốc cho các tập", panel);
        apply.Click += (_, _) =>
        {
            if (mediaGeneration != generation) { dialog.Close(); return; }
            if (list.SelectedItems.Count == 0) return;
            if (SaveSkip(list.SelectedItems.Cast<ListBoxItem>().Select(item => (string)item.Tag), rules)) dialog.Close();
        };
        dialog.ShowDialog();
    }
}
