# Kế hoạch NEXUS Player 2.1 — Đại tu giao diện

## Kiểm tra ban đầu (12/11/2026)

- Thư mục dự án không có Git. Trước khi sửa, đã sao lưu `src`, `tests`, `docs` vào `backup/pre-2.1-20261112-2256/`.
- Nền tảng: WPF trên .NET 10. Video do libmpv vẽ vào một cửa sổ HWND con (`VideoHost : HwndHost`). Dữ liệu nằm trong SQLite v5 (`winsqlite3`). Cài đặt lưu dạng JSON trong bảng `user_settings`.
- Mốc ban đầu: 71 test đạt, 15 bỏ qua (thiếu biến `NEXUS_TEST_MEDIA`).
- Những vấn đề tìm thấy:
  - Thanh phát có 2 hàng gồm 14 nút trông giống hệt nhau.
  - Thư viện là một hộp thoại riêng, không phải một trang.
  - Cài đặt là hộp thoại có nút Lưu.
  - Nút ghim chỉ hoạt động trong cửa sổ nhỏ.
  - Checkbox vẽ dấu tích bằng màu chữ, nên mờ trên một số nền.
  - ComboBox và menu dùng giao diện mặc định của Windows.
  - Màu bị gán cứng ở nhiều chỗ, nên không đổi được chủ đề.
  - Chưa có ambient, preset âm thanh, chủ đề, hay phân loại phim lẻ/phim bộ theo thư mục.

## Kiến trúc đã chọn

- **4 trang:** Trang chủ, Thư viện, Trình phát, Cài đặt. Điều hướng bằng thanh dọc bên trái (`NavRail`).
  - Trang chủ, Thư viện và Cài đặt là các `UserControl` trong `Views/`.
  - Trình phát vẫn nằm trong `MainWindow`, vì toàn bộ vòng đời seek/resume/libmpv được giữ nguyên.
- **Giới hạn "airspace":** WPF không vẽ đè lên HWND của libmpv. Vì vậy:
  - Thanh điều khiển nằm cố định trên và dưới khung video, không đè lên video. Ở chế độ tập trung và toàn màn hình, các thanh này tự ẩn.
  - Ambient được vẽ phía sau video. Khung HWND được thu nhỏ đúng tỉ lệ video để phần nền ambient lộ ra xung quanh.
- **Hệ thống thiết kế:**
  - `Themes/Colors.xaml`: các token màu.
  - `ThemeEngine.cs`: 10 preset cùng RGB tùy chỉnh. Màu được thay lúc chạy qua `DynamicResource`.
  - `Themes/Controls.xaml`: các kiểu nút chính, phụ, icon, nguy hiểm, bật/tắt và ghost; checkbox, công tắc, radio, ComboBox, menu, tooltip, thanh cuộn.
  - `Help.cs`: tooltip gồm tên, giải thích và phím tắt.
- **Dữ liệu:** không đổi lược đồ SQLite.
  - Cài đặt mới nằm trong JSON của `user_settings`. Các khóa phụ đề cũ bị bỏ qua khi đọc.
  - Bảng `bookmarks` được giữ nguyên, không bị xóa.

## Thứ tự thực hiện

Theo đúng mục 17 của đặc tả: kiểm tra → khung điều hướng và thanh phát → checkbox, tooltip, ghim, tua → thư viện và phân loại → chủ đề → tập trung và ambient → âm thanh → gỡ tính năng → build và kiểm thử.
