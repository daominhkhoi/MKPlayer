# Kiến trúc

- WPF tạo HWND con cho libmpv. Thanh điều khiển và danh sách nằm ở các vùng bố cục cạnh video. Khi ẩn thanh dưới, trình phát đổi kích thước viewport và giữ nguyên HWND.
- IMediaEngine bọc API C của libmpv. Mỗi lần đổi tệp tạo một engine riêng để hàng đợi sự kiện của video cũ không ảnh hưởng video mới. Các lệnh điều khiển dùng mpv_command_async. Dispatcher xử lý sự kiện, đọc thuộc tính và cập nhật WPF. Quét thư mục chạy ngoài Dispatcher.
- Video tải trong trạng thái tạm dừng. Vị trí preview, yêu cầu mới nhất, yêu cầu đang chạy và vị trí đã đọc từ engine được giữ riêng. Một lệnh tua chạy tại một thời điểm. Vị trí được xác nhận sau SEEK và PLAYBACK_RESTART, khi engine hết trạng thái seeking. Khi tua tiếp tục xem, engine chỉ phát sau khi xác nhận vị trí.
- SQLite lưu một bản ghi tiến độ trên mỗi đường dẫn chuẩn hóa và ghi nguyên tử bằng UPSERT. Kích thước và thời gian chỉnh sửa giúp nhận ra tệp đã thay thế. JSON lưu tùy chọn người dùng. Dữ liệu ở LocalAppData. SQLite của Windows cho phép chạy không cần gói NuGet SQLite.
- Thư viện quét các thư mục được người dùng thêm. Tự động chuyển tập dùng sự kiện EOF và chỉ chọn tệp có cùng tên series suy ra từ mẫu tập. Lỗi hiển thị ở thanh trạng thái.

## Wave 7–8

`VideoQuality` tạo danh sách tùy chọn trước lúc libmpv khởi tạo. WPF dùng timer chẩn đoán riêng và giữ cấu trúc HWND khi chuyển chế độ. Cấu hình bổ sung vào JSON SQLite hiện có, schema vẫn là v5. Xem [Wave 7](UPGRADE_WAVE_07.md).
