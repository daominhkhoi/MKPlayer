using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MKPlayer;

public partial class MainWindow
{
    private void EditVideoQuality()
    {
        var old = preferences.Video;
        var panel = new StackPanel { Margin = new Thickness(12) };
        ComboBox Choices(string label, string[] choices, int index)
        {
            panel.Children.Add(new TextBlock { Text = label });
            var field = new ComboBox { ItemsSource = choices, SelectedIndex = index };
            panel.Children.Add(field);
            return field;
        }
        CheckBox Flag(string label, bool enabled)
        {
            var field = new CheckBox { Content = label, IsChecked = enabled };
            panel.Children.Add(field);
            return field;
        }
        TextBox Number(string label, int value)
        {
            panel.Children.Add(new TextBlock { Text = label });
            var field = new TextBox { Text = value.ToString() };
            panel.Children.Add(field);
            return field;
        }
        var preset = Choices("Cấu hình", ["Cân bằng", "Tiết kiệm pin", "Chất lượng cao", "Tùy chỉnh"], (int)old.Preset);
        string[] aspects = ["-1", "16:9", "4:3", "21:9"];
        var aspect = Choices("Tỷ lệ hình ảnh", ["Tỷ lệ gốc", "16:9", "4:3", "21:9"], Math.Max(0, Array.IndexOf(aspects, old.Aspect)));
        var scaling = Flag("Tùy chỉnh · Nội suy tỷ lệ chất lượng cao", old.QualityScaling);
        var deband = Flag("Tùy chỉnh · Giảm dải màu", old.Deband);
        var dither = Flag("Tùy chỉnh · Dithering", old.Dither);
        var interpolate = Flag("Tùy chỉnh · Nội suy theo màn hình", old.Interpolate);
        var sharpen = Number("Tùy chỉnh · Làm nét (0–100, tùy bộ kết xuất)", old.Sharpen);
        var hardware = Flag("Cho phép libmpv tự chọn giải mã phần cứng", preferences.Hardware);
        panel.Children.Add(new TextBlock { Text = "Thiết lập kết xuất và giải mã áp dụng từ lần mở video tiếp theo.", TextWrapping = TextWrapping.Wrap });
        var save = new Button { Content = "Lưu", IsDefault = true };
        panel.Children.Add(save);
        var dialog = Dialog("Chất lượng hình ảnh", new ScrollViewer { Content = panel, MaxHeight = 470 });
        save.Click += (_, _) =>
        {
            if (!int.TryParse(sharpen.Text, out var strength) || strength is < 0 or > 100)
            {
                MessageBox.Show(dialog, "Làm nét phải từ 0 đến 100.");
                return;
            }
            var previousHardware = preferences.Hardware;
            preferences.Video = new((QualityPreset)preset.SelectedIndex, aspects[aspect.SelectedIndex], deband.IsChecked == true,
                strength, dither.IsChecked == true, interpolate.IsChecked == true, scaling.IsChecked == true);
            preferences.Hardware = hardware.IsChecked == true;
            try { PersistSettings(preferences); }
            catch (Exception ex)
            {
                preferences.Video = old;
                preferences.Hardware = previousHardware;
                Error("Không lưu được tùy chọn hình ảnh.", ex);
                return;
            }
            Tag = !preferences.ReduceMotion && !preferences.Video.LowPower && SystemParameters.ClientAreaAnimation;
            dialog.Close();
        };
        dialog.ShowDialog();
    }
}
