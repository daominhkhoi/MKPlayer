# Đổi tên NEXUS Player → MK Player

**Tên mới:** MK Player · **Viết tắt:** MK (Minh Khôi) · **Tagline:** Your Cinema. Your Way. · **Tác giả:** Minh Khôi · **Phiên bản:** 2.1.0

## Tệp đã đổi tên

| Cũ | Mới |
|---|---|
| `NEXUSPlayer.sln` | `MKPlayer.sln` |
| `src/NEXUSPlayer/NEXUSPlayer.csproj` | `src/MKPlayer/MKPlayer.csproj` |
| `tests/NEXUSPlayer.Tests/NEXUSPlayer.Tests.csproj` | `tests/MKPlayer.Tests/MKPlayer.Tests.csproj` |
| `installer/NEXUSPlayer.iss` | `installer/MKPlayer.iss` |
| `assets/NEXUSPlayer.ico` (giữ lại) | `assets/MKPlayer.ico` + `assets/MKPlayer.png` (mới) |
| `NEXUSPlayer.exe` | `MKPlayer.exe` |
| `NEXUSPlayer-2.0-Setup.exe` | `MKPlayer-Setup.exe` |

- Namespace `NEXUSPlayer` → `MKPlayer` trong mọi tệp `.cs` và `.xaml` (`x:Class`, `clr-namespace`), cùng `InternalsVisibleTo("MKPlayer.Tests")` và `app.manifest`.
- Ứng dụng không dùng reflection theo tên kiểu, không serialize tên kiểu, và không dùng resource theo namespace. JSON trong SQLite chỉ lưu tên thuộc tính, nên dữ liệu cũ vẫn đọc được.
- libmpv vẫn là `libmpv-2.dll`, nạp bằng P/Invoke, không bị ảnh hưởng.

## Thông tin assembly

`AssemblyName=MKPlayer`, `Product=MK Player`, `AssemblyTitle=MK Player`, `Company/Authors=Minh Khôi`, `Copyright=© 2026 Minh Khôi`, `Description=MK Player — Your Cinema. Your Way.`, `Version=2.1.0`.

Đã kiểm tra trên EXE thật: `MK Player 2.1.0 · Minh Khôi`.

## Thương hiệu trên giao diện

- **Logo:** monogram "MK" trắng trên nền chuyển sắc xanh → tím, có tam giác "play" bên dưới. Tạo bằng `scripts/make-icon.py`, gồm các cỡ 16/20/24/32/40/48/64/96/128/256 px; ở cỡ ≤24 px bỏ tam giác để chữ dễ đọc.
- Logo xuất hiện ở biểu tượng EXE, cửa sổ, taskbar, bộ cài, thanh điều hướng và trang Giới thiệu.
- Trang chủ có dòng "MK PLAYER · Your Cinema. Your Way.".
- Trang Giới thiệu ghi tác giả, tagline và ghi chú về tên cũ.
- Màu giao diện vẫn do Theme Engine của người dùng quyết định. Màu logo không áp lên chủ đề.
- Các chỗ hiển thị "NEXUS" đã đổi: tiêu đề cửa sổ, tooltip, thông báo, tên ảnh chụp mặc định, chữ trong thư viện.
- Tài liệu cũ (`UPGRADE_WAVE_0x.md`, `RELEASE_AUDIT.md`, các mục cũ trong `TEST_RESULTS.md` và `CHANGELOG.md`) được giữ nguyên làm lịch sử.

## Tích hợp Windows

- Định danh mới:
  - `AppId=MKPlayer`
  - `RegisteredApplications\MK Player` → `Software\MKPlayer\Capabilities`
  - ProgId `MKPlayer.Video`
  - `Applications\MKPlayer.exe` (FriendlyAppName, SupportedTypes)
  - `OpenWithProgids` cho .mkv .mp4 .avi .mov .webm .m4v .mpeg .mpg
- Chuyển từ NEXUS:
  - Nếu có `NEXUSPlayer_is1`, bộ cài chạy bộ gỡ cũ ở chế độ im lặng.
  - Xóa lối tắt NEXUS, `RegisteredApplications\NEXUS Player`, `Software\NEXUSPlayer` và các giá trị `OpenWithProgids\NEXUSPlayer.Video`.
- Tương thích: ProgId `NEXUSPlayer.Video` được giữ nhưng trỏ sang `MKPlayer.exe`, để lựa chọn mặc định trước đây vẫn hoạt động.
- Không sửa `UserChoice` và không tự đặt ứng dụng mặc định.
- Gỡ MK Player sẽ xóa cả hai ProgId và giữ dữ liệu.

