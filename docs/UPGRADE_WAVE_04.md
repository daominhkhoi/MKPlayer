# Upgrade Wave 4 · Timeline, chương và dấu trang

Giữ bộ điều khiển SeekState và đường xác nhận vị trí bất đồng bộ từ Wave 1. Thumbnail tách khỏi handle libmpv đang phát. Chương lấy từ quan sát chapter-list. Dấu trang gắn định danh Wave 2 và được thêm bằng migration v3.

## Thao tác và thiết kế

- Timeline có đồng hồ vị trí phát thực, dải đã phát, dải đệm khi libmpv báo, và tay nắm xem trước riêng. Mốc chương xanh lam, dấu trang vàng và A–B xanh lục có tên truy cập và bấm được. Toạ độ chuột và marker dùng cùng mép track theo DIP.
- Di chuột hoặc kéo thanh tua để xem mốc và ảnh. Popup WPF dùng cửa sổ riêng để hiển thị phía trên vùng video HWND, do WPF xử lý biên màn hình. Sau 150 ms ở cùng nhóm 2 giây, FFmpeg seek trên đầu vào cục bộ và lấy một khung 192×108. Ảnh truyền qua stdout, giải mã ngoài Dispatcher và không gọi handle đang phát.
- Cache LRU chỉ dùng RAM, mặc định 12 MiB dữ liệu ảnh nén, giới hạn 0–64 MiB và tối đa 512 mục. Đĩa dùng 0 byte cho cache. Khóa gồm đường dẫn, kích thước, thời gian sửa và nhóm mốc. Một tác vụ tạo ảnh chạy tại một thời điểm; các yêu cầu đồng thời dùng lại kết quả sau khi worker mở khóa. Giới hạn mỗi ảnh 512 KiB, mỗi lần trích 6 giây và một luồng giải mã FFmpeg. Rời timeline, đổi tệp hoặc thoát sẽ hủy yêu cầu. Khi thoát, ứng dụng chờ worker dọn tiến trình.
- Mở **Chương & dấu trang** để nhảy chương, tạo dấu trang bằng số giây, sửa tiêu đề/mô tả và xóa. Chương lấy qua sự kiện chapter-list bất đồng bộ của libmpv. Tệp không có chương sẽ tắt submenu. Nhảy chương và dấu trang đi qua bộ tua chính xác hiện có.
- Đặt A và B tại vị trí phát, rồi chọn **Bật lặp A–B**. Ứng dụng kiểm tra A < B và thời lượng, dùng ab-loop-a/b của libmpv. Nhảy dấu trang hoặc tua ra ngoài đoạn sẽ tắt lặp. EOF bất thường khi đang lặp không tự hoàn tất tập hay chuyển tập.
- SQLite v3 thêm bảng bookmarks và chỉ mục trong cùng giao dịch với cập nhật phiên bản. Tiến độ, cài đặt và bảng cũ được giữ nguyên. Dấu trang lưu theo MediaId, có ngày tạo và trường tham chiếu ảnh tùy chọn. Cache RAM hiện không lưu tham chiếu ảnh qua lần chạy.

Tài liệu API [libmpv](https://mpv.io/manual/stable/#command-interface) và [FFmpeg](https://ffmpeg.org/ffmpeg.html).

## Kiểm chứng

| Ca | Kết quả |
|---|---|
| Ánh xạ timeline ở 360, 620, 1920 DIP | PASS qua xUnit, đối chiếu vị trí marker với phép đổi ngược. |
| Cache đồng thời, giới hạn, đổi nội dung tệp, xóa cache | PASS qua xUnit với bộ trích kiểm soát được. |
| Hủy và chờ worker, tệp bị xóa trong lúc tạo ảnh | PASS qua xUnit mô phỏng worker đang trích. Xóa tệp trong khi tiến trình FFmpeg thật giữ handle: NOT RUN. |
| FFmpeg trên media thật | PASS với fixture và giao diện portable. Khung ở 01:57:00 hiện trong lúc video chính chạy khoảng 00:00:23. Test tích hợp cũng xác nhận pause và mốc phát không bị FFmpeg đổi. |
| Không có FFmpeg | PASS với tiến trình QA dùng PATH riêng. Popup vẫn hiện 02:54:57 và thông báo Cần FFmpeg để xem ảnh, video vẫn chạy. |
| Chương và tua | PASS với MKV có và không có chương. Trên GUI, bấm marker chương thứ hai đưa video về mốc 00:00:10 và tiếp tục phát. |
| Dấu trang, SQLite v2 → v3 | PASS. Unit test kiểm tra migration, mở lại, sửa, xóa, timestamp không hợp lệ và tiến độ cũ. GUI tạo dấu trang 02:00:00, bấm marker tua tới mốc đó và mở lại vẫn thấy dấu trang. |
| Biên A–B và lặp | PASS qua test validation và libmpv thật, vị trí quay từ vùng B về A, không phát sinh EOF. Thao tác đặt A/B trên GUI: NOT RUN. |
| Đóng sau yêu cầu preview mới | PASS trên portable. Chưa xác định FFmpeg đã bắt đầu hay vẫn còn ở khoảng debounce tại thời điểm đóng. |
| Hiệu năng và bố cục | Đồng hồ phát tiếp tục trong thử nghiệm hover. Chưa đo CPU, khung hình rơi khi rà liên tục, DPI cao hoặc nhiều màn hình. |

## Build và tái hiện

Release build 0 lỗi, 1 cảnh báo NU1603 do cache NuGet. xUnit **59 PASS, 0 FAIL, 0 SKIP**. Inno Setup biên dịch thành công. Kiểm thử giao diện dùng hồ sơ QA riêng. Vòng cài/gỡ Wave 4: NOT RUN.

```powershell
pwsh -File scripts/generate-test-media.ps1
$env:NEXUS_TEST_MEDIA = (Resolve-Path build/test-media).Path
dotnet build NEXUSPlayer.sln -c Release --no-restore
dotnet test NEXUSPlayer.sln -c Release --no-build --no-restore
pwsh -File scripts/package.ps1 -Compiler 'C:\duong-dan\ISCC.exe'
```

Bản cài không kèm FFmpeg. Để bật ảnh xem trước, đặt ffmpeg.exe cạnh NEXUSPlayer.exe hoặc cài FFmpeg có trong PATH, rồi khởi động lại ứng dụng. Xem **Cài đặt → Bộ nhớ ảnh xem trước** để đổi hạn mức hoặc xóa cache.
