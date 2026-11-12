# Theme Engine

## Cách hoạt động

- `ThemeEngine.Apply` ghi lại toàn bộ brush trong `Application.Resources` lúc chạy. Mọi thành phần giao diện đều tham chiếu màu bằng `DynamicResource`, nên đổi chủ đề không cần khởi động lại.
- Các brush được ghi: `WindowBrush`, `PanelBrush`, `SurfaceBrush`, `NavBrush`, `ButtonBrush`, `StrokeBrush`, `TextBrush`, `MutedBrush`, `AccentBrush`, `Accent2Brush`, `OnAccentBrush`, `HighlightBrush`, `SelectionBrush`, `AccentGradientBrush`, `BarBrush`, `HomeBrush`, cùng ba hiệu ứng `AccentGlow`, `HoverGlow`, `BorderGlow`.
- Áp dụng cho: nút, điều hướng, timeline, checkbox, công tắc, ComboBox, menu/popover, hộp thoại, thanh cuộn, tooltip, thẻ thư viện và các control trong Cài đặt.

## Chủ đề có sẵn

Tối mặc định, Sáng, Xanh nửa đêm, Tím trầm, Ngọc lục bảo, Đỏ thẫm, Neon xanh, Neon tím, Cyberpunk Neon, Chuyển sắc pha trộn, cùng **RGB tùy chỉnh**.

## Tùy chỉnh

Trong Cài đặt → Giao diện:

- **Chỉnh từng màu:** màu nhấn, màu nhấn phụ, nền chính, nền phụ, chữ, viền, nổi bật, màu phát sáng. Mỗi màu chỉnh được bằng thanh trượt H/S/V, thanh trượt R/G/B, hoặc nhập mã HEX.
- **Chuyển sắc:** chỉnh hướng (độ) và cường độ.
- **Neon:** bật/tắt, độ phát sáng, phát sáng khi rê chuột, phát sáng viền.
- **Hoạt ảnh RGB:**
  - Màu nhấn đổi chậm theo vòng màu, tối đa khoảng 12°/giây, cập nhật mỗi 250 ms, không nhấp nháy.
  - Tự tắt khi bật Giảm chuyển động hoặc Tiết kiệm pin.
- **Lưu và khôi phục:** "Lưu chủ đề…" lưu bộ màu hiện tại với tên riêng (`SavedThemes`). "Khôi phục giao diện mặc định" không đụng tới lịch sử xem.

## Bảo vệ độ tương phản

`ThemeEngine.ReadableText` chỉ giữ màu chữ người dùng chọn khi độ tương phản đạt từ 4,5:1 (WCAG AA) trở lên. Nếu không đạt, engine tự đổi sang chữ trắng hoặc chữ tối. Màu chữ trên nút màu nhấn (`OnAccent`) cũng tự chọn trắng hoặc đen.

Test `EveryThemeKeepsReadableText` kiểm tra cả 10 preset, và một trường hợp người dùng cố tình chọn màu chữ trùng màu nền.
