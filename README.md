# MK Player

**Your Cinema. Your Way.** — Trình phát video ngoại tuyến cho Windows x64, giao diện tiếng Việt. Tác giả: **Minh Khôi**.

MK Player trước đây có tên **NEXUS Player**. Ở lần mở đầu tiên, dữ liệu cũ tự được chuyển sang thư mục mới. Chi tiết trong [REBRANDING_NEXUS_TO_MK.md](docs/REBRANDING_NEXUS_TO_MK.md).

## Tính năng chính

- **Trang chủ:** tiếp tục xem, xem gần đây, phim bộ đang xem, thư mục đã lưu.
- **Thư viện:** lưu thư mục, quét thông minh, tự nhận diện phim lẻ / phim bộ / mùa, sửa phân loại.
- **Trình phát:**
  - Phát MKV, MP4, MOV, AVI, WebM, M4V, MPEG/MPG qua libmpv.
  - Lưu và tiếp tục tiến độ, tự phát tập tiếp.
  - Tua nhanh 5 giây / 10 giây / 30 giây / 1 phút / 10 phút.
  - Luôn trên cùng, chế độ tập trung, cửa sổ nhỏ, toàn màn hình.
  - Nền ambient lấy màu từ chính video.
  - Chế độ âm thanh: Mặc định, Hành động, Âm nhạc, Lời thoại, Ban đêm.
- **Cài đặt:** 10 chủ đề có sẵn cùng RGB/HEX/HSV tùy chỉnh, chuyển sắc, neon, hoạt ảnh RGB.

## Phím tắt

| Phím | Chức năng |
|---|---|
| Space | Phát / tạm dừng |
| ← → · Shift · Alt · Ctrl+Alt · Ctrl+Shift+Alt | Tua 5 giây · 10 giây · 30 giây · 1 phút · 10 phút |
| N / P | Tập tiếp / tập trước |
| F11, F, nhấp đúp | Toàn màn hình (Esc để thoát) |
| Ctrl+T · Ctrl+F · Ctrl+I · Ctrl+L | Luôn trên cùng · Tập trung · Cửa sổ nhỏ · Danh sách tập |
| Ctrl+O · Ctrl+Shift+O · Ctrl+S | Mở video · Chọn thư mục · Chụp khung hình |
| Ctrl+1/2/3/, · F1 | Chuyển trang · Trợ giúp |

## Dữ liệu

- Lịch sử, tiến độ và cài đặt nằm trong `%LOCALAPPDATA%\MKPlayer\history.db`.
- Đặt biến `MK_DATA_DIR` để dùng một thư mục khác (ví dụ khi thử nghiệm).
- Thư mục cũ `%LOCALAPPDATA%\NEXUSPlayer` không bị sửa hay xóa.

## Tài liệu

- [Build](docs/BUILD.md) · [Cài đặt](docs/INSTALLATION.md) · [Kiến trúc](docs/ARCHITECTURE.md) · [Kết quả kiểm thử](docs/TEST_RESULTS.md) · [Giới hạn](docs/KNOWN_ISSUES.md)
- [Giao diện 2.1](docs/UI_UX_OVERHAUL_RESULTS.md) · [Thư viện thông minh](docs/SMART_LIBRARY_DESIGN.md) · [Theme engine](docs/THEME_ENGINE.md)
