# Wave 7 · Kết xuất, giải mã và đo hiệu năng

Ứng dụng tạo HWND con bằng HwndHost và truyền HWND cho libmpv. WPF dùng cùng HWND và decoder khi chuyển kiểu cửa sổ. Khi đổi video, ứng dụng hủy engine trước khi hủy HWND. Luồng UI đọc sự kiện native theo timer, xác nhận tua bằng event trả lời và cập nhật tiến độ theo chu kỳ, khi tạm dừng và khi chuyển tệp. Ảnh timeline dùng tác vụ FFmpeg có hủy và cache giới hạn. Thư viện quét nền, ghi SQLite theo lô.

Bản Wave 6 đo trước khi thay đổi ở cùng máy và fixture. Kiểm tra mã cho thấy ảnh hover có thể khởi chạy tiến trình ngoài và thao tác đăng ký thư mục có thể khởi động scan ngay. Chưa có số đo phân bổ từng tác vụ. Wave 7 giảm những tác vụ tùy chọn này khi chọn Tiết kiệm pin. Chưa thay thuật toán tua, cache hay lưu tiến độ.

- **Cân bằng:** mặc định, bilinear, dithering tự động, tắt nội suy và debanding.
- **Tiết kiệm pin:** bỏ dithering và bộ lọc nặng, giữ timestamp khi rê timeline, bỏ tự quét lúc đăng ký thư mục, giảm hoạt ảnh, chẩn đoán tối thiểu 5 giây.
- **Chất lượng cao:** EWA Lanczos sharp khi phóng, Mitchell khi thu, có debanding. **Tùy chỉnh** điều khiển từng mục, gồm làm nét khi VO hỗ trợ và nội suy đồng bộ màn hình.
- Giải mã dùng `hwdec=auto-safe` hoặc `no`. libmpv tự chọn decoder tương thích và dùng đường phần mềm nếu tăng tốc không khả dụng. Đọc `hwdec-current` và `current-vo` để xem đường thực tế. Đổi cấu hình từ lần mở video sau.
- Nhận diện PQ/HLG theo metadata nguồn. Cấu hình đích sRGB/BT.709 cho đường ánh xạ HDR → SDR của renderer. Chưa xác nhận HDR passthrough hay độ chính xác màu bằng thiết bị đo.
- Bảng chẩn đoán trong thanh WPF tránh chồng lên HWND. Chỉ poll thuộc tính native khi bật và thanh điều khiển hiện. CPU chuẩn hóa theo số bộ xử lý logic của máy.

Tham chiếu [tài liệu mpv](https://mpv.io/manual/stable/). Các phép đo và giới hạn nằm trong [TEST_RESULTS.md](TEST_RESULTS.md).

Trên AMD Radeon (TM) Graphics với driver 31.0.21925.1001, bản portable báo VO `gpu-next` và `d3d11va` cho fixture H.264. Tùy chọn làm nét của mpv chỉ có hiệu lực trên VO tương thích. Chưa xác minh hiệu ứng làm nét bằng hình ảnh ở backend mặc định.
