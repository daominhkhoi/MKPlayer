using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MKPlayer;

/// <summary>Settings page. Every control applies immediately and persists through the host (no hidden Save step).</summary>
public partial class SettingsView : UserControl
{
    private MainWindow? host;
    private Preferences P => host!.Prefs;
    private string category = "Giao diện";
    private static readonly (string Name, string Glyph)[] Sections =
    [
        ("Giao diện", ""), ("Phát", ""), ("Nền ambient", ""),
        ("Thư viện", ""), ("Phím tắt", ""), ("Hiệu năng", ""), ("Giới thiệu", "")
    ];

    public SettingsView() => InitializeComponent();

    internal void Attach(MainWindow window)
    {
        host = window;
        Categories.Children.Clear();
        foreach (var (name, glyph) in Sections)
        {
            var button = new RadioButton { Content = name, Tag = glyph, GroupName = "SettingsNav", Margin = new Thickness(0, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Stretch };
            button.Style = (Style)FindResource("SegmentButton");
            button.Checked += (_, _) => { category = name; Render(); };
            Categories.Children.Add(button);
        }
    }

    internal void OnShown(string? target)
    {
        if (host is null) return;
        if (target is not null) category = target;
        foreach (RadioButton button in Categories.Children) if ((string)button.Content == category) button.IsChecked = true;
        Render();
    }

    private void Render()
    {
        if (host is null) return;
        Body.Children.Clear();
        Scroller.ScrollToTop();
        Title(category);
        switch (category)
        {
            case "Giao diện": Appearance(); break;
            case "Phát": Playback(); break;
            case "Nền ambient": Ambient(); break;
            case "Thư viện": Library(); break;
            case "Phím tắt": Shortcuts(); break;
            case "Hiệu năng": Performance(); break;
            default: About(); break;
        }
    }

    private void Save() => host!.SaveSettings();

    // ================= Appearance / Theme Engine =================
    private void Appearance()
    {
        Caption("Đổi chủ đề áp dụng ngay, không cần khởi động lại.");
        Heading("Chủ đề");
        var wrap = new WrapPanel();
        foreach (var theme in ThemeEngine.Presets) wrap.Children.Add(Swatch(theme));
        Body.Children.Add(wrap);

        Heading("Khôi phục");
        var actions = new WrapPanel();
        actions.Children.Add(Button("Khôi phục giao diện mặc định", "", true, () =>
        {
            if (MessageBox.Show(Window.GetWindow(this)!, "Khôi phục chủ đề và ambient về mặc định? Lịch sử xem không bị ảnh hưởng.",
                "Khôi phục", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            P.ThemeName = ThemeEngine.Presets[0].Name;
            P.Ambient = AmbientSettings.Balanced;
            Save(); host!.ApplyTheme(); host.RefreshAmbient(); Render();
        }, "Khôi phục giao diện|Đưa giao diện về mặc định. Không xóa lịch sử xem.", danger: true));
        Body.Children.Add(actions);
    }

    private FrameworkElement Swatch(ThemeSpec theme)
    {
        var palette = ThemeEngine.Resolve(theme);
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var c in new[] { palette.Background, palette.Surface, palette.Accent, palette.Accent2 })
            dots.Children.Add(new Ellipse { Width = 16, Height = 16, Margin = new Thickness(0, 0, 4, 0), Fill = new SolidColorBrush(c), Stroke = new SolidColorBrush(palette.Stroke) });
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = theme.Name, FontWeight = FontWeights.SemiBold });
        content.Children.Add(dots);
        var selected = P.ThemeName == theme.Name;
        var button = new RadioButton { Content = content, GroupName = "Themes", IsChecked = selected, Width = 200, Margin = new Thickness(0, 0, 10, 10) };
        Help.SetText(button, $"{theme.Name}|{(theme.Neon ? "Có hiệu ứng neon. " : "")}{(theme.Light ? "Nền sáng." : "Nền tối.")} Bấm để áp dụng ngay.");
        button.Checked += (_, _) =>
        {
            if (P.ThemeName == theme.Name) return;
            P.ThemeName = theme.Name;
            Save(); host!.ApplyTheme();
            Dispatcher.BeginInvoke(Render);
        };
        return button;
    }

