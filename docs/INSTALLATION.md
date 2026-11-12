# MK Player 2.1 · Cài đặt

## Bản portable

Chép nguyên thư mục `dist/portable` rồi mở `MKPlayer.exe` trong thư mục đó. Gói đã kèm runtime .NET và `libmpv-2.dll`, không cần cài thêm.

## Bộ cài `MKPlayer-Setup.exe`

1. Đóng NEXUS Player hoặc MK Player nếu đang mở.
2. Chạy `dist/installer/MKPlayer-Setup.exe`. Bộ cài chỉ cài cho tài khoản hiện tại, không cần quyền quản trị.
3. Nếu máy đã có **NEXUS Player**, bộ cài sẽ:
   - Tự gỡ NEXUS Player trong chế độ im lặng.
   - Xóa lối tắt cũ và mục đăng ký Default Apps / Open With của NEXUS.
   - Giữ ProgId `NEXUSPlayer.Video` nhưng trỏ sang `MKPlayer.exe`. Nếu trước đây bạn đã chọn NEXUS Player làm ứng dụng mặc định, video vẫn mở được (giờ bằng MK Player). Bộ cài không sửa `UserChoice` của Windows.
4. Mở MK Player từ Start Menu. Ở lần mở đầu tiên, dữ liệu trong `%LOCALAPPDATA%\NEXUSPlayer` được sao lưu, kiểm tra rồi chép sang `%LOCALAPPDATA%\MKPlayer`.
5. Để chọn ứng dụng mặc định, dùng lối tắt **MK Player - Ứng dụng mặc định**, tìm **MK Player** và chọn từng đuôi tệp. Cũng có thể dùng **Open With** trong Explorer.
6. Gỡ qua **Cài đặt Windows → Ứng dụng đã cài đặt**. Bộ gỡ giữ lại thư mục dữ liệu.

## Sao lưu và khôi phục

- Bản sao lưu tự động nằm trong `%LOCALAPPDATA%\MKPlayer\migration-backup\<thời điểm>\`.
- Kết quả chuyển dữ liệu (số bản ghi từng bảng) nằm trong `migration-from-nexus.json`.
- Để khôi phục:
  1. Đóng MK Player.
  2. Đổi tên `%LOCALAPPDATA%\MKPlayer` thành tên khác.
  3. Mở lại app. Dữ liệu sẽ được chuyển lại từ thư mục NEXUSPlayer cũ, vì thư mục này vẫn còn nguyên.
- Khi đã chắc dữ liệu đầy đủ, bạn có thể tự xóa `%LOCALAPPDATA%\NEXUSPlayer`.

## Lưu ý

- Bộ cài chưa được ký số. Chỉ chạy bản lấy từ nguồn bạn tin cậy.
- Muốn có ảnh xem trước trên thanh thời gian, cài FFmpeg vào PATH.
