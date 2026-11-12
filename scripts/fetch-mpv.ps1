$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$build = Join-Path $root 'build'
$native = Join-Path $build 'native'
New-Item -ItemType Directory -Force $build,$native | Out-Null
$name = 'libmpv-v0.42.0-dev-gbcde6b93c-42858938464-x86_64-w64-mingw32-lgpl.zip'
$url = "https://github.com/mpv-player/mpv/releases/download/git-release/$name"
$sha = '78a7cb2dd5c9b0aae6c5ac7c42f6e4c6443caeb1920bb37c27095bfd0efcbf42'
$archive = Join-Path $build $name
if (!(Test-Path $archive) -or (Get-FileHash $archive).Hash -ne $sha) {
    $download = "$archive.download"
    & curl.exe --fail --location --retry 2 --output $download $url
    if ($LASTEXITCODE -or (Get-FileHash $download).Hash -ne $sha) { throw 'libmpv download or SHA-256 verification failed.' }
    Move-Item -LiteralPath $download -Destination $archive -Force
}
Expand-Archive $archive $native -Force
if (!(Get-ChildItem $native -Filter libmpv-2.dll -Recurse)) { throw 'libmpv-2.dll missing from archive.' }
@{name=$name; browser_download_url=$url; digest="sha256:$sha"; commit='bcde6b93c'; workflow='42858938464'} |
    ConvertTo-Json | Set-Content (Join-Path $build 'native-mpv.json') -Encoding utf8
