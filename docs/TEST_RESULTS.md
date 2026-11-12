# Kết quả kiểm thử · NEXUS Player 0.1.0

Môi trường Windows x64, build 26300, .NET SDK 10.0.401, runtime 10.0.12, libmpv LGPL commit `bcde6b93c`, Inno Setup 7.1.1. Dữ liệu kiểm thử tổng hợp được tạo bằng FFmpeg. Kiểm tra giao diện qua cửa sổ thật và hồ sơ thử riêng trong workspace.

- `dotnet build src/NEXUSPlayer --no-restore` thành công, 0 lỗi và 0 cảnh báo.
- `dotnet test --no-restore` với `NEXUS_TEST_MEDIA` đã cấu hình cho kết quả **30 PASS, 0 FAIL, 0 SKIP**. Restore từ cache có cảnh báo NU1603 vì TestHost dùng Newtonsoft.Json 13.0.4 có sẵn thay cho 13.0.3. Kiểm toán NuGet qua mạng chưa chạy.
- Build Release toàn solution với bộ phân tích .NET thành công, 0 lỗi và 1 cảnh báo NU1603 đã nêu trên.
- Publish self-contained Windows x64 thành công. ISCC tạo `NEXUSPlayer-Setup.exe` thành công, lần biên dịch cuối 60,563 giây.
- Kết quả ma trận áp dụng đúng phạm vi ghi ở cột bằng chứng. Kiểm thử tích hợp libmpv dùng đầu ra null khi không cần cửa sổ. Các ca GUI có ghi rõ thao tác.

| ID | Trạng thái | Bằng chứng hoặc bước còn lại |
|---|---|---|
| T01 | PASS | MP4 H.264 hiển thị và tiến thời gian trong WPF từ bản portable. |
| T02 | PASS | MKV H.264/AAC phát từ bản cài, chạy đến EOF và chuyển sang tập 03. |
| T03 | PASS | Thời lượng 03:00:00 trên GUI và khoảng 10.800 giây qua libmpv. |
| T04 | PASS | libmpv xác nhận mốc 3.600 giây trong sai số 0,6 giây. |
| T05 | PASS | libmpv xác nhận mốc 7.200 giây trong sai số 0,6 giây. Tua bằng chuột cũng đưa GUI qua mốc hai giờ. |
| T06 | PASS | Tua 10.790 giây trên mẫu 3 giờ và đọc lại vị trí, sau đó tua ngược về 10 giây. |
| T07 | PASS | Kéo trên bản portable từ sau 02:02 về 01:00:00, rồi kéo đến gần cuối và quan sát 02:58:31. xUnit cũng xác minh gộp yêu cầu. |
| T08 | PASS | Bốn mốc MP4 và hai mốc MKV khi tạm dừng, trạng thái pause được giữ. |
| T09 | PASS | Đóng và mở lại bản portable, quan sát lời nhắc 02:01:06 và video phát tiếp quanh mốc đã lưu. |
| T10 | PASS | Đóng cửa sổ trong lúc phát. Lần mở sau đọc đúng mốc tiến độ vừa lưu. |
| T11 | NOT RUN | Mở MKV bằng đối số đã xác minh tìm thấy tập cạnh bên. Cần thử lệnh Open with từ Explorer. |
| T12 | PASS | Bản cài tự chuyển từ tập 02 sang 03, đánh dấu tập 02 đã xem. |
| T13 | PASS | xUnit tạo 12 tên Unicode và xác nhận thứ tự 1–12. |
| T14 | PASS | MP4 tên tiếng Việt có khoảng trắng phát từ bản portable. |
| T15 | PASS | MKV tên Nhật và Việt có khoảng trắng phát từ bản cài. |
| T16 | NOT RUN | API chọn thành công track SRT rời. Cần xác nhận phụ đề hiển thị đúng trên GUI. |
| T17 | PASS | API libmpv chọn và đọc lại ID phụ đề nhúng trên MKV tổng hợp. |
| T18 | PASS | API libmpv chọn và đọc lại ID kênh âm thanh thứ hai. |
| T19 | PASS | Một vòng vào toàn màn hình bằng F11 và thoát bằng Esc trên màn hình 1920×1080. Kiểm tra lặp kéo dài còn mở. |
| T20 | NOT RUN | Cần mở EXE với đường dẫn video bị thiếu và quan sát thông báo. |
| T21 | NOT RUN | Cần kiểm tra tệp hỏng và bộ chỉ mục sai trên GUI. |
| T22 | PASS | SQLite đọc lại được sau khi kết nối lại và khi khởi động lại ứng dụng. |
| T23 | PASS | Đối số đường dẫn Unicode có dấu ngoặc kép được nhận ở cả portable và bản cài. |
| T24 | PASS | Cài theo người dùng vào thư mục QA và khởi chạy EXE từ thư mục cài. |
| T25 | NOT RUN | Đã xác minh HKCU RegisteredApplications, Capabilities và lệnh mở với dấu ngoặc kép. Chưa kiểm tra hiển thị trong Windows Settings. |
| T26 | PASS | Gỡ bản QA. EXE và ProgID đã xóa, đăng ký ứng dụng không còn, tệp lịch sử QA vẫn tồn tại. Bộ cài cuối cũng được cài, đối chiếu SHA-256 của EXE và hai DLL, rồi gỡ sạch. |
| T27 | BLOCKED | Không có ổ ngoài thử nghiệm. |
| T28 | NOT RUN | Chưa thử tại 1366×768. |
| T29 | NOT RUN | Chưa thử với DPI cao. |
| T30 | BLOCKED | Chưa xác nhận máy thử có iGPU AMD phù hợp. |


