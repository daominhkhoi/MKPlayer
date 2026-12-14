# Thay đổi

## 0.1.0

- Tạo ứng dụng WPF tiếng Việt, bộ điều khiển libmpv và luồng tua chính xác.
- Thêm khám phá tập, thư viện thư mục, lịch sử SQLite và tùy chọn phát.
- Thêm dự án xUnit, script tạo video tổng hợp và cấu hình Inno Setup.

## 2.0.0-beta.1

- Thêm preset hình ảnh, đích SDR cho HDR, trạng thái giải mã và bảng số liệu phát.
- Đóng gói Windows x64 tự chứa và bộ cài nâng cấp có lối tắt Cài đặt ứng dụng mặc định.

## 2.1.0

- Đổi tên thành **MK Player** (Minh Khôi) — "Your Cinema. Your Way.". EXE `MKPlayer.exe`, bộ cài `MKPlayer-Setup.exe`, dữ liệu `%LOCALAPPDATA%\MKPlayer`. Dữ liệu NEXUS Player tự chuyển sang ở lần mở đầu tiên.
- Giao diện mới gồm 4 trang (Trang chủ, Thư viện, Trình phát, Cài đặt) với hệ thống nút, checkbox và tooltip thống nhất.
- Thư viện thông minh: thư mục đã lưu, phân loại phim lẻ / phim bộ / mùa, sửa tay được giữ qua các lần quét.
- Theme engine (10 chủ đề có sẵn, RGB/HEX/HSV, chuyển sắc, neon, hoạt ảnh RGB), chế độ tập trung, nền ambient theo khung hình, preset âm thanh, Luôn trên cùng, tua nhanh 5 mức.
- Gỡ phụ đề, chương và dấu trang khỏi giao diện. Bảng dấu trang cũ vẫn được giữ trong cơ sở dữ liệu.

## 2.2.0

- Thư viện tự cập nhật: theo dõi các thư mục đã lưu (kể cả thư mục con), tự quét khi có video mới, bị xóa hoặc đổi tên và khi mở trang Thư viện. Tệp đang tải dở (`.crdownload`, `.part`) được bỏ qua cho tới khi tải xong.
- Danh sách tập bên cạnh trình phát tự thêm tập mới tải về khi đang xem.
- Một luồng thư mục duy nhất: "Chọn thư mục", Ctrl+Shift+O, kéo thả và mở từ dòng lệnh đều lưu thư mục vào thư viện, quét cả thư mục con rồi mở để chọn video.
- Ảnh thu nhỏ cho thư mục ở Trang chủ và Thư viện, ảnh cho mục "Mới thêm vào thư viện"; mục này giờ lấy video mới tìm thấy trong thư mục, kèm số video và giờ quét.
- Thư viện dễ dùng hơn: nút có chữ, gộp hai nút quét, "Kết nối lại" chỉ hiện khi thư mục mất, nút ▶ trên thẻ phim, thông báo trống đúng ngữ cảnh.
- Hết video không còn văng ra màn hình trống: giữ trình phát và danh sách tập, bấm Phát để xem lại. Tua vào mấy giây cuối được tính là xem xong thay vì báo tệp hỏng.

## 2.3.0

- Tự cập nhật trong ứng dụng: khi mở app, MK Player kiểm tra bản mới trên GitHub và hiện banner "Có bản mới" ở Trang chủ. Bấm Cập nhật để tải bộ cài, kiểm tra mã SHA-256 rồi cài đè; app tự đóng, cài xong tự mở lại, dữ liệu giữ nguyên.
- Cài đặt › Giới thiệu: bật/tắt tự kiểm tra bản cập nhật và nút "Kiểm tra cập nhật ngay".
- Bộ cài có tùy chọn mở MK Player sau khi cài.
- Mỗi bản phát hành kèm `update.json` (phiên bản, dung lượng, SHA-256) do `scripts/package.ps1` tạo.
- Sửa: hết video khi máy bận không còn bị báo nhầm là tệp hỏng.

## 2.4.0

Gọn hơn: bỏ các chức năng ít dùng để giao diện và cài đặt dễ hiểu hơn. Dữ liệu xem, thư viện và cài đặt cũ vẫn giữ nguyên.

- Giao diện: chỉ còn chọn 10 chủ đề có sẵn. Bỏ bộ chỉnh màu RGB/HEX/HSV, lưu chủ đề riêng, tinh chỉnh neon/chuyển sắc, hoạt ảnh đổi màu RGB và chỉnh độ trễ chú thích. Ai đang dùng chủ đề tự tạo sẽ về "Tối mặc định".
- Trình phát: bỏ lặp đoạn A–B, tua theo keyframe, tiến một khung hình (phím .), ép tỷ lệ trong menu (vẫn chỉnh được trong Chất lượng hình ảnh) và bảng chẩn đoán phát.
- Âm thanh: bỏ 5 chế độ âm thanh và ô ngôn ngữ ưu tiên; nút âm thanh chỉ còn chọn luồng âm thanh. Bỏ mục Cài đặt › Âm thanh.
- Bỏ chế độ tập trung (Ctrl+F), nhật ký chẩn đoán và chỉnh bộ nhớ đệm ảnh xem trước.
- Thư viện: bỏ hồ sơ xem (luôn dùng hồ sơ mặc định; tiến độ của hồ sơ khác vẫn nằm trong cơ sở dữ liệu), chọn poster cục bộ, bộ lọc "Cần xác nhận" và dạng danh sách (luôn hiện poster).

## 2.4.1

- Tự động tiếp tục xem từ vị trí đã lưu, không hỏi lại. Bật mặc định cho cả người đang dùng; tắt được trong Cài đặt › Phát.
