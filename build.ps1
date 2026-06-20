# Builds the portable, self-contained single-file executable into .\dist
# Usage:  pwsh -File build.ps1
$ErrorActionPreference = "Stop"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = 1

$root = $PSScriptRoot
$dist = Join-Path $root "dist"

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }

dotnet publish (Join-Path $root "KeyboardProfileManager.csproj") -c Release -o $dist

Write-Host ""
Write-Host "Published to: $dist" -ForegroundColor Green
Get-ChildItem $dist | Select-Object Name, @{N='SizeMB';E={[math]::Round($_.Length/1MB,1)}}
