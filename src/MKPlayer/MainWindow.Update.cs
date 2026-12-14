using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;

namespace MKPlayer;

public partial class MainWindow
{
    private UpdateInfo? availableUpdate;
    private bool updateBusy;
    private readonly CancellationTokenSource updateLifetime = new();

    internal async Task CheckForUpdates(bool manual)
    {
        try
        {
            var info = await Updater.CheckAsync(updateLifetime.Token);
            availableUpdate = info is not null && Updater.IsNewer(info, Updater.Current) ? info : null;
            HomePage.ShowUpdate(availableUpdate);
            if (availableUpdate is { } update)
            {
                Status.Text = $"Có bản cập nhật MK Player {update.Version.ToString(3)} · xem ở Trang chủ.";
                if (manual) ShowPage(Page.Home);
            }
            else if (manual) MessageBox.Show(this, $"Bạn đang dùng bản mới nhất ({Updater.Current.ToString(3)}).", "Cập nhật");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            if (manual && !updateLifetime.IsCancellationRequested)
                MessageBox.Show(this, "Không kiểm tra được bản cập nhật. Kiểm tra kết nối mạng rồi thử lại.", "Cập nhật");
        }
    }

    private async Task InstallUpdate()
    {
        if (availableUpdate is not { } info || updateBusy) return;
        if (MessageBox.Show(this,
                $"Tải MK Player {info.Version.ToString(3)} ({info.Size / 1048576.0:0} MB) và cài đặt?\n\n" +
                "MK Player sẽ đóng trong lúc cài rồi tự mở lại. Thư viện, lịch sử và tiến độ xem được giữ nguyên.",
                "Cập nhật MK Player", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes) != MessageBoxResult.Yes) return;
        updateBusy = true;
        try
        {
            var progress = new Progress<double>(p => HomePage.ShowUpdate(info, $"Đang tải… {p:P0}"));
            var installer = await Updater.DownloadAsync(info, progress, updateLifetime.Token);
            HomePage.ShowUpdate(info, "Đang cài đặt…");
            Updater.Install(installer);
            Close(); // saves progress on the way out; the installer replaces the files and reopens the app
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            HomePage.ShowUpdate(info);
            Error("Không cập nhật được. Có thể tải bộ cài thủ công ở trang phát hành (nút Xem thay đổi).", ex);
        }
        finally { updateBusy = false; }
    }
}
