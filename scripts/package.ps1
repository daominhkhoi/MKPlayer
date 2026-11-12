param([string]$Compiler = 'ISCC.exe', [string]$NuGetConfig)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'publish.ps1') -NuGetConfig $NuGetConfig
& $Compiler (Join-Path $PSScriptRoot '../installer/MKPlayer.iss')
if ($LASTEXITCODE) { throw "Inno Setup exited with $LASTEXITCODE" }

