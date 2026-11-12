# Giấy phép bên thứ ba

- libmpv dùng bản Windows x64 LGPL do dự án mpv phát hành từ commit `bcde6b93c`. Script tải ghi lại tên, URL và SHA-256. Xem [mã nguồn mpv](https://github.com/mpv-player/mpv/tree/bcde6b93c) và [bản phát hành upstream](https://github.com/mpv-player/mpv/releases/tag/git-release).
- Trước khi phân phối lại gói nhị phân, kiểm tra thông báo trong archive, tập hợp mã nguồn tương ứng chính xác của libmpv và các thư viện được liên kết, cung cấp thông báo giấy phép và thực hiện các nghĩa vụ LGPL tương ứng. Giữ libmpv ở dạng DLL riêng để có thể thay thế.
- .NET và WPF do Microsoft phát hành theo MIT. Giữ các tệp thông báo từ bản self-contained. SQLite chạy qua thư viện hệ thống Windows. FFmpeg dùng để tạo dữ liệu kiểm thử trên máy phát triển.
- xUnit và trình chạy kiểm thử chỉ dùng trong quá trình phát triển. Inno Setup là công cụ đóng gói, xem [giấy phép Inno Setup](https://jrsoftware.org/files/is/license.txt).

## Trạng thái 2.0 Beta 1

Thư mục phát hành thử có DLL tách riêng, thông báo LGPL và metadata archive nguồn tải. Xác minh SHA-256 archive là 78a7cb2dd5c9b0aae6c5ac7c42f6e4c6443caeb1920bb37c27095bfd0efcbf42. Cần hoàn thiện hồ sơ mã nguồn tương ứng và các phụ thuộc trước khi phân phối công khai.
