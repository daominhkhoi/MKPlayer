using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace MKPlayer;

/// <summary>
/// Audio-only track preferences. Subtitle fields from Wave 6 were retired in 2.1: old JSON keys are ignored on load,
/// so stored settings stay readable.
/// </summary>
internal sealed record TrackPreferences(string Audio = "")
{
    public void Apply(IMediaEngine player)
    {
        player.Command("set", "alang", Audio);
        player.Command("set", "sid", "no");
        player.Command("set", "sub-auto", "no");
    }
}

public partial class MainWindow
{
    /// <summary>Audio popover: content mode presets first (simple), then the actual audio streams.</summary>
    private void AudioMenu(object sender, RoutedEventArgs e)
    {
        var menu = Popover((FrameworkElement)sender);
        menu.Items.Add(new MenuItem { Header = "Chế độ âm thanh", IsEnabled = false });
        foreach (var mode in AudioPresets.All)
        {
            var item = new MenuItem { Header = mode.Name, IsCheckable = true, IsChecked = preferences.AudioPreset == mode.Id };
            Help.SetText(item, $"{mode.Name}|{mode.Description}");
            item.Click += (_, _) =>
            {
                preferences.AudioPreset = mode.Id;
                TrySaveSettings();
                ApplyAudioPreset();
            };
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var streams = new MenuItem { Header = "Luồng âm thanh" };
        if (ready && engine is { } player)
        {
            AddItem(streams, "Tắt âm thanh", () => Command("set", "aid", "no"));
            var count = player.Number("track-list/count");
            for (var i = 0; i < count && i < 256; i++)
            {
                var prefix = $"track-list/{i}/";
                string? Read(string name) => player.Read(prefix + name);
                if (Read("type") != "audio" || Read("id") is not { } id) continue;
                var channels = Read("demux-channel-count");
                var label = string.Join(" · ", new[] { Read("title") ?? $"Luồng {id}", Read("lang") ?? "Chưa rõ ngôn ngữ",
                    Read("codec"), channels is null or "0" ? null : $"{channels} kênh" }.Where(x => !string.IsNullOrWhiteSpace(x)));
                var item = new MenuItem { Header = label, IsCheckable = true, IsChecked = Read("selected") == "yes" };
                item.Click += (_, _) => Command("set", "aid", id);
                streams.Items.Add(item);
            }
        }
        else streams.IsEnabled = false;
        menu.Items.Add(streams);
        Add(menu, "Cài đặt âm thanh…", () => ShowPage(Page.Settings, "Âm thanh"));
        menu.IsOpen = true;
    }
}
