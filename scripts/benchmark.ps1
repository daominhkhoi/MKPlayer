param([string]$Player = "$PSScriptRoot/../dist/portable/MKPlayer.exe", [string]$Media, [switch]$Thumbnail)
$ErrorActionPreference = 'Stop'
if ($Thumbnail) {
    if (!$Media) { throw 'Cần -Media để đo thumbnail.' }
    $inputPath = (Resolve-Path $Media).Path
    foreach ($time in 2, 4, 6, 8, 10) {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        & ffmpeg -nostdin -v error -threads 1 -ss $time -protocol_whitelist file,pipe -i $inputPath -map '0:V:0' -frames:v 1 -vf 'scale=192:108:force_original_aspect_ratio=decrease,pad=192:108:(ow-iw)/2:(oh-ih)/2' -threads 1 -f image2pipe -c:v png 'pipe:1' > $null
        if ($LASTEXITCODE) { throw "FFmpeg lỗi ($LASTEXITCODE)." }
        [pscustomobject]@{ Scenario = 'Thumbnail'; Seconds = $time; ElapsedMs = $clock.ElapsedMilliseconds }
    }
    return
}
$prior = $env:MK_DATA_DIR
$env:MK_DATA_DIR = [IO.Directory]::CreateTempSubdirectory('mkplayer-bench-').FullName
$app = $null
try {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $options = @{FilePath = (Resolve-Path $Player).Path; PassThru = $true; WindowStyle = 'Normal'}
    if ($Media) { $options.ArgumentList = '"' + (Resolve-Path $Media).Path + '"' }
    $app = Start-Process @options
    if (!$app.WaitForInputIdle(15000)) { throw 'Không thấy vòng thông điệp WPF.' }
    $startup = $clock.ElapsedMilliseconds
    Start-Sleep -Seconds 3
    $app.Refresh()
    $cpu = $app.TotalProcessorTime.TotalSeconds
    $clock.Restart()
    Start-Sleep -Seconds 4
    $app.Refresh()
    [pscustomobject]@{
        Scenario = if ($Media) { 'Playback' } else { 'Idle' }
        InputIdleMs = $startup
        WorkingSetMiB = [math]::Round($app.WorkingSet64 / 1MB, 1)
        PrivateMiB = [math]::Round($app.PrivateMemorySize64 / 1MB, 1)
        MachineCpuPercent = [math]::Round(100 * ($app.TotalProcessorTime.TotalSeconds - $cpu) / $clock.Elapsed.TotalSeconds / [Environment]::ProcessorCount, 2)
    }
} finally {
    if ($app -and !$app.HasExited) {
        [void]$app.CloseMainWindow()
        if (!$app.WaitForExit(5000)) { $app.Kill() }
    }
    $env:MK_DATA_DIR = $prior
}