    // ================= Playback =================
    private void Playback()
    {
        Heading("Tiếp tục xem");
        SwitchRow("Tự động tiếp tục từ vị trí đã lưu", "Không hỏi lại khi mở video đang xem dở.", P.AutoResume, v => { P.AutoResume = v; Save(); });
        SwitchRow("Tự động phát tập tiếp theo", "Khi hết tập, mở tập kế tiếp trong cùng series.", P.AutoNext, v => { P.AutoNext = v; Save(); });
        SliderRow("Đếm ngược trước tập tiếp theo", "Có thời gian bấm Esc để hủy (giây).", 0, 30, P.NextDelay, "0' giây'", v => { P.NextDelay = (int)v; Save(); });
        SliderRow("Ngưỡng đánh dấu đã xem", "Phần trăm thời lượng để coi là đã xem xong.", 50, 100, P.Completion * 100, "0'%'", v => { P.Completion = v / 100; Save(); host!.ApplyPlaybackSettings(); });

        Heading("Tua nhanh");
        Caption("Bước tua dùng cho hai nút ⟲ ⟳ trên thanh phát. Phím tắt luôn có đủ 5 mức.");
        var steps = new WrapPanel();
        foreach (var seconds in MainWindow.SeekSteps)
        {
            var option = new RadioButton { Content = MainWindow.SeekLabel(seconds), GroupName = "SeekStep", IsChecked = P.SeekSeconds == seconds, Style = (Style)FindResource("SegmentButton") };
            option.Checked += (_, _) => host!.SetSeekInterval(seconds);
            steps.Children.Add(option);
        }
        Body.Children.Add(steps);

        Heading("Cửa sổ");
        SwitchRow("Luôn trên cùng", "Giữ cửa sổ MK Player phía trên các ứng dụng khác. Áp dụng cho cả cửa sổ nhỏ (Ctrl+T).", P.MiniTopmost, v => { P.MiniTopmost = v; Save(); host!.ApplyTopmost(); });

        Heading("Giải mã và hình ảnh");
        SwitchRow("Giải mã phần cứng", "Dùng GPU để giải mã, giảm tải CPU. Áp dụng khi mở video tiếp theo.", P.Hardware, v => { P.Hardware = v; Save(); });
        Body.Children.Add(Button("Chất lượng hình ảnh…", "", false, () => host!.OpenVideoQuality(), "Chất lượng hình ảnh|Cấu hình kết xuất, làm nét, giảm dải màu."));
    }

    // ================= Ambient =================
    private void Ambient()
    {
        var a = P.Ambient;
        Caption("Màu và ánh sáng từ chính khung hình đang phát lan nhẹ ra vùng quanh video. Video gốc không bị thay đổi.");
        SwitchRow("Bật nền ambient", "Lấy mẫu khung hình độ phân giải thấp, làm mờ và trải ra quanh video.", a.Enabled, v => SetAmbient(P.Ambient with { Enabled = v }));
        Heading("Kiểu hiển thị");
        var presets = new WrapPanel();
        foreach (var preset in AmbientSettings.Presets.Append(a with { Preset = "Tùy chỉnh" }))
        {
            var option = new RadioButton { Content = preset.Preset, GroupName = "AmbientPreset", IsChecked = a.Preset == preset.Preset, Style = (Style)FindResource("SegmentButton") };
            option.Checked += (_, _) => { if (P.Ambient.Preset != preset.Preset) { SetAmbient(preset with { Enabled = P.Ambient.Enabled, Dynamic = P.Ambient.Dynamic, PowerSaving = P.Ambient.PowerSaving }); Render(); } };
            presets.Children.Add(option);
        }
        Body.Children.Add(presets);
        Heading("Tinh chỉnh");
        SliderRow("Cường độ hiệu ứng", "Độ rõ của vùng ánh sáng quanh video.", 0, 100, a.Strength * 100, "0'%'", v => SetAmbient(P.Ambient with { Strength = v / 100, Preset = "Tùy chỉnh" }));
        SliderRow("Độ mờ", "Mờ nhiều cho ánh sáng mềm, mờ ít để giữ chi tiết.", 0, 120, a.Blur, "0", v => SetAmbient(P.Ambient with { Blur = v, Preset = "Tùy chỉnh" }));
        SliderRow("Độ bão hòa màu", "Tăng hoặc giảm độ rực của màu lan tỏa.", 0, 200, a.Saturation * 100, "0'%'", v => SetAmbient(P.Ambient with { Saturation = v / 100, Preset = "Tùy chỉnh" }));
        SliderRow("Độ lan tỏa", "Khoảng trống quanh video dành cho ánh sáng.", 0, 25, a.Spread * 100, "0'%'", v => SetAmbient(P.Ambient with { Spread = v / 100, Preset = "Tùy chỉnh" }));
        SliderRow("Độ mượt chuyển màu", "Thời gian chuyển giữa hai khung mẫu (mili giây).", 0, 2000, a.SmoothnessMs, "0' ms'", v => SetAmbient(P.Ambient with { SmoothnessMs = (int)v, Preset = "Tùy chỉnh" }));
        Heading("Chế độ cập nhật");
        SwitchRow("Động (theo cảnh phim)", "Tắt để giữ một màu tĩnh lấy từ đầu video, nhẹ hơn.", a.Dynamic, v => SetAmbient(P.Ambient with { Dynamic = v }));
        SwitchRow("Chế độ hiệu năng", "Lấy mẫu mỗi 3 giây thay vì 1 giây. Tự bật khi dùng cấu hình Tiết kiệm pin.", a.PowerSaving, v => SetAmbient(P.Ambient with { PowerSaving = v }));
    }

