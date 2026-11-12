# Kết quả NEXUS Player 2.1 — Đại tu giao diện

## Kiến trúc giao diện

- **Thanh điều hướng dọc:** Trang chủ · Thư viện · Trình phát · Cài đặt. Phím tắt Ctrl+1/2/3/, và nút trợ giúp phím tắt (F1).
- **Trang chủ** (`Views/HomeView`): Tiếp tục xem (thẻ có tiêu đề, series, % đã xem, thời gian còn lại, nút tiếp tục), Xem gần đây, Phim bộ đang xem, Thư mục đã lưu, Mới thêm, Mở video nhanh, Mở thư mục nhanh.
- **Thư viện** (`Views/LibraryView`): cây thư mục bên trái, phim lẻ/phim bộ/thư mục ở giữa, chi tiết bên phải. Xem `SMART_LIBRARY_DESIGN.md`.
- **Trình phát:**
  - Thanh trên: về thư viện, tiêu đề, trạng thái, ghim, tập trung.
  - Hàng 1 bên dưới: thời gian, timeline, tổng thời lượng.
  - Hàng 2 bên dưới: âm lượng | tua lùi, trước, phát, sau, tua tới, chip bước tua | nút bỏ qua mở đầu, tốc độ, âm thanh, danh sách, cửa sổ nhỏ, "⋯", toàn màn hình.
  - Các tùy chọn nâng cao nằm trong menu "⋯": phát, mở đầu/kết, lặp A–B, hình ảnh, chẩn đoán.
  - Cửa sổ hẹp sẽ ẩn bớt nút phụ.
- **Cài đặt** (`Views/SettingsView`): 8 mục — Giao diện, Phát, Âm thanh, Nền ambient, Thư viện, Phím tắt, Hiệu năng, Giới thiệu. Thay đổi áp dụng và lưu ngay; mỗi mục có dòng mô tả.

## Tính năng đã làm

| Yêu cầu | Trạng thái | Cách xác minh |
|---|---|---|
| 4 trang, bố cục riêng | Xong | Ảnh chụp thật trong `docs/screenshots/21-*.png` |
| Nút phân cấp rõ (chính/phụ/icon/nguy hiểm/bật tắt/vô hiệu) | Xong | `Themes/Controls.xaml`, ảnh chụp |
| Checkbox có dấu tích vector, công tắc, radio | Xong | Ảnh chụp chủ đề Tối/Sáng/Neon |
| Tooltip: tên + giải thích + phím tắt | Xong | `Help.cs`, test `TooltipTextSplits…` |
| Luôn trên cùng (Ctrl+T), dùng chung cho cửa sổ nhỏ và toàn màn hình | Xong | Kiểm tra thật: `WS_EX_TOPMOST=True` sau khi bật |
| Tua nhanh 5 giây / 10 giây / 30 giây / 1 phút / 10 phút, hai chiều, lưu lại | Xong | Test `QuickSeekCoversAllIntervalsAndClamps`; kiểm tra thật +30/−30 giây |
| Thư mục đã lưu và phân loại | Xong | 5 ví dụ trong đặc tả đều qua test |
| Theme engine, RGB/HEX/HSV, chuyển sắc, neon, hoạt ảnh RGB | Xong | Kiểm tra thật khi đổi Sáng ↔ Cyberpunk Neon |
| Chế độ tập trung (Ctrl+F, Esc) | Xong | Ảnh `21-player-ambient.png`, `21-fullscreen.png` |
| Nền ambient từ khung hình thật | Xong | Test với libmpv thật; ảnh chụp |
| Preset âm thanh dùng bộ lọc thật | Xong | Test với libmpv thật: `af` có lavfi, Mặc định trả `af` về rỗng |
| Gỡ phụ đề, chương, dấu trang | Xong | Engine đặt `sid=no` và `sub-auto=no`; test xác nhận |

## Tính năng đã gỡ

- **Phụ đề:**
  - Giao diện, phím tắt Ctrl+Alt+←/→, hộp thoại tùy chỉnh phụ đề, `AddSubtitle`, `SubtitleRequest` đều đã gỡ.
  - `TrackPreferences` chỉ còn ngôn ngữ âm thanh; các khóa JSON cũ bị bỏ qua khi đọc.
  - Phụ đề in sẵn vào video (hardsub) vẫn hiện vì là một phần của hình ảnh.
- **Chương:** đã gỡ `chapter-list` observer, `Chapter`, `Chapters`, đánh dấu chương trên timeline và menu chương.
- **Dấu trang:** đã gỡ giao diện, đánh dấu và menu. Bảng `bookmarks` cùng `History.Bookmarks/SaveBookmark` được **giữ** để không mất dữ liệu cũ và để Relink vẫn kiểm tra được xung đột.
- Danh sách tập, tiến độ, mở đầu/kết và lặp A–B được giữ.

## Nền ambient — chi tiết kỹ thuật

- **Lấy mẫu:**
  - Dùng `screenshot-raw video bgra` qua `mpv_command_ret`.
  - Không tua, không tạm dừng video.
  - Chạy trên luồng phụ, có khóa để `Dispose` không xảy ra giữa chừng.
  - Thu nhỏ xuống 48×27 bằng lấy mẫu thưa.
- **Tần suất:** 1 lần/giây; ở chế độ hiệu năng hoặc tiết kiệm pin là 3 giây/lần. Khi video tạm dừng, chế độ tĩnh, hoặc trang khác đang mở thì không lấy mẫu. Khi tắt, vòng lấy mẫu bị hủy hẳn.
- **Hiển thị:**
  - Hai lớp ảnh chuyển mượt (crossfade) với `BlurEffect` chạy bằng GPU.
  - Có viền tối dần (vignette).
  - Cường độ, độ mờ, độ bão hòa, độ lan tỏa và độ mượt đều chỉnh được.
  - Preset: Nhẹ nhàng, Cân bằng, Điện ảnh, Rực rỡ, Tùy chỉnh.
- **Bố cục:**
  - Khung HWND được đặt theo `LayoutInformation.GetLayoutSlot`.
  - Lỗi đã sửa: dùng `ActualHeight` làm video tràn đè lên thanh điều khiển ở toàn màn hình.
- **Hiệu năng:** thời gian mỗi lần lấy mẫu hiện trong "Chẩn đoán phát". Chưa đo CPU/GPU một cách có hệ thống trên iGPU.

## Build và kiểm thử

- Release build bật analyzer: 0 lỗi, 0 cảnh báo sau khi xóa sự kiện không dùng.
- xUnit: **107 đạt, 1 bỏ qua** (`UserSampleOpensAndSeeksWithoutEnding` cần biến `NEXUS_USER_TEST_MEDIA`), trên tổng 108. Có chạy cùng `NEXUS_TEST_MEDIA=build/test-media` và libmpv thật.
- Kiểm tra trực quan trên bản Debug, dùng bản sao dữ liệu thật trong `build/qa-21-data` qua biến `NEXUS_DATA_DIR`. Cách điều khiển và chụp: UI Automation (`scripts/ui-drive.ps1`) và PrintWindow (`scripts/capture-window.ps1`).

## Chạy ứng dụng

```powershell
dotnet build NEXUSPlayer.sln -c Release
.\src\NEXUSPlayer\bin\Release\net10.0-windows\NEXUSPlayer.exe
```

Khi thử nghiệm, đặt `$env:NEXUS_DATA_DIR` sang một thư mục khác để không đụng lịch sử thật.