## Wave 7–8 · 2.0 Beta 1

Restore, build Debug và Release thành công. Build Release bật analyzers SDK. NU1603 do kho NuGet cục bộ có Newtonsoft.Json 13.0.4 thay vì 13.0.3. Chạy xUnit Release với cả fixture và một MKV từ D:\TeraBoxDownload: **89 đạt, 0 lỗi, 0 bỏ qua**. Test process mở tuần tự 20 phiên libmpv không xuất hình, thử bốn preset và bật/tắt yêu cầu giải mã phần cứng. Mốc tua xác nhận ở phân vị giữa 79,2 ms và p95 94,7 ms. Private bytes tiến trình kiểm thử tăng 29,9 MiB trong mẫu đó, chưa đủ kết luận về rò rỉ hoặc bộ nhớ GPU. Fixture SQLite 10.000 hàng ghi lô 1.404 ms, đọc và lọc 212 ms. FFmpeg thumbnail trên fixture MKV mất 80–92 ms mỗi ảnh trong 5 lần chạy CLI, gồm khởi động FFmpeg và mã hóa PNG. Chưa đo quét đĩa thực trong lần này.

| Mẫu đơn, cùng máy | Input idle (ms) | Working set (MiB) | Private (MiB) | CPU toàn máy quy đổi (%) |
| --- | ---: | ---: | ---: | ---: |
| Wave 6 idle | 625 | 124,9 | 72,8 | 0,06 |
| Wave 7 idle | 686 | 140,4 | 76,5 | 3,11 |
| Wave 6 mở MKV | 588 | 230,2 | 164,0 | 3,50 |
| Wave 7 mở MKV | 594 | 238,0 | 165,8 | 2,99 |

Input idle đo vòng thông điệp WPF. CPU tiến trình được chia theo số CPU logic trong cửa sổ lấy mẫu bốn giây. Mỗi ô là một lần đo, có tải build/đóng gói trên máy QA. Số idle CPU và RAM cao hơn ở mẫu Wave 7; cần chạy lặp khi máy rảnh để xác định có hồi quy. Bộ điều hợp quan sát được là AMD Radeon (TM) Graphics, driver 31.0.21925.1001.

