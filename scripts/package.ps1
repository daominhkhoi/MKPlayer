param([string]$Compiler = 'ISCC.exe', [string]$NuGetConfig)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'publish.ps1') -NuGetConfig $NuGetConfig
& $Compiler (Join-Path $PSScriptRoot '../installer/MKPlayer.iss')
if ($LASTEXITCODE) { throw "Inno Setup exited with $LASTEXITCODE" }

# update.json is read by the in-app updater from releases/latest/download/update.json: upload it next to the installer.
$root = Split-Path $PSScriptRoot
$setup = Get-Item (Join-Path $root 'dist/installer/MKPlayer-Setup.exe')
$version = ([xml](Get-Content -Raw (Join-Path $root 'src/MKPlayer/MKPlayer.csproj'))).Project.PropertyGroup |
    ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
$repo = 'https://github.com/daominhkhoi/MKPlayer'
$manifest = [ordered]@{
    version = $version
    url     = "$repo/releases/download/v$version/MKPlayer-Setup.exe"
    size    = $setup.Length
    sha256  = (Get-FileHash $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    notes   = "$repo/releases/tag/v$version"
} | ConvertTo-Json
[IO.File]::WriteAllText((Join-Path $root 'dist/installer/update.json'), $manifest)

