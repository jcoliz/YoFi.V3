<#
.SYNOPSIS
Removes locally copied site-specific configuration and assets from the Nuxt frontend site layer.

.DESCRIPTION
This script removes all files from FrontEnd.Nuxt\layers\site except for the
.gitkeep placeholder, effectively undoing any changes made by Copy-BrandAssets.ps1.
Because site-specific assets are git-ignored, `git checkout` cannot remove them; instead
this script deletes them directly.

.EXAMPLE
.\Restore-BrandAssets.ps1
Removes all locally copied site-specific assets, leaving only the .gitkeep placeholder.

.NOTES
Local brand assets are git-ignored and not committed to source control. This script
is the counterpart to Copy-BrandAssets.ps1.
#>

[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

try {
    $repoRoot = Split-Path $PSScriptRoot -Parent
    $brandLayer = Join-Path $repoRoot "FrontEnd.Nuxt\layers\site"

    Write-Host "Removing local brand assets..." -ForegroundColor Cyan

    Get-ChildItem -Path $brandLayer -Recurse |
        Where-Object { $_.Name -ne ".gitkeep" } |
        Remove-Item -Recurse -Force

    Write-Host "OK Brand assets removed successfully" -ForegroundColor Green
}
catch {
    Write-Error "Failed to remove brand assets: $_"
    Write-Error $_.ScriptStackTrace
    exit 1
}