    private void SetAmbient(AmbientSettings value) { P.Ambient = value; Save(); host!.RefreshAmbient(); }

    // ================= Library =================
    private void Library()
    {
        Caption($"{P.Folders.Length} thư mục đã lưu. Thêm, quét, gỡ thư mục trong trang Thư viện. Gỡ thư mục không xóa tệp trên máy.");
        Body.Children.Add(Button("Mở Thư viện", "", false, () => host!.ShowPage(Page.Library), "Thư viện|Quản lý thư mục đã lưu."));
        Heading("Quét");
        SwitchRow("Quét lại khi khởi động", "Tự quét tăng dần các thư mục đã lưu khi mở ứng dụng (chạy nền, có thể hủy).", P.RescanOnStart, v => { P.RescanOnStart = v; Save(); });
        Heading("Phân loại thủ công");
        Caption(P.FolderKinds.Count == 0 ? "Chưa có thư mục nào được sửa phân loại." : string.Join("\n", P.FolderKinds.Select(k => $"{k.Key} → {MediaClassifier.Label(k.Value)}")));
        if (P.FolderKinds.Count > 0)
            Body.Children.Add(Button("Bỏ mọi phân loại thủ công", "", true, () => { P.FolderKinds.Clear(); Save(); Render(); }, "Bỏ phân loại thủ công|Để MK Player tự nhận diện lại. Không ảnh hưởng tiến độ xem.", danger: true));
    }

