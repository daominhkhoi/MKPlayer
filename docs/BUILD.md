# Build và đóng gói

Cần Windows 11 x64 hoặc Windows 10 x64 tương thích với .NET 10, .NET 10 SDK, FFmpeg để sinh dữ liệu thử và Inno Setup 7 để đóng gói. Chạy từ thư mục gốc bằng PowerShell.

```powershell
dotnet restore
dotnet build --no-restore
pwsh -File scripts/fetch-mpv.ps1
pwsh -File scripts/generate-test-media.ps1
$env:MK_TEST_MEDIA = (Resolve-Path build/test-media).Path
dotnet test --no-restore
pwsh -File scripts/publish.ps1
pwsh -File scripts/package.ps1 -Compiler 'C:\duong-dan\ISCC.exe'
```

Bản portable tự chứa tại `dist/portable`. Giữ EXE và các DLL cùng thư mục. Nếu báo lỗi libmpv, kiểm tra `libmpv-2.dll`, kiến trúc x64 và nguồn tải đã ghim trong script. Gói cài đặt 2.0 xuất ra `dist/installer/MKPlayer-Setup.exe`. Lịch sử và tùy chọn ở AppData người dùng, được giữ lại khi gỡ cài đặt.

Khi thử từ cache NuGet đã có đủ gói, dùng một cấu hình NuGet riêng trỏ đến thư mục cache và chạy `dotnet restore --configfile <file>`. Truyền cùng tệp cho `scripts/publish.ps1 -NuGetConfig <file>` nếu cần khôi phục runtime ngoại tuyến. Thực hiện kiểm toán NuGet khi kết nối được. Đặt biến `MK_DATA_DIR` thành đường dẫn thư mục thử nếu cần tách lịch sử QA khỏi lịch sử cá nhân.


## Lệnh xác minh 2.0 Beta 1

```powershell
dotnet restore --configfile build/NuGet.local.config
dotnet build -c Debug --no-restore -m:1
dotnet build -c Release --no-restore -m:1 -p:RunAnalyzers=true
$env:MK_TEST_MEDIA = (Resolve-Path build/test-media).Path
dotnet test -c Release --no-build --no-restore -m:1 --logger 'console;verbosity=detailed'
& scripts/package.ps1 -Compiler (Resolve-Path build/inno/ISCC.exe).Path -NuGetConfig build/NuGet.local.config
& scripts/benchmark.ps1
& scripts/benchmark.ps1 -Media 'build/test-media/Phụ đề nhúng.mkv'
& scripts/verify-installer.ps1 -Media 'build/test-media/Phụ đề nhúng.mkv'
```

Cấu hình NuGet trong build là tùy chọn dành cho máy QA offline. Khi dùng nguồn NuGet bình thường, bỏ đối số cấu hình. Đặt `MK_USER_TEST_MEDIA` thành tệp MKV đã được phép dùng để bật phép thử mẫu riêng.

Đo thumbnail bằng `& scripts/benchmark.ps1 -Thumbnail -Media 'build/test-media/Phụ đề nhúng.mkv'`. Khi chỉ sửa script Inno sau khi publish, chạy `& (Resolve-Path build/inno/ISCC.exe).Path installer/MKPlayer.iss`.

## Lệnh xác minh MK Player 2.1

Dùng Windows PowerShell 5.1 hoặc pwsh 7. Các script đã được lưu dạng UTF-8 có BOM.

```powershell
dotnet build MKPlayer.sln -c Release -p:RunAnalyzers=true
$env:MK_TEST_MEDIA = (Resolve-Path build/test-media).Path
dotnet test tests/MKPlayer.Tests -c Release --no-build
& scripts/package.ps1 -Compiler (Resolve-Path build/inno/ISCC.exe).Path -NuGetConfig build/NuGet.local.config
& scripts/verify-installer.ps1 -Media 'build/test-media/Phụ đề nhúng.mkv'
python scripts/make-icon.py   # tạo lại assets/MKPlayer.ico và assets/MKPlayer.png
```

- Kết quả: bản portable ở `dist/portable/MKPlayer.exe`, bộ cài ở `dist/installer/MKPlayer-Setup.exe`.
- `verify-installer.ps1` cài NEXUS 2.0, nâng cấp lên MK Player, kiểm tra registry và dữ liệu, rồi gỡ cài. Script này ghi tạm vào HKCU, nên chạy trên tài khoản QA.
