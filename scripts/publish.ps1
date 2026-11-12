param([switch]$AllowMissingNative, [string]$NuGetConfig)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$project = Join-Path $root 'src/MKPlayer/MKPlayer.csproj'
$out = Join-Path $root 'dist/portable'
$dll = Get-ChildItem (Join-Path $root 'build/native') -Filter libmpv-2.dll -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
if (!$dll -and !$AllowMissingNative) { throw 'Run scripts/fetch-mpv.ps1 before publishing.' }
if (!$dll) { $out = Join-Path $root 'build/publish-smoke' }
$restore = @()
if ($NuGetConfig) { $restore += "-p:RestoreConfigFile=$((Resolve-Path $NuGetConfig).Path)" }
& dotnet publish $project -c Release -r win-x64 --self-contained -o $out @restore
if ($LASTEXITCODE) { throw "Publish exited with $LASTEXITCODE" }
Copy-Item (Join-Path $root 'LICENSES.md') $out
if ($dll) {
    $license = Join-Path $out 'licenses/mpv'
    New-Item -ItemType Directory -Force $license | Out-Null
    Copy-Item (Join-Path $root 'build/native-mpv.json') $license
    Get-ChildItem (Join-Path $root 'build/native') -Recurse -File | Where-Object Name -Match 'license|copying|notice' | Copy-Item -Destination $license
}

