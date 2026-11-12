# NEXUS Player · Wave 6

## Sử dụng

- **Phụ đề** hiển thị các luồng nhúng và luồng tệp ngoài, kèm ngôn ngữ, codec và dấu chọn. Mở hoặc thả SRT, ASS, SSA, VTT hay SUB lên vùng điều khiển WPF của video đang mở. libmpv dò tệp phụ đề phù hợp trong thư mục video. Phụ đề có thể ẩn và bật lại.
- **Âm thanh** hiển thị tên, ngôn ngữ, codec và số kênh khi có metadata. Chọn luồng trực tiếp trong video đang phát. Tùy chọn ngôn ngữ dạng danh sách ưu tiên như `vi,ja,en` dùng khi libmpv chọn luồng lúc mở video.
- **Tùy chọn phụ đề và âm thanh** lưu phông, cỡ chữ, màu, viền, bóng, vị trí, lề, mã hóa và tùy chọn giữ định dạng ASS/SSA. Phụ đề dạng ảnh có thể bỏ qua tùy chỉnh chữ. Mã hóa được áp dụng lúc nạp tệp. Dùng `auto` để dò, hoặc chỉ định bảng mã như `+CP1252` để ép mã khi cần.
- **Ctrl+Alt+← / → / 0** giảm 100 ms, tăng 100 ms hoặc đặt lại độ trễ. Offset tính bằng mili giây và được lưu vào cài đặt.
- **Mở đầu / kết → Sửa mốc tập này** nhập mốc bằng giây hoặc lấy vị trí hiện tại. Bỏ trống cả hai đầu mốc để xóa đoạn. Menu cũng có chế độ hiện nút, tự bỏ qua khi đang phát và chỉ bỏ qua qua menu. Mặc định là hiện nút.
- Dùng **Sửa mẫu theo mùa** hoặc **Sửa mẫu theo loạt phim** để tái sử dụng mốc. Mốc riêng và ngoại lệ của tập ưu tiên hơn mẫu. Lệnh áp dụng theo danh sách cho phép chọn các tập liên quan đã có định danh và thời lượng phù hợp trong thư viện hoặc lịch sử.

## Triển khai

- SQLite nâng từ v4 lên v5 trong giao dịch hiện có. Migration bổ sung bảng `skip_markers` chứa mốc theo ID media và mẫu theo thư mục loạt phim, tên nhóm và mùa. Bộ kiểm thử mở lại một SQLite v4 đã có tiến độ và dấu trang, rồi xác minh chúng còn đọc được sau migration. Nếu cần sao lưu thủ công, thoát NEXUS Player rồi sao chép `history.db` từ thư mục dữ liệu sang nơi an toàn. Khi khôi phục, đóng ứng dụng và dùng bản sao phù hợp với phiên bản đang chạy.
- Mẫu chỉ áp dụng nếu chênh lệch thời lượng tối đa là 5% hoặc 3 giây, lấy giá trị lớn hơn, và hai đầu mốc hợp lệ. Mở đầu phải nằm trong 35% đầu và tối đa 240 giây. Phần kết phải bắt đầu trong 35% cuối. Mẫu gắn với thư mục loạt phim, vì vậy cần tạo lại mẫu nếu chuyển cả loạt sang thư mục khác.
- Nút bỏ qua nằm trong thanh điều khiển WPF để tránh giới hạn chồng lớp của HWND libmpv. Nút dùng hàng đợi tua chính xác hiện có, giữ trạng thái phát/tạm dừng và tạm ẩn khi đang tua, khôi phục vị trí hoặc lặp A–B. Đích tua cách EOF ít nhất 750 ms. Logic EOF và tự chuyển tập tiếp tục dùng bộ kiểm soát hiện có.
- Nạp phụ đề và đặt thuộc tính bằng lệnh bất đồng bộ của libmpv. Mốc được nạp khi mở video hoặc sửa quy tắc. Vòng cập nhật phát chỉ so sánh mốc đã nạp trong bộ nhớ. Phím tăng/giảm trễ chỉ gửi lệnh thay đổi offset. Chưa đo CPU hoặc thời gian dựng hình.

## Kiểm thử

- Release build thành công. NuGet báo NU1603 do môi trường dùng Newtonsoft.Json 13.0.4 thay cho 13.0.3.
- `dotnet test -c Release --no-restore -m:1` với thư mục fixture và một MKV từ `D:\TeraBoxDownload`: 81 đạt, 0 lỗi, 0 bỏ qua. Kiểm thử bao gồm SQLite v4 → v5, mốc và cài đặt sau khi mở lại, biên và thời lượng mẫu, ngoại lệ tập, chặn bỏ qua lặp trong cùng đoạn, chọn luồng âm thanh và phụ đề nhúng, tự nạp SRT tiếng Việt, ASS Unicode, CP1252, tệp phụ đề thiếu và tua bỏ qua hai đoạn khi tạm dừng.
- Trên WPF thật, lưu mốc 0–25 giây khi video ba giờ đang tạm dừng ở khoảng giây 9. Bấm **Bỏ qua mở đầu**, đồng hồ chuyển tới 00:00:25, nút bỏ qua biến mất và nút **Phát** cho thấy video vẫn tạm dừng.
- Mẫu MKV từ `D:\TeraBoxDownload` được mở và tua đến giây 10 bằng libmpv. Phần này dùng một mẫu, không phát thử toàn bộ 11 MKV tìm thấy.
- NOT RUN trên WPF: kéo thả từ Explorer, kiểm tra trực quan font/màu/viền ASS, xác nhận nút ở toàn màn hình và cửa sổ nhỏ, luồng tự bỏ qua phần kết rồi chuyển tập bằng UI. Nhận diện tự động chưa triển khai và được ghi rõ là **Thử nghiệm** trong menu.

## Tệp thay đổi

- `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Tracks.cs`, `MainWindow.Skip.cs`
- `IntroOutroService.cs`, `History.cs`, `MediaFiles.cs`, `MpvEngine.cs`
- `SkipTests.cs`, `EpisodePersistenceTests.cs`, `PlaybackTests.cs`, `scripts/generate-test-media.ps1`
