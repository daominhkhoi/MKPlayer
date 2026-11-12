param([string]$Output = (Join-Path $PSScriptRoot '../build/test-media'))
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Output | Out-Null
& ffmpeg -hide_banner -loglevel error -y -f lavfi -i 'testsrc2=size=96x54:rate=2' -t 10800 -an -c:v libx264 -preset ultrafast -pix_fmt yuv420p -g 20 (Join-Path $Output 'Phim dài 3 giờ.mp4')
if ($LASTEXITCODE) { throw "FFmpeg exited with $LASTEXITCODE" }
& ffmpeg -hide_banner -loglevel error -y -f lavfi -i 'testsrc2=size=160x90:rate=12' -f lavfi -i 'sine=frequency=440' -f lavfi -i 'sine=frequency=550' -map 0:v -map 1:a -map 2:a -t 30 -c:v libx264 -preset ultrafast -c:a aac (Join-Path $Output 'アニメ - Tập 02.mkv')
if ($LASTEXITCODE) { throw "FFmpeg exited with $LASTEXITCODE" }
Copy-Item (Join-Path $Output 'アニメ - Tập 02.mkv') (Join-Path $Output 'アニメ - Tập 03.mkv') -Force
"1`r`n00:00:01,000 --> 00:00:12,000`r`nPhụ đề tiếng Việt`r`n" | Set-Content -Encoding utf8 (Join-Path $Output 'アニメ - Tập 02.srt')
$inputMkv = Join-Path $Output 'アニメ - Tập 02.mkv'
$srt = Join-Path $Output 'アニメ - Tập 02.srt'
& ffmpeg -hide_banner -loglevel error -y -i $inputMkv -i $srt -map 0 -map 1 -metadata:s:a:0 language=eng -metadata:s:a:1 language=jpn -metadata:s:s:0 language=vie -c copy (Join-Path $Output 'Phụ đề nhúng.mkv')
if ($LASTEXITCODE) { throw "FFmpeg exited with $LASTEXITCODE" }
"MK Player invalid media fixture" | Set-Content -Encoding ascii (Join-Path $Output 'Tệp hỏng.mp4')

$chapterMetadata = @"
;FFMETADATA1
[CHAPTER]
TIMEBASE=1/1000
START=0
END=10000
title=Mở đầu
[CHAPTER]
TIMEBASE=1/1000
START=10000
END=30000
title=Phần hai
"@
$metadataPath = Join-Path $Output 'chapters.ffmeta'
$chapterMetadata | Set-Content -LiteralPath $metadataPath -Encoding utf8NoBOM
& ffmpeg -hide_banner -loglevel error -y -i $inputMkv -i $metadataPath -map 0 -map_metadata 1 -map_chapters 1 -c copy (Join-Path $Output 'Hai chương.mkv')
if ($LASTEXITCODE) { throw "FFmpeg exited with $LASTEXITCODE" }
