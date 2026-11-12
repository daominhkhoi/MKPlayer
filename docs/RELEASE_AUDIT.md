# Kiểm toán phát hành NEXUS Player 2.0

**Quyết định: Beta 1, dành cho QA nội bộ.**

| Mức | Hạng mục | Kết quả |
| --- | --- | --- |
| Chặn Stable | Hồ sơ phân phối libmpv | Đối chiếu SHA-256 archive và kèm thông báo LGPL. Còn thiếu bộ mã nguồn tương ứng của bản build và phụ thuộc liên kết để phát hành công khai. |
| Chặn Stable | Ma trận hành trình Windows | Các test libmpv/SQLite đã chạy. Các hành trình GUI chưa hoàn tất được ghi trong TEST_RESULTS. |
| Cao | HDR và tăng tốc thực | Đã cấu hình đích SDR và có số đo từ libmpv. Kiểm thử nhiều GPU, màn hình HDR và xác nhận đầu ra vật lý còn thiếu. |
| Cao | Ký bộ cài | Bản Beta chưa ký. |
| Trung bình | Nguồn NuGet | Restore từ nguồn cục bộ phát NU1603 do chọn Newtonsoft.Json 13.0.4 thay cho 13.0.3. Nguồn offline không cung cấp kết quả kiểm tra lỗ hổng trực tuyến. |
| Thấp | Lịch sử nguồn | Thư mục làm việc không có metadata Git. Không xác định được trạng thái so với commit. |
| Hoãn | Cập nhật tự động | Chưa có kênh ký và phân phối đáng tin cậy. |

Solution gồm ứng dụng WPF .NET 10, bộ kiểm thử xUnit, SQLite hệ thống Windows, DLL libmpv tách riêng và bộ cài Inno. Schema v5 tiếp tục được dùng. Bản 2.0 bổ sung thuộc tính JSON cài đặt với mặc định tương thích. Các migration trước được kiểm thử trên DB riêng. Dữ liệu SQLite nằm ngoài cây cài chương trình.

Bộ cài giữ AppId của bản cũ để nâng cấp cùng ứng dụng. Capabilities và OpenWithProgids thuộc HKCU. Không ghi UserChoice. Các lệnh mở tệp có dấu ngoặc kép cho cả đường dẫn EXE và đối số.

Một cơ chế cập nhật sau này cần HTTPS, manifest ký số chứa phiên bản và SHA-256, xác minh chữ ký gói trước khi xin người dùng chạy, và có đường quay lại phiên bản tương thích với hồ sơ.

Kiểm thử cài mới, nâng cấp và gỡ trên tài khoản QA đạt. Kiểm thử xác nhận registry, đối số Unicode và dữ liệu giữ nguyên. Chi tiết các hành trình GUI còn lại trong [TEST_RESULTS.md](TEST_RESULTS.md). Tham chiếu [đăng ký Open With của Windows](https://learn.microsoft.com/en-us/windows/win32/shell/how-to-include-an-application-on-the-open-with-dialog-box).
