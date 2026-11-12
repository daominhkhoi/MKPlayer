# Rà soát độc lập NEXUS Player 2.1 — Báo cáo lỗi

**Phương pháp:**

- Đọc mã nguồn.
- Chạy app thật trên bản sao dữ liệu thật (5 video trong lịch sử, D:\TeraBoxDownload). Thao tác bằng UI Automation; chụp màn hình bằng PrintWindow, độ phân giải 1366×768, 1280×760, 1920×1080 (toàn màn hình) và 520×380 (cửa sổ nhỏ).
- Kiểm tra trạng thái Win32 trực tiếp (`WS_EX_TOPMOST`).
- Chạy test với libmpv thật.

Không chấp nhận tuyên bố "đã xong" nếu thiếu bằng chứng.

## Lỗi tìm thấy và đã sửa

| Mức | Lỗi | Tái hiện | Cách sửa |
|---|---|---|---|
| Major | Ghim, tập trung và nút danh sách không chạy khi kích hoạt bằng UI Automation hoặc trình đọc màn hình | UIA Toggle → `WS_EX_TOPMOST` vẫn False | Chuyển sang xử lý `Checked`/`Unchecked`, có cờ chống lặp. Kiểm tra lại: True |
| Major | Toàn màn hình: khi thanh điều khiển hiện lại, video đè lên thanh | Ảnh `21-fullscreen` trước khi sửa | Lấy kích thước từ layout slot, không dùng `ActualHeight` bị khung HWND làm phình; tự căn lại khi layout đổi |
| Major | Ctrl+F lưu vĩnh viễn và ẩn thanh điều hướng ở mọi trang khi mở lại app | Mở lại app sau khi bật tập trung | Ctrl+F chỉ có hiệu lực trong phiên; chế độ tập trung chỉ ẩn điều hướng ở trang Trình phát |
| Major | Ô hồ sơ hiện "WatchProfile { Id = … }" | Ảnh thư viện | Thêm `ToString()` |
| Major | Hàng thẻ cuối bị kéo giãn hết chiều ngang | Ảnh thư viện | `UniformGrid Columns` cố định |
| Major | Tập "Tên 10.mkv" bị tách khỏi series "Tên (1)", "Tên (2)" | Thư viện thật | Số ở cuối tên chỉ ghép khi đã có series cùng tên trong thư mục |
| Minor | Tooltip đè mất tên trợ năng của nút có chữ ("Tiếp tục xem" bị đọc thành "Phát") | UIA | Nút có chữ giữ tên chữ |
| Minor | Thẻ trang chủ/thư viện có tên trợ năng là chuỗi record | UIA | Thêm `ToString()` |
| Minor | Đồng hồ bị cắt thành "00:03:…" | Ảnh trình phát | Tăng độ rộng lên 66 |
| Minor | Ô tìm kiếm không có chữ gợi ý | Ảnh | Thêm placeholder qua `Tag` |
| Cosmetic | Dòng "Phim bộ đang xem" bị căn giữa | Ảnh trang chủ | Template nút nhận `HorizontalContentAlignment` |
| Cosmetic | Thanh tiêu đề Windows màu trắng trên giao diện tối | Ảnh | `DwmSetWindowAttribute` (chế độ tối) |

Không tìm thấy lỗi Critical. Lịch sử xem không mất: tiến độ của tập 2 tăng từ 16% lên 29% qua nhiều lần đóng/mở app.

## Đã xác minh bằng chạy thật

- Phát MKV; tiếp tục từ vị trí đã lưu, có hộp thoại hỏi.
- Tua +30 giây / −30 giây.
- Bật ghim → `WS_EX_TOPMOST=True`; vẫn giữ khi sang toàn màn hình và cửa sổ nhỏ.
- Chế độ tập trung: ẩn điều hướng, danh sách và nút phụ.
- Toàn màn hình rồi Esc; cửa sổ nhỏ. Đồng hồ vẫn chạy liên tục (00:06:18 → 00:06:24).
- Ambient lấy màu từ cảnh phim.
- Đổi chủ đề lúc đang chạy: Sáng, Ngọc lục bảo, Cyberpunk Neon.
- Thư viện nhóm đủ 3 tập vào series "Jyuken Sentai Gekiranger".
- Trong 5 dạng tên tệp mẫu của đặc tả, không có tệp nào bị nhận nhầm.

## Lỗi còn lại

| Mức | Lỗi |
|---|---|
| Minor | Trang chủ đọc tên từng tệp riêng lẻ, nên "Tên 10" vẫn hiện "Phim lẻ" ở mục Xem gần đây (trang Thư viện thì đúng) |
| Minor | Đổi sang chủ đề Sáng thì thanh tiêu đề Windows chỉ đổi sau khi cửa sổ được kích hoạt lại |
| Minor | Cửa sổ nhỏ ẩn nút "⋯"; muốn đổi preset âm thanh phải mở rộng cửa sổ |
| Cosmetic | Ô HEX trong Cài đặt cao hơn cần thiết |

## Chưa kiểm tra được do môi trường

- Popup/menu và tooltip không được PrintWindow chụp lại, nên chỉ kiểm tra qua mã và test.
- Chưa thử Windows scaling 125%/150% và màn hình 2560×1440. Máy chỉ có một màn hình 1920×1080; cửa sổ đã thử ở 1280×760 và 1366×768.
- Chưa nghe thử bằng tai sự khác nhau giữa các preset âm thanh. Đã xác nhận libmpv nhận bộ lọc và không báo lỗi.
- Chưa đo CPU/GPU của ambient trên iGPU.
- Chưa thử Windows High Contrast.
- Chưa thử quét một thư mục lớn thật; chỉ có test dữ liệu.
