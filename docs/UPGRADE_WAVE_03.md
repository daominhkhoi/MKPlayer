# Upgrade Wave 3

Kiểm toán xác nhận cửa sổ WPF hiện hữu chứa HwndHost và các điều khiển gắn trực tiếp vào MainWindow. Wave 1 có seek theo ID và xác nhận bất đồng bộ. Wave 2 có SQLite v2, lịch sử và danh sách tập. Phạm vi lần này là chủ đề WPF, bố cục, hành vi cửa sổ và kiểm thử với dữ liệu QA riêng.

WPF và HWND video có vùng vẽ riêng. Thanh điều khiển ngữ cảnh được đặt ở dải WPF bên dưới video. Khi fullscreen ẩn dải này, video dùng toàn vùng cửa sổ. Fullscreen và cửa sổ nhỏ đổi bố cục và kích thước trên cùng Window, HwndHost và handle libmpv. Không cần video context thứ hai. [WPF airspace](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/technology-regions-overview)

## Thiết kế và thao tác

- Bảng màu navy/graphite, font Segoe UI, khoảng cách, biểu tượng và template nút/thanh tua nằm trong các dictionary `Themes/Colors.xaml`, `Controls.xaml` và `Timeline.xaml`. Nút có trạng thái focus và hiệu ứng hover/nhấn ngắn. **Giảm chuyển động** trong Cài đặt tắt hiệu ứng chuyển tiếp; hệ điều hành cũng có thể tắt chúng.
- Sidebar thu gọn, dùng danh sách ảo hóa theo chế độ tái sử dụng. Header chuyển sang hai hàng khi hẹp và nút phát xuống hàng. Màn hình chính có mở video/thư mục, cài đặt, tiếp tục xem và các mục xem gần đây.
- F11 hoặc nhấp đúp video mở/thoát toàn màn hình. Esc thoát. Dùng khung pixel của màn hình đang chứa cửa sổ và lưu vị trí/trạng thái bằng Win32 WindowPlacement. Thanh phát ẩn sau khoảng 3 giây không thao tác khi đang phát, hiện lại theo chuyển động chuột hoặc Tab và vẫn dùng được khi tạm dừng.
- Ctrl+I hoặc **Cửa sổ nhỏ** bật mini-player. Kéo thanh tiêu đề để di chuyển, kéo viền để resize, bấm **Ghim trên cùng** để đổi trạng thái. Esc hoặc **Trình phát đầy đủ** trở lại kích thước cũ. libmpv giữ tỷ lệ video trong vùng hiển thị. Không thêm decoder, HWND video hoặc cơ sở dữ liệu thứ hai.
- Manifest dùng PerMonitorV2, bố cục theo DIP. Chưa thêm hệ số phóng đại riêng trong ứng dụng. Giải pháp hiển thị toàn màn hình tham chiếu [SetWindowPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos).

## Kiểm thử với D:\TeraBoxDownload

Thư mục gốc chứa các thư mục con; các ca dưới đây mở tệp cụ thể. Media được đọc tại chỗ. Hồ sơ kiểm thử SQLite riêng nằm trong workspace.

| Ca kiểm thử | Kết quả quan sát |
|---|---|
| Tập 3 của Jyuken Sentai Gekiranger | MKV phát, thời lượng 00:24:10, phụ đề Việt hiển thị. Các tên kết thúc bằng (1), (2), (3) được nhận diện đúng và tập 3 được đánh dấu đang phát. |
| Fullscreen 1920×1080 | F11 vào, nhấp đúp và Esc thoát. Tự ẩn thanh phát, giữ thanh khi tạm dừng, khôi phục cửa sổ maximized. Quan sát video tiếp tục phát. |
| Mini-player | Vào và thoát trên cùng cửa sổ, kéo timeline từ khoảng 00:00:42 tới 00:04:47, trở lại cửa sổ đầy đủ ở 00:04:59. Kiểm tra ghim, chiều rộng tối thiểu và chỉnh âm lượng 80 → 85 bằng bàn phím. |
| Cửa sổ thường 620×500 DIP | Dùng menu Size của Windows. Tiêu đề đầy đủ sau khi tách hàng, các nút xuống hàng và video vẫn hiển thị. |
| Màn hình chính và resume | Màn hình chính hiển thị cả hai mục QA. Mốc đã lưu của phim là 1876,708 giây, nút Tiếp tục xem đưa phim trở lại khoảng 00:31:18. |
| Phim Super Hero Taisen | Header khai báo 01:29:10. Tua trong vùng hợp lệ thành công ở khoảng 00:30:08. Tua qua một giờ tái hiện EOF trước khi xác nhận. FFprobe báo File ended prematurely và ở mốc một giờ trả gói gần 00:46:59. |
| Phục hồi EOF sớm | Bản sửa báo lỗi có hướng dẫn. Bấm Phát tiếp tục quanh 00:30:18, không phát lại từ đầu. SQLite QA xác nhận phim và tập 3 đều còn tiến độ, không bị đánh dấu hoàn tất. |

Các ảnh fullscreen, mini và cửa sổ hẹp được quan sát trực tiếp trong phiên Computer Use. Kiểm thử GUI trên máy này tách khỏi xUnit. Chưa xác minh độ phân giải màn hình thật 1366×768, 2560×1440, DPI 125%/150%, chuyển giữa nhiều màn hình hoặc cài/gỡ bộ cài Wave 3.

## Build

Build Release có 0 lỗi và 1 cảnh báo NU1603 từ cache NuGet. xUnit có 45 đạt, 0 lỗi, 0 bỏ qua, gồm hồi quy Wave 1/2 và điều kiện EOF sớm. Publish Windows x64 và biên dịch Inno Setup thành công.

```powershell
$env:NEXUS_TEST_MEDIA = (Resolve-Path build/test-media).Path
dotnet build NEXUSPlayer.sln -c Release --no-restore
dotnet test NEXUSPlayer.sln -c Release --no-build --no-restore
pwsh -File scripts/package.ps1 -Compiler 'C:\duong-dan\ISCC.exe'
```