    // ================= Shortcuts =================
    private void Shortcuts()
    {
        Caption("Phím tắt không hoạt động khi đang gõ chữ trong ô tìm kiếm.");
        var rows = new (string, string)[]
        {
            ("Space", "Phát / tạm dừng"), ("← →", "Tua 5 giây"), ("Shift + ← →", "Tua 10 giây"), ("Alt + ← →", "Tua 30 giây"),
            ("Ctrl + Alt + ← →", "Tua 1 phút"), ("Ctrl + Shift + Alt + ← →", "Tua 10 phút"), ("↑ ↓", "Âm lượng"), ("M", "Tắt tiếng"),
            ("N / P", "Tập tiếp / trước"), ("F11 / F / nhấp đúp", "Toàn màn hình"), ("Esc", "Thoát toàn màn hình, cửa sổ nhỏ"),
            ("Ctrl + T", "Luôn trên cùng"), ("Ctrl + I", "Cửa sổ nhỏ"), ("Ctrl + L", "Danh sách tập"),
            ("Ctrl + O", "Mở video"), ("Ctrl + Shift + O", "Mở thư mục"), ("Ctrl + S", "Chụp khung hình"), ("Ctrl + 1 / 2 / 3 / ,", "Chuyển trang"), ("F1", "Trợ giúp")
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var key = new TextBlock { Text = rows[i].Item1, FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 5, 0, 5) };
            key.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            var text = new TextBlock { Text = rows[i].Item2, Margin = new Thickness(0, 5, 0, 5) };
            Grid.SetRow(key, i); Grid.SetRow(text, i); Grid.SetColumn(text, 1);
            grid.Children.Add(key); grid.Children.Add(text);
        }
        Body.Children.Add(Card(grid));
    }

    // ================= Performance =================
    private void Performance()
    {
        SwitchRow("Tiết kiệm pin", "Giảm chất lượng kết xuất, ambient cập nhật chậm hơn. Áp dụng khi mở video tiếp theo.", P.Video.LowPower,
            v => { P.Video = P.Video with { Preset = v ? QualityPreset.PowerSaving : QualityPreset.Balanced }; Save(); host!.ApplyPlaybackSettings(); host.ApplyTheme(); host.RefreshAmbient(); });
        SwitchRow("Giảm chuyển động", "Tắt hoạt ảnh chuyển trang và hiệu ứng mờ dần.", P.ReduceMotion,
            v => { P.ReduceMotion = v; Save(); host!.ApplyPlaybackSettings(); host.ApplyTheme(); });
    }

    // ================= About =================
    private void About()
    {
        var version = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "?";
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        brand.Children.Add(new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/MKPlayer.png")), Width = 72, Height = 72, Margin = new Thickness(0, 0, 18, 0) });
        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(new TextBlock { Text = "MK Player", FontSize = 26, FontWeight = FontWeights.SemiBold });
        name.Children.Add(new TextBlock { Text = "Your Cinema. Your Way.", Style = (Style)FindResource("Caption"), FontSize = 14 });
        brand.Children.Add(name);
        Body.Children.Add(brand);
        Caption($"Phiên bản {version} · Tác giả: Minh Khôi (MK) · Trình phát video ngoại tuyến cho Windows · libmpv (LGPL) · SQLite");
        Caption("Trước đây có tên NEXUS Player. Dữ liệu cũ được tự chuyển sang thư mục MK Player ở lần mở đầu tiên; thư mục cũ được giữ nguyên.");
        Heading("Cập nhật");
        SwitchRow("Tự kiểm tra bản cập nhật", "Khi mở ứng dụng, hỏi GitHub xem có bản mới không. Chỉ đọc trang phát hành, không gửi dữ liệu của bạn.",
            P.CheckUpdates, v => { P.CheckUpdates = v; Save(); });
        Body.Children.Add(Button("Kiểm tra cập nhật ngay", "", false, () => _ = host!.CheckForUpdates(manual: true),
            "Kiểm tra cập nhật|Có bản mới thì Trang chủ hiện nút Cập nhật."));
        Heading("Dữ liệu");
        Caption($"Lịch sử, tiến độ và cài đặt lưu tại: {MainWindow.DataFolder}");
        var row = new WrapPanel();
        row.Children.Add(Button("Mở thư mục dữ liệu", "", false, () => host!.LaunchTarget(MainWindow.DataFolder), "Thư mục dữ liệu|Mở nơi lưu cơ sở dữ liệu để sao lưu."));
        row.Children.Add(Button("Ứng dụng mặc định của Windows", "", false, () => host!.LaunchTarget("ms-settings:defaultapps"), "Ứng dụng mặc định|Chọn trình phát cho MKV/MP4 trong Cài đặt Windows."));
        Body.Children.Add(row);
    }

    // ================= building blocks =================
    private void Title(string text) => Body.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("PageTitle"), Margin = new Thickness(0, 0, 0, 6) });
    private void Heading(string text) => Body.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("SectionTitle") });
    private void Caption(string text) => Body.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("Caption"), Margin = new Thickness(0, 0, 0, 8) });

    private Border Card(UIElement child) => new() { Style = (Style)FindResource("Card"), Child = child, Margin = new Thickness(0, 0, 0, 8) };

    private void SwitchRow(string label, string description, bool value, Action<bool> changed, bool enabled = true)
    {
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold });
        text.Children.Add(new TextBlock { Text = description, Style = (Style)FindResource("Caption") });
        var toggle = new CheckBox { Content = text, IsChecked = value, Style = (Style)FindResource("Switch"), IsEnabled = enabled };
        System.Windows.Automation.AutomationProperties.SetName(toggle, label);
        System.Windows.Automation.AutomationProperties.SetHelpText(toggle, description);
        toggle.Checked += (_, _) => changed(true);
        toggle.Unchecked += (_, _) => changed(false);
        Body.Children.Add(Card(toggle));
    }

    private void SliderRow(string label, string description, double min, double max, double value, string format, Action<double> changed, bool enabled = true)
    {
        var slider = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Width = 260, IsEnabled = enabled, SmallChange = 1, LargeChange = Math.Max(1, (max - min) / 10) };
        System.Windows.Automation.AutomationProperties.SetName(slider, label);
        var shown = new TextBlock { Width = 70, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        shown.Text = slider.Value.ToString(format, CultureInfo.CurrentCulture);
        var pending = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        pending.Tick += (_, _) => { pending.Stop(); changed(Math.Round(slider.Value)); };
        slider.ValueChanged += (_, _) => { shown.Text = slider.Value.ToString(format, CultureInfo.CurrentCulture); pending.Stop(); pending.Start(); };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(slider); right.Children.Add(shown);
        var text = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        text.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold });
        text.Children.Add(new TextBlock { Text = description, Style = (Style)FindResource("Caption") });
        var row = new DockPanel { IsEnabled = enabled, Opacity = enabled ? 1 : .5 };
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right); row.Children.Add(text);
        Body.Children.Add(Card(row));
    }

    private Button Button(string text, string glyph, bool secondary, Action action, string help, bool danger = false)
    {
        var button = new Button { Content = text, Tag = glyph, Margin = new Thickness(0, 4, 8, 8), HorizontalAlignment = HorizontalAlignment.Left };
        if (danger) button.Style = (Style)FindResource("DangerButton");
        Help.SetText(button, help);
        button.Click += (_, _) => action();
        return button;
    }
}
