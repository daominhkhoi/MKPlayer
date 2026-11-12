# Thiết kế Thư viện thông minh

## Thư mục đã lưu

- Danh sách thư mục nằm trong `Preferences.Folders`. Thời điểm quét gần nhất nằm trong `FolderScans`. Phân loại do người dùng sửa nằm trong `FolderKinds`. Cả ba được lưu trong `user_settings`.
- Các thao tác (`Views/LibraryView.xaml`):
  - Thêm thư mục.
  - Quét thông minh.
  - Làm mới riêng thư mục đang chọn.
  - Mở thư mục trong File Explorer.
  - Kết nối lại khi thư mục đã chuyển chỗ (đối chiếu dấu vân tay tệp).
  - Gỡ khỏi thư viện.
  - Hủy quét.
- Gỡ thư mục **không xóa tệp** và không xóa lịch sử xem.
- Ổ đĩa đã rút được đánh dấu "Không truy cập được", dữ liệu vẫn giữ.
- Quét dùng lại `LibraryIndexer.Scan`:
  - Quét tăng dần, bỏ qua tệp có kích thước và thời gian sửa không đổi.
  - Mỗi lần chỉ xử lý một thư mục và một tệp, để giới hạn tải lên ổ đĩa.
  - Ghi SQLite theo lô 100 bản ghi. Có thể hủy giữa chừng.
  - Bỏ qua thư mục symlink/junction (reparse point).
- Có tùy chọn tự quét lại khi khởi động. Tùy chọn này chạy nền và mặc định tắt.

## Quy trình phân loại (`MediaClassifier.cs`)

1. Liệt kê video theo từng "thư mục series". Thư mục con `Season NN` được gộp lên thư mục cha.
2. Chuẩn hóa tên tệp: bỏ `[nhóm phát hành]`, `(năm)`, độ phân giải, codec, dấu chấm và gạch dưới.
3. Đọc số mùa/tập (`MediaFiles.Parse`). Các dạng hỗ trợ:
   - `S01E01`
   - `Episode 01`, `EP01`
   - `Tập 01`, `Tap 01`
   - `Anime - 01`
   - `Name (01)`
   - `Series.Name.01`
   - `[Nhóm] Tên - 01 [1080p]`
4. Không coi năm (1900–2099) hay độ phân giải (480/720/1080/1440/2160) là số tập.
5. Gom nhóm theo tên series, dùng độ giống nhau giữa các tập từ (token-set similarity ≥ 0,6).
6. Tệp chỉ có số ở cuối, ví dụ `Tên 10.mkv`, chỉ được ghép vào series khi trong cùng thư mục đã có series cùng tên. Nhờ vậy `Toy Story 3` vẫn là phim lẻ.
7. Thời lượng chỉ là một tín hiệu: hai "tập" cùng dài trên 70 phút bị giảm độ tin cậy. Tập dài vẫn có thể là phim bộ.
8. Kết luận cho mỗi thư mục là một trong: Phim lẻ, Phim bộ, Bộ sưu tập phim (theo tỉ lệ phim dài và có năm), Hỗn hợp. Kèm điểm tin cậy.
9. Thứ tự ưu tiên: sửa tay từng tập (`episode_metadata`) > loại thư mục do người dùng chọn > tự động. Lần quét sau không ghi đè phần sửa tay.

## Thao tác sửa

Người dùng có thể:

- Xác nhận phân loại, hoặc đánh dấu "Là phim lẻ" / "Là phim bộ".
- Trả thư mục về nhận diện tự động.
- Đổi tên hoặc gộp series (nhập tên series đã có để gộp).
- Tách một tập ra thành phim lẻ.
- Sửa mùa, tập và thứ tự.
- Chọn poster.
- Tìm lại tệp đã di chuyển.

Tiến độ xem gắn với `media_id`, nên không bị mất khi sửa thông tin.

## Hiển thị

- **Thẻ phim lẻ:** poster/ảnh, thời lượng, tiến độ.
- **Thẻ phim bộ:** số mùa, số tập, số tập đã xem và tiến độ tổng.
- **Thẻ thư mục:** số video và trạng thái.
- Bảng chi tiết bên phải liệt kê từng tập. Nhấp đúp để phát, nhấp phải để sửa.
- Bộ lọc: Tất cả, Phim lẻ, Phim bộ, Thư mục, Đang xem, Đã xem, Cần xác nhận.
- Chế độ lưới hoặc danh sách được lưu lại.
- Danh sách dùng ảo hóa (virtualization), ảnh poster nạp lười.
