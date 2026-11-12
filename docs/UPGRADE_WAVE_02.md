# Upgrade Wave 2

Wave 1 vẫn có handle libmpv riêng cho từng tệp, seek theo ID và lấy vị trí xác nhận bất đồng bộ. Tiếp tục dùng đường phát đó. SQLite v1 có bảng progress theo đường dẫn và cài đặt JSON. Wave 2 thêm bảng theo định danh media và bảng cài đặt trong giao dịch, giữ bảng cũ. Danh sách tập dùng nhóm có tín hiệu đủ mạnh, cùng thứ tự và metadata người dùng sửa.

## Nhận diện và danh sách tập

- Bỏ tiền tố nhóm phát hành trong ngoặc vuông, chuẩn hóa Unicode, khoảng trắng và dấu phân cách. Đọc các mẫu Season/Episode, SxxExx, EP, Tập và tiêu đề có hậu tố số.
- Chỉ nhóm khi có ít nhất hai tệp có cùng tên nhóm đã chuẩn hóa và không trùng cặp mùa/tập. Tên chỉ có ký hiệu tập dùng nhóm ẩn danh trong thư mục. Khi thiếu tín hiệu hoặc có số tập trùng, danh sách dùng thứ tự tự nhiên và tắt tự chuyển sang tệp khác.
- Nhấp phải vào tập, chọn **Sửa thông tin và thứ tự tập…** để lưu tên nhóm, mùa, tập, tiêu đề và thứ tự ưu tiên. Thứ tự có số được xếp trước, các mục còn lại dùng mùa/tập hoặc tên.
- Danh sách hiển thị tập đang phát, tiến độ, thời lượng đã biết, trạng thái tự hoàn thành hay đánh dấu thủ công và tệp không khả dụng đã biết. Tập trước/sau và tự chuyển đều bỏ qua tệp bị ẩn hoặc không mở được. Tự chuyển chỉ dùng nhóm có độ tin cậy đủ cao. Có thể hủy đếm ngược bằng Esc.

## SQLite, định danh và tiếp tục xem

- Migration v0/v1 lên v2 dùng một giao dịch SQLite, giữ nguyên bảng progress cũ và chép dữ liệu sang media_progress. Phiên bản được cập nhật trong cùng giao dịch. Nếu tạo bảng hoặc chép dữ liệu lỗi, đóng kết nối sẽ rollback. Cấu hình JSON cũ được đọc khi chưa có cấu hình SQLite.
- media_progress lưu định danh, đường dẫn hiện tại, tiến độ và trạng thái. episode_metadata lưu danh sách tập đã nhận diện và sửa tay, gồm metadata tương đương series/mùa/tập. user_settings lưu cấu hình, playback_history ghi checkpoint và EOF. Các lần autosave đọc và hợp nhất đánh dấu thủ công trong cùng giao dịch ghi. Hai phiên phát cùng một video dùng vị trí của giao dịch ghi sau cùng.
- Dấu vân tay SHA-256 lấy tối đa ba mẫu 64 KiB ở đầu, giữa và cuối. Chỉ nối lại khi kích thước, thời gian sửa và dấu vân tay khớp một bản ghi duy nhất, thư mục cũ vẫn truy cập được và xác nhận được tên cũ không còn. Bản sao còn tồn tại song song có định danh riêng. Metadata và tiến độ được chuyển trong cùng giao dịch.
- Lưu định kỳ khoảng 5 giây, khi tạm dừng, đổi/dừng video, thoát và EOF hợp lệ. Khi đang khôi phục, vị trí ban đầu không ghi đè tiến độ. Tua xác nhận từ libmpv mới mở khóa lưu tiếp. Tua khôi phục lỗi giữ mốc cũ cho tới lần tua xác nhận hoặc EOF. Ngưỡng mặc định 95%, giá trị thời lượng mới cần ổn định trước khi autosave có thể đánh dấu hoàn thành. Cờ EOF được xử lý một lần mỗi handle.
- Khi SQLite lỗi ghi, giữ tiến độ trong phiên để thử lại. Đổi video hoặc dừng bị giữ lại nếu chưa ghi được. Khi thoát, ứng dụng hỏi trước nếu việc thoát có thể mất tiến độ chưa ghi.

## Sao lưu và phục hồi

1. Đóng mọi cửa sổ NEXUS Player. Trong **Cài đặt → Mở thư mục dữ liệu**, vị trí mặc định là `%LOCALAPPDATA%\NEXUSPlayer`. Nếu có `NEXUS_DATA_DIR`, dùng thư mục tương ứng.
2. Sao chép toàn bộ thư mục dữ liệu sang thư mục sao lưu có ngày giờ. Giữ cả history.db, các tệp SQLite phụ nếu có và settings.json. Migration này chỉ thêm cấu trúc nên không cần thay thế hay xóa dữ liệu gốc.
3. Để phục hồi, đóng ứng dụng, đổi tên thư mục hiện tại để giữ bản dự phòng rồi chép bản sao lưu về đường dẫn cũ. Mở lại và kiểm tra một tập có tiến độ biết trước. Muốn quay lại Wave 1, dùng bản sao schema v1. Wave 1 từ chối mở schema v2.
4. Khi ổ rời chưa kết nối, cắm lại rồi mở lại video hoặc quét thư mục. Khi ổ dữ liệu đầy hoặc SQLite bị khóa, giải phóng dung lượng hoặc đóng tiến trình giữ khóa rồi thử lưu lại. Bản v1 chưa từng lấy dấu vân tay cần được mở ở đường dẫn cũ trước khi có thể tự nối lại khi đổi tên.

## Xác minh

- Release toàn solution: 0 lỗi, 1 cảnh báo NU1603 từ cache NuGet. xUnit: 44 đạt, 0 lỗi, 0 bỏ qua. Dùng SQLite thật cho migration, rollback, khóa ghi, đổi tên, cấu hình, đánh dấu và ghi đồng thời. Suite libmpv Wave 1 vẫn chạy với fixture MP4 3 giờ và MKV Unicode.
- Mở bản portable bằng đối số `S01E03.mp4` trong thư mục QA. Danh sách hiển thị 1, 2, 3, 10 và loại phim riêng. Dùng Tập tiếp/Tập trước để đi 03 → 10 → 03. SQLite giữ cả hai mốc. Đóng ở mốc 41 giây, mở lại tự phát tiếp và quan sát mốc 46 giây.
- Fixture tập 01 dài 8 giây tự chuyển sang tập 02 sau đếm ngược 1 giây. Tập 01 hiển thị 100%. Cơ sở dữ liệu có đúng một bản ghi EOF.
- Portable và bộ cài đã được tạo lại. Chưa chạy vòng cài/gỡ Wave 2, chưa thao tác trực tiếp qua liên kết Explorer và chưa mô phỏng đầy đĩa, mất điện hoặc rút ổ rời thực tế. Không dùng hồ sơ xem cá nhân để kiểm thử.

```powershell
dotnet restore NEXUSPlayer.sln
pwsh -File scripts/fetch-mpv.ps1
pwsh -File scripts/generate-test-media.ps1
$env:NEXUS_TEST_MEDIA = (Resolve-Path build/test-media).Path
dotnet build NEXUSPlayer.sln -c Release --no-restore
dotnet test NEXUSPlayer.sln -c Release --no-build --no-restore
```