| Hành trình | Mức xác minh |
| --- | --- |
| A · Phim dài | Test libmpv phim ba giờ và vị trí tua. NOT RUN toàn bộ chuỗi WPF đóng/mở lại ở cuối phim trong lần này. |
| B · Anime | Test nhóm tập Unicode, điều hướng và lưu lịch sử. NOT RUN chuỗi Explorer tập 03 → tập 04 và khởi động lại. |
| C · Cinema | Track, seek và playback có test native. NOT RUN chuỗi WPF đổi phụ đề, âm lượng, timeline, fullscreen và mini liên tục. |
| D · Dữ liệu | Test migration v4→v5 giữ tiến độ/dấu trang, lưu hồ sơ và mốc. |
| E · Tệp lỗi | Test tệp hỏng, tệp thiếu và bảo vệ khi chưa có metadata. NOT RUN lỗi driver hoặc DLL bằng fault injection. |

Kiểm tra trực tiếp bản portable trên AMD xác nhận **d3d11va** đang hoạt động với H.264, **gpu-next** kết xuất, màn hình báo 60 Hz và không báo bỏ khung tại thời điểm đọc. Với cùng video, chuyển toàn màn hình → cửa sổ nhỏ → cửa sổ thường giữ đồng hồ phát tăng từ 00:00:53 đến 00:01:00. Phép thử này chưa gồm đổi phụ đề và âm lượng trong cùng hành trình. Không suy rộng kết quả sang Intel, codec khác hoặc màn hình HDR.

Bộ cài Inno 7 tạo thành công. Harness cài bản 0.1.0, mở MKV Unicode từ dòng lệnh, nâng cấp tại chỗ, kiểm tra EXE phiên bản 2.0, kiểm tra OpenWithProgids cho sáu định dạng và lệnh có dấu ngoặc kép, mở lại bản mới, gỡ cài đặt và so SHA-256 của SQLite trước/sau từng thao tác cài đặt. Tất cả bước của harness đạt. Chưa thao tác menu Open With bằng Explorer và chưa thử shortcut Ứng dụng mặc định bằng chuột.
`n## Giao diện 2.1 · 89/89 test Release với fixture và một MKV được chỉ định. Kiểm chứng trực quan WPF chưa chạy.

## 2.1 — Đại tu giao diện (12/11/2026)

- `dotnet build NEXUSPlayer.sln -c Release -p:RunAnalyzers=true`: 0 lỗi.
- `dotnet test -c Release` với `NEXUS_TEST_MEDIA=build/test-media`: **107 đạt · 0 lỗi · 1 bỏ qua** (cần `NEXUS_USER_TEST_MEDIA`).
- Test mới (`UiOverhaulTests.cs`, `PlaybackTests.cs`):
  - Phân loại 5 ví dụ trong đặc tả; năm và độ phân giải không bị hiểu là số tập.
  - Tua nhanh đủ 5 mức, giới hạn ở đầu/cuối video, phim 3 giờ, bấm liên tục nhiều lần.
  - Tương phản chữ của mọi chủ đề; chuyển đổi HSV ↔ HEX.
  - Đọc được cài đặt cũ còn khóa phụ đề; cài đặt mới lưu bền; lịch sử xem còn nguyên.
  - Preset âm thanh: bộ lọc thật trong libmpv; về Mặc định thì xóa bộ lọc.
  - Phụ đề luôn tắt (`sid=no`).
  - Ambient lấy khung hình thật mà không làm đổi vị trí phát hay trạng thái tạm dừng.
  - Thẻ thư viện tôn trọng phần sửa tay.
- Test đã gỡ theo yêu cầu bỏ tính năng: nạp phụ đề ngoài, tự nạp SRT, đọc chương.
- Kiểm tra trực quan: xem `docs/UI_UX_REVIEW_2.1.md`.
