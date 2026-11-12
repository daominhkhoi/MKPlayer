# Kế hoạch kiểm thử

Chạy `scripts/generate-test-media.ps1` để tạo bộ mẫu tổng hợp. Dùng MP4 dài 3 giờ cho T03–T08. Dùng hai MKV và SRT đi kèm để thử danh sách tập, hai kênh âm thanh và phụ đề. Dùng mẫu Phụ đề nhúng.mkv do script tạo cho T17. T24–T26 cần tài khoản hoặc máy Windows thử nghiệm. T27 cần ổ rời. T30 cần phần cứng AMD thực.

| ID | Kịch bản | Kỳ vọng |
|---|---|---|
| T01 | Mở MP4 | Video phát |
| T02 | Mở MKV | Video phát |
| T03 | Mở video 3 giờ | Thời lượng xấp xỉ 10.800 giây |
| T04 | Tua đến 01:00:00 | Vị trí xác nhận đúng |
| T05 | Tua đến 02:00:00 | Vị trí xác nhận đúng |
| T06 | Tua sát cuối | Video không tự quay về đầu |
| T07 | Kéo thanh tua liên tục | Vị trí cuối được giữ, giao diện phản hồi |
| T08 | Tua khi tạm dừng | Thời điểm đổi, vẫn tạm dừng |
| T09 | Mở lại video đang xem dở | Tiếp tục tại vị trí đã lưu |
| T10 | Đóng trong lúc phát | Vị trí được lưu |
| T11 | Mở tập 03 từ Explorer | Phát đúng tệp và tìm thấy tập cạnh bên |
| T12 | Phát hết tập 02 | Tự chuyển tập 03 khi bật tùy chọn |
| T13 | Sắp xếp tập 01–12 | Thứ tự số tự nhiên |
| T14 | Mở tên tệp tiếng Việt | Nạp đúng tệp |
| T15 | Mở tên tệp tiếng Nhật | Nạp đúng tệp |
| T16 | Phụ đề SRT rời | Văn bản Unicode hiển thị |
| T17 | Phụ đề nhúng | Đổi phụ đề hoạt động |
| T18 | Hai track âm thanh | Đổi track hoạt động |
| T19 | Bật/tắt toàn màn hình liên tục | Video tiếp tục render |
| T20 | Tệp thiếu | Thông báo dễ hiểu |
| T21 | Media hỏng | Ứng dụng vẫn hoạt động |
| T22 | Thoát và mở lại | Lịch sử còn nguyên |
| T23 | Dòng lệnh có dấu ngoặc kép | Mở đúng tệp Unicode có khoảng trắng |
| T24 | Cài đặt mới | Ứng dụng khởi chạy |
| T25 | Đăng ký ứng dụng mặc định | Windows liệt kê NEXUS Player |
| T26 | Gỡ cài đặt | Xóa tệp cài đặt và liên kết, giữ lịch sử |
| T27 | Rút ổ ngoài lúc phát | Ứng dụng báo lỗi và vẫn phản hồi |
| T28 | 1366×768 | Các điều khiển vẫn thao tác được |
| T29 | DPI cao | Bố cục và video đúng |
| T30 | AMD iGPU | Kiểm tra giải mã phần cứng và chuyển sang phần mềm |

Chạy `dotnet test` cho kiểm thử tự động. Dùng cửa sổ WPF thật để xác minh kết xuất, tua bằng chuột, resume, chuyển tập và tương tác Windows. Đối chiếu trạng thái thực tế tại [kết quả kiểm thử](TEST_RESULTS.md).


## Wave 7–8

Chạy toàn bộ test có fixture, benchmark lúc rảnh và phát trên portable, cài/nâng cấp/gỡ trên tài khoản QA không có đăng ký NEXUS. Kiểm thử thủ công tiếp các hành trình A–E trong [kết quả](TEST_RESULTS.md), với GPU Intel/AMD và màn hình HDR nếu có.
