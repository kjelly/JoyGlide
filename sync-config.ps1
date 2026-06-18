# Sync the repo's config.json to JoyGlide's runtime config location.
# Destination: %APPDATA%\JoyGlide\config.json
# Behavior: always overwrite. This will replace the live config currently
# in use by JoyGlide — make sure the repo config is what you want.

[CmdletBinding()]
param(
    [string]$Source,
    [string]$AppDataRoot = [Environment]::GetFolderPath('ApplicationData'),
    [switch]$Quiet
)

if (-not $Source) {
    $scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
    $Source = Join-Path $scriptRoot 'config.json'
}

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Source)) {
    throw "Source config not found: $Source"
}

$destDir = Join-Path $AppDataRoot 'JoyGlide'
$destPath = Join-Path $destDir 'config.json'

New-Item -ItemType Directory -Path $destDir -Force | Out-Null

Copy-Item -LiteralPath $Source -Destination $destPath -Force

if (-not $Quiet) {
    $utc = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
    Write-Host "[$utc] Copied $Source -> $destPath"
}
