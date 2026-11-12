param(
    # Legacy NEXUS Player installer (upgrade source). Pass -Previous '' to test a clean MK Player install only.
    [string]$Previous = "$PSScriptRoot/../dist/installer/NEXUSPlayer-2.0-Setup.exe",
    [string]$Upgrade = "$PSScriptRoot/../dist/installer/MKPlayer-Setup.exe",
    [Parameter(Mandatory)][string]$Media
)
# QA: installs legacy NEXUS Player, upgrades to MK Player, checks Windows integration and data, then uninstalls.
# Writes to HKCU of the current account and restores it on exit. Run on a QA account/VM when possible.
$ErrorActionPreference = 'Stop'
$registrations = 'HKCU:\Software\RegisteredApplications'
foreach ($name in 'MK Player', 'NEXUS Player') {
    if (Get-ItemProperty $registrations -Name $name -ErrorAction SilentlyContinue) {
        throw "Đã có $name đăng ký cho tài khoản này. Dùng tài khoản hoặc máy ảo QA riêng."
    }
}
$root = (New-Item -ItemType Directory (Join-Path ([IO.Path]::GetTempPath()) ('mkplayer-installer-' + [guid]::NewGuid().ToString('N').Substring(0,8)))).FullName
$legacyDir = Join-Path $root 'nexus-program'
$appDir = Join-Path $root 'program'
$dataDir = Join-Path $root 'profile'
$legacyExe = Join-Path $legacyDir 'NEXUSPlayer.exe'
$exe = Join-Path $appDir 'MKPlayer.exe'
$uninstall = Join-Path $appDir 'unins000.exe'
$legacyUninstall = Join-Path $legacyDir 'unins000.exe'
$priorNexus = $env:NEXUS_DATA_DIR; $priorMk = $env:MK_DATA_DIR
# Both builds honour NEXUS_DATA_DIR, so old and new app share one isolated QA profile.
$env:NEXUS_DATA_DIR = $dataDir; $env:MK_DATA_DIR = $null
function Run([string]$Path, [string]$Arguments) {
    $process = Start-Process -WindowStyle Hidden -FilePath $Path -ArgumentList $Arguments -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Tiến trình lỗi ($($process.ExitCode)): $Path" }
}
function Play([string]$Player) {
    $process = Start-Process -WindowStyle Normal -FilePath $Player -ArgumentList ('"' + (Resolve-Path $Media).Path + '"') -PassThru
    try {
        if (!$process.WaitForInputIdle(15000)) { throw 'Không thấy cửa sổ phát.' }
        Start-Sleep -Seconds 4
        if ($process.MainWindowTitle -notmatch 'Player') { throw "Tiêu đề cửa sổ lạ: $($process.MainWindowTitle)" }
        $title = $process.MainWindowTitle
        if ($process.HasExited -or !$process.CloseMainWindow() -or !$process.WaitForExit(10000)) { throw 'Không thể đóng trình phát bình thường.' }
        if ($process.ExitCode -ne 0) { throw 'Trình phát thoát với lỗi.' }
        $title
    } finally { if (!$process.HasExited) { $process.Kill() } }
}
$report = [ordered]@{}
try {
    $db = Join-Path $dataDir 'history.db'
    if ($Previous) {
        Run (Resolve-Path $Previous).Path ('/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR="' + $legacyDir + '"')
        $report.LegacyTitle = Play $legacyExe
        if (!(Test-Path $db)) { throw 'NEXUS Player chưa tạo cơ sở dữ liệu.' }
        $report.LegacyDbHash = (Get-FileHash $db).Hash
    }
    Run (Resolve-Path $Upgrade).Path ('/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR="' + $appDir + '"')
    if ($Previous) {
        if (Test-Path $legacyExe) { throw 'Bộ cài MK Player chưa gỡ NEXUS Player cũ.' }
        if (Test-Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\NEXUSPlayer_is1') { throw 'Còn mục gỡ cài đặt NEXUS Player.' }
        if ((Get-FileHash $db).Hash -ne $report.LegacyDbHash) { throw 'Bộ cài đã thay đổi cơ sở dữ liệu.' }
    }
    $version = (Get-Item $exe).VersionInfo
    if ($version.ProductName -ne 'MK Player' -or $version.FileMajorPart -ne 2 -or $version.FileMinorPart -lt 1) { throw "Sai thông tin EXE: $($version.ProductName) $($version.FileVersion)" }
    $report.ExeProduct = "$($version.ProductName) $($version.ProductVersion) · $($version.CompanyName)"
    $expected = '"' + $exe + '" "%1"'
    foreach ($progId in 'MKPlayer.Video', 'NEXUSPlayer.Video') {
        $command = (Get-Item "HKCU:\Software\Classes\$progId\shell\open\command").GetValue('')
        if ($command -ne $expected) { throw "Lệnh mở tệp của $progId sai: $command" }
    }
    if ((Get-ItemProperty $registrations -Name 'MK Player').'MK Player' -ne 'Software\MKPlayer\Capabilities') { throw 'Thiếu đăng ký Default Apps.' }
    if (Get-ItemProperty $registrations -Name 'NEXUS Player' -ErrorAction SilentlyContinue) { throw 'Còn đăng ký Default Apps của NEXUS Player.' }
    foreach ($ext in '.mp4','.mkv','.avi','.mov','.webm','.m4v','.mpeg','.mpg') {
        $props = (Get-Item "HKCU:\Software\Classes\$ext\OpenWithProgids").Property
        if ('MKPlayer.Video' -notin $props) { throw "Thiếu Open With cho $ext" }
        if ('NEXUSPlayer.Video' -in $props) { throw "Còn Open With NEXUS cho $ext" }
    }
    $report.MkTitle = Play $exe
    $after = (Get-FileHash $db).Hash
    Run $uninstall '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART'
    if ((Get-FileHash $db).Hash -ne $after -or (Test-Path $exe) -or
        (Get-ItemProperty $registrations -Name 'MK Player' -ErrorAction SilentlyContinue) -or
        (Test-Path 'HKCU:\Software\Classes\MKPlayer.Video') -or (Test-Path 'HKCU:\Software\Classes\NEXUSPlayer.Video')) { throw 'Kết quả gỡ cài đặt không hợp lệ.' }
    $report.Result = 'Đạt: NEXUS → MK Player, gỡ bản cũ, giữ SQLite, Open With/Default Apps theo định danh mới, ProgId cũ chuyển sang MKPlayer.exe, gỡ cài sạch.'
    $report.Profile = $root
    [pscustomobject]$report | Format-List
} finally {
    if (Test-Path $uninstall) { Run $uninstall '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' }
    if (Test-Path $legacyUninstall) { Run $legacyUninstall '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' }
    $env:NEXUS_DATA_DIR = $priorNexus; $env:MK_DATA_DIR = $priorMk
}
