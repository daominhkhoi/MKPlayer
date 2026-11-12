# Upgrade Wave 5

Kiểm toán: thư viện Wave 4 quét danh sách đường dẫn theo yêu cầu, chưa có chỉ mục lưu trên đĩa. Wave 2 có nhận diện tập, sửa metadata và tiến độ theo định danh. Wave 4 có cache ảnh FFmpeg riêng và SQLite v3 lưu dấu trang. Wave 5 dùng lại các thành phần này, bổ sung catalog và hồ sơ cục bộ trong giao dịch v4.

## Thư viện và luồng sử dụng

- Nút **Thư viện** mở màn hình riêng trong NEXUS Player. **Dạng ảnh** bật lưới poster. Bỏ chọn để chuyển sang danh sách. Tìm theo tên phim, tệp hoặc series, rồi lọc theo mùa, trạng thái xem hoặc tệp không khả dụng. Các bộ lọc xem gần đây, tiếp tục xem, phim đang xem, phim đã xem và mới thêm dùng hồ sơ đang chọn.
- **Quản lý thư mục** dùng để đăng ký, quét, làm mới từng thư mục, hủy và bỏ đăng ký. Bỏ đăng ký giữ tệp và dữ liệu lịch sử. Chỉ quét thư mục đã chọn, gồm thư mục con, và bỏ qua reparse point. Thư mục không truy cập được hiển thị cảnh báo, bản ghi vẫn giữ lại.
- Nhấp phải vào video để chỉnh tiêu đề, mùa, tập, thứ tự, đổi tên/gộp series hoặc chuyển riêng một tập sang nhóm khác. Tên nhóm và số mùa được suy ra từ quy tắc tên tệp hiện có, bổ sung thư mục Season/Mùa/S có số. Chỉnh sửa dùng chung bảng episode_metadata, giữ nguyên định danh.
- Ưu tiên poster chọn tay, poster.jpg, folder.jpg, cover.png, backdrop.jpg/png; nếu thiếu thì dùng lại ThumbnailCache Wave 4. Chỉ nạp ảnh cho mục đã hiện, có hủy khi tái sử dụng card. Hai worker ảnh và một worker FFmpeg giới hạn đồng thời.
- **Hồ sơ mới** tạo tên và biểu tượng cục bộ. Chuyển hồ sơ lưu phiên cũ trước, dừng playback và nạp lịch sử hồ sơ mới. Metadata, poster và bookmark Wave 4 dùng chung. Tiến độ, đã xem, tiếp tục xem và sự kiện xem tách theo hồ sơ.

## Dữ liệu, chỉ mục và relink

SQLite v4 thêm catalog, profiles, profile_progress và profile_events. Backfill tiến độ và sự kiện v3 vào hồ sơ **Mặc định** trong cùng giao dịch. Giữ bảng cũ và bookmark. Khi quét, chỉ lấy mẫu và chạy ffprobe cho tệp mới hoặc có kích thước/thời gian sửa thay đổi. Lưu lô 100, hủy giữa tệp/lô, chỉ đánh dấu thiếu sau khi có đủ thông tin về thư mục. Một probe mỗi lần, giới hạn 5 giây. Dung lượng và thời gian sửa lấy từ hệ thống tệp. Codec, độ phân giải và thời lượng lấy từ metadata ffprobe mà không giải mã toàn bộ video. Thời lượng có thể bổ sung khi libmpv mở video.

Tìm lại tệp yêu cầu chọn một thư mục tìm kiếm. So khớp kích thước và dấu vân tay lấy mẫu đầu/giữa/cuối, trình bày ứng viên và yêu cầu chọn đích. Kết nối cả thư mục chỉ đề nghị các cặp duy nhất. Xác minh lại ứng viên trước khi ghi, từ chối ghi đè dữ liệu của định danh khác có lịch sử hoặc dấu trang. Tiến độ và bookmark vẫn gắn định danh ban đầu.

Sao lưu trước khi đổi phiên bản bằng cách đóng mọi cửa sổ rồi sao chép toàn bộ thư mục hồ sơ, mặc định `%LOCALAPPDATA%\NEXUSPlayer`. Muốn quay lại Wave 4 thì dùng bản sao schema v3. Phiên bản cũ từ chối mở schema v4.

## Kiểm chứng

- Release build **0 lỗi**, **1 cảnh báo NU1603** do cache NuGet. **67/67 xUnit PASS**. Suite có migration v3, hồ sơ riêng, giữ bookmark khi relink, quét bị hủy, thư mục thiếu, file Unicode và ffprobe MKV thật. Các ca libmpv Wave 1–4 vẫn chạy.
- GUI portable quét 4 fixture, hiển thị ảnh từ folder.jpg và thumbnail FFmpeg, tìm **Tập 03**, chuyển dạng danh sách và phát MKV. Khi khởi động lại, thư viện dùng chỉ mục đã lưu. **Mặc định** có Tập 03 đã xem 100%. **Khách QA** thấy cùng tệp ở trạng thái chưa xem. Chuyển lại khôi phục trạng thái 100%. Sidebar và thư viện đều hiển thị **Mùa 2**.
- Bộ cài x64 đã biên dịch. Chưa chạy cài/gỡ Wave 5. Chưa thử rút ổ vật lý, relink nhiều ứng viên qua GUI, đổi poster tay qua GUI hoặc thao tác WPF với 10.000 mục.

### Phép đo fixture SQLite

Một lần chạy Release, mili giây. Cột truy vấn gồm đọc SQLite, tạo model và lọc ngoại tuyến. Đây là phép đo trên cơ sở dữ liệu sinh, không đo quét đĩa, ffprobe hoặc tốc độ vẽ WPF.

| Số mục | Ghi theo lô | Đọc và lọc |
|---:|---:|---:|
| 100 | 46,9 | 1,7 |
| 1.000 | 120,6 | 11,6 |
| 5.000 | 888,4 | 79,3 |
| 10.000 | 1220,6 | 113,5 |

### Giới hạn

- Ứng dụng dùng ffprobe/FFmpeg có sẵn trong PATH hoặc cạnh EXE. Khi thiếu, quét vẫn chạy và dùng metadata tên tệp, ảnh cục bộ hoặc thông tin phát đã biết. Bộ cài không kèm FFmpeg.
- Tệp thay đổi nội dung mà vẫn giữ nguyên kích thước và thời gian sửa có thể bị bỏ qua trong quét tăng dần. Dấu vân tay lấy mẫu hỗ trợ tìm ứng viên, không thay thế đối chiếu toàn tệp. Bản ghi cũ chưa có dấu vân tay cần quét ở đường dẫn còn truy cập được trước khi tìm lại bằng cách này.
- Lưới ảo hóa theo hàng, kết quả truy vấn tạo ngoài Dispatcher. Phép đo SQLite chưa xác nhận độ mượt của thao tác cuộn liên tục trên thư viện 10.000 mục.

```powershell
pwsh -File scripts/generate-test-media.ps1
$env:NEXUS_TEST_MEDIA = (Resolve-Path build/test-media).Path
dotnet build NEXUSPlayer.sln -c Release --no-restore
dotnet test NEXUSPlayer.sln -c Release --no-build --no-restore --logger 'console;verbosity=detailed'
pwsh -File scripts/package.ps1 -Compiler 'C:\duong-dan\ISCC.exe'
```

