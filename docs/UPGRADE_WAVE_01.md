# Upgrade Wave 1 · Ổn định phát và tua

## Kiểm toán và kế hoạch

- Mỗi tệp có một handle libmpv và một HWND WPF. Dispatcher xử lý sự kiện, native giải mã và giữ đồng bộ A/V. Giữ vòng đời này và hủy handle trước HWND.
- Phản hồi lỗi tua chưa kiểm tra ID trùng yêu cầu. Timeout đang đóng video. Giá trị position tạm thời có thể được chấp nhận ngay sau lỗi.
- Mở thư mục đang quét làm lệnh mở mới bị bỏ qua. Hộp thoại tiếp tục chạy vòng lặp Dispatcher lồng nhau, vì vậy cần kiểm tra lại phiên sau khi đóng hộp thoại.
- Kế hoạch gồm ghép phản hồi lệnh với ID, giữ vị trí xác nhận và preview riêng, giữ phiên khi tua lỗi, nhận yêu cầu mở mới nhất, bổ sung tua theo keyframe và chẩn đoán theo yêu cầu.
- Workspace không có metadata Git. Phạm vi gồm lớp libmpv, bộ điều khiển tua, cửa sổ WPF, kiểm thử và tài liệu.

## Checklist

- [x] Build solution và chạy xUnit.
- [x] Kiểm tra tua chính xác và keyframe trên fixture thật.
- [x] Kiểm tra yêu cầu cũ, kéo thanh tua, đổi phiên và lỗi native.
- [x] Ghi rõ phạm vi kiểm thử GUI, codec và hiệu năng.


## Thiết kế và kết quả

- Luồng phát có các pha chờ, tải, sẵn sàng, chờ tua, đang tua và phát/tạm dừng. Vị trí xem, preview khi kéo, đích đang chờ, đích đang chạy và vị trí xác nhận cuối được tách riêng. Chỉ giữ đích chờ mới nhất.
- Mỗi tệp có handle riêng. Phản hồi lệnh phải đúng ID và có cặp sự kiện SEEK/PLAYBACK_RESTART trước khi yêu cầu đọc vị trí bất đồng bộ. Vị trí zero tạm thời không xác nhận một đích tua chính xác ở xa đầu tệp. Chế độ keyframe có thể xác nhận keyframe đầu tệp nếu nguồn trả về vị trí đó.
- Sau timeout, giữ vị trí hiển thị và phiên hiện tại, chờ phản hồi cũ trước khi cho phép yêu cầu mới. Nếu khôi phục vị trí thất bại, giữ tiến độ đã lưu cho tới khi có vị trí tua xác nhận hoặc phát đến hết. Ý định phát/tạm dừng trong lúc tải được áp dụng khi tệp sẵn sàng.
- Dispatcher nhận các thuộc tính thời gian, pause, seekable và seeking từ sự kiện libmpv. Đọc mẫu xác nhận tua bằng API bất đồng bộ. Chẩn đoán trong **Tùy chọn phát** lấy một mẫu khi mở. Khởi tạo, hủy handle, đọc metadata khi mở tệp và chẩn đoán theo yêu cầu vẫn đồng bộ.
- Build Release: 0 lỗi, 1 cảnh báo NU1603 đã có từ cache NuGet. xUnit: 37 đạt, 0 lỗi, 0 bỏ qua. Fixture 3 giờ xác nhận tua chính xác và keyframe, fixture MKV xác nhận pause/phát và đổi handle, tệp hỏng xác nhận mã lỗi native.
- Bản portable thực tế phát MP4 3 giờ, thao tác bấm timeline xác nhận **00:38:53**, sau đó tiếp tục chạy. Chẩn đoán hiển thị H.264, d3d11va, 2 FPS và 0 khung hình bỏ tại thời điểm đọc.
- Publish portable x64 và biên dịch bộ cài thành công. Chưa chạy lại cài/gỡ Wave 1. Ca 6 giờ chỉ kiểm tra toán học. Chưa đo độ trễ đuôi trên ổ mạng hoặc tệp lỗi nặng, chưa stress kéo liên tục hay toàn màn hình trên nhiều GPU.

## Tái hiện

Chạy tại thư mục gốc sau khi đã có SDK .NET 10, FFmpeg và libmpv x64. Với bản checkout mới, chạy script tải libmpv và restore trước.

```powershell
pwsh -File scripts/fetch-mpv.ps1
dotnet restore NEXUSPlayer.sln
pwsh -File scripts/generate-test-media.ps1
$env:NEXUS_TEST_MEDIA = (Resolve-Path build/test-media).Path
dotnet build NEXUSPlayer.sln -c Release --no-restore
dotnet test NEXUSPlayer.sln -c Release --no-build --no-restore
pwsh -File scripts/package.ps1 -Compiler 'C:\duong-dan\ISCC.exe'
```

Phiên QA này dùng cấu hình cache cục bộ tại `build/NuGet.local.config` khi đóng gói. Tham chiếu [lệnh seek của mpv](https://mpv.io/manual/stable/#command-interface).
