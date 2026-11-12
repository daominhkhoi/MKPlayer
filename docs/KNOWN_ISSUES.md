# Giới hạn hiện tại

- Đây là bản 0.1.0 Alpha. H.264 trong MP4 và H.264/AAC trong MKV đã được chạy. HEVC, VP9, AV1 và các tổ hợp codec hoặc container khác còn cần mẫu thử.
- Chưa xác nhận Windows 10, DPI cao, iGPU AMD, rút ổ ngoài và các kiểu container hỏng. Xem [ma trận QA](TEST_RESULTS.md).
- Chế độ thư viện hỗ trợ thêm, bỏ, quét thư mục và tìm theo tên. Chưa có thumbnail, thống kê, bộ lọc và tùy chọn sắp xếp thư viện đầy đủ, thứ tự tập thủ công hoặc trạng thái tệp thiếu được lưu lâu dài.
- Phím tắt hiện cố định. Chưa có giao diện đổi phím, bộ tài nguyên đầy đủ để chuyển sang tiếng Anh, theme tùy chỉnh, thiết bị âm thanh ưu tiên hoặc xuất cơ sở dữ liệu. Các hộp chọn tệp của Windows dùng ngôn ngữ hệ điều hành.
- Tiến độ nhận diện theo đường dẫn, kích thước và ngày sửa. Đổi tên hoặc chuyển thư mục không tự nối lại lịch sử. Lần chạy mới chưa chuyển yêu cầu mở tệp sang phiên đang chạy. SQLite bảo vệ tính nguyên tử, hai phiên cùng cập nhật một tệp có thể ghi đè vị trí của nhau.
- Bản cài chưa ký mã. Khi phát hành lại gói chứa libmpv, cần hoàn tất hồ sơ giấy phép và mã nguồn tương ứng như mô tả tại [LICENSES.md](../LICENSES.md).

## 2.0 Beta 1

Giải mã GPU và làm nét phụ thuộc backend, trình điều khiển và codec. Đầu ra đặt đích SDR. Chưa xác minh HDR vật lý, ma trận GPU hay mọi thao tác Explorer. Hồ sơ giấy phép phân phối và ký gói còn mở. Xem [kiểm toán](RELEASE_AUDIT.md).