## Chuyển dữ liệu (`AppPaths.cs`, `DataMigration`, `History.Migration.cs`)

Chạy trong `App.OnStartup`, trước khi mở cơ sở dữ liệu. Không chạy khi có `MK_DATA_DIR` hoặc `NEXUS_DATA_DIR`.

1. Tìm `%LOCALAPPDATA%\NEXUSPlayer\history.db` và `settings.json`.
2. Sao lưu sang `%LOCALAPPDATA%\MKPlayer\migration-backup\<thời điểm>\`.
3. Đếm số dòng của từng bảng trên bản sao lưu bằng kết nối chỉ đọc.
4. Chép vào thư mục tạm `.migrating-*`, mở bằng `History` (nâng schema nếu cần) và chạy `PRAGMA integrity_check`.
5. So số dòng từng bảng cũ với bản đã nâng cấp; chỉ cần lệch một bảng là hủy.
6. Đưa tệp từ thư mục tạm vào `%LOCALAPPDATA%\MKPlayer` và ghi `migration-from-nexus.json`.
7. Đã có `history.db` hoặc tệp đánh dấu thì bỏ qua, nên không bao giờ chuyển lặp lại.
8. Nếu lỗi: xóa thư mục tạm, tiếp tục dùng thư mục NEXUSPlayer cũ trong phiên này, và hiện thông báo.

**Thư mục NEXUSPlayer cũ không bao giờ bị ghi hay xóa.**

### Kết quả trên máy này (12/11/2026, 23:34)

- Đã chuyển: `profile_progress` 5 · `profile_events` 22 · `episode_metadata` 9 · `catalog` 4 · `profiles` 1 · `user_settings` 1 · `media_progress` 1 · `progress` 1 · `bookmarks` 0 · `skip_markers` 0 · `playback_history` 0.
- Hash SHA-256 của `NEXUSPlayer\history.db` trước và sau khi chuyển giống hệt nhau.
- Trang chủ MK Player hiện đủ 5 video và 3 video đang xem dở. Ảnh: `docs/screenshots/mk-home.png`.

## Tương thích

- Biến `NEXUS_DATA_DIR` vẫn được nhận, sau `MK_DATA_DIR`.
- Biến test đổi thành `MK_TEST_MEDIA` và `MK_USER_TEST_MEDIA`.
- Không đổi lược đồ SQLite (vẫn v5).

## Build và kiểm thử

- `dotnet build MKPlayer.sln -c Release -p:RunAnalyzers=true`: 0 lỗi, 0 cảnh báo.
- `dotnet test` (có libmpv và media thật): **110 đạt · 0 lỗi · 1 bỏ qua** (cần `MK_USER_TEST_MEDIA`). Có thêm 3 test migrate trong `RebrandTests.cs`:
  - Chuyển một lần, có sao lưu, đúng số dòng, không lặp lại.
  - DB hỏng thì không để lại dữ liệu dở.
  - Không có dữ liệu cũ thì không làm gì.
- Bản portable: `dist/portable/MKPlayer.exe`. Bản NEXUS 2.0 cũ được giữ ở `dist/portable-nexus-2.0/` để làm nguồn kiểm thử nâng cấp.
- Bộ cài: `dist/installer/MKPlayer-Setup.exe` (Inno Setup, biên dịch thành công).
- `scripts/verify-installer.ps1`: **Đạt**. Các bước đã kiểm tra:
  - Cài NEXUS 2.0 → mở → nâng cấp MK Player → bản NEXUS cũ bị gỡ.
  - SQLite giữ nguyên hash.
  - Open With / Default Apps dùng `MKPlayer.Video`; ProgId cũ chạy `MKPlayer.exe`.
  - Tiêu đề cửa sổ là "MK Player".
  - Gỡ cài sạch registry và giữ dữ liệu.

## Giới hạn còn lại

- Chưa xem trực tiếp MK Player trong danh sách **Cài đặt → Ứng dụng mặc định** của Windows. Đã kiểm tra registry, chưa kiểm tra giao diện của Windows.
- Bộ cài chưa ký số.
- Thư mục `%LOCALAPPDATA%\NEXUSPlayer` và `assets/NEXUSPlayer.ico` được giữ có chủ đích. Người dùng tự xóa khi muốn.
- Thư mục dự án vẫn tên `Khanh Dang` và không có Git, nên không có lịch sử commit cho thay đổi này. Bản sao trước 2.1 nằm ở `backup/pre-2.1-*`.
