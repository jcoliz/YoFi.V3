<#
.SYNOPSIS
Copies site-specific configuration and assets into the Nuxt frontend site layer.

.DESCRIPTION
This script copies site-specific assets from a source directory into FrontEnd.Nuxt\layers\site,
replacing any existing files. By default, assets are sourced from .azure\site-config-template\frontend
relative to the repository root. An optional -From parameter accepts any relative or absolute path
to override the source location.

.PARAMETER From
Optional path to the source site-specific assets directory. Accepts relative or absolute paths.
If not specified, defaults to .azure\site-config-template\frontend relative to the repository root.

.EXAMPLE
.\Copy-BrandAssets.ps1
Copies site-specific assets from .azure\site-config-template\frontend into FrontEnd.Nuxt\layers\site.

.EXAMPLE
.\Copy-BrandAssets.ps1 -From C:\MyBrand
Copies site-specific assets from C:\MyBrand into FrontEnd.Nuxt\layers\site.

.EXAMPLE
.\Copy-BrandAssets.ps1 -From ..\my-brand-assets
Copies site-specific assets from a relative path into FrontEnd.Nuxt\layers\site.

.NOTES
The destination directory FrontEnd.Nuxt\layers\site must already exist in the repository.
#>

[CmdletBinding()]
param(
    [Parameter()]
    [string]
    $From
)

$ErrorActionPreference = "Stop"

try {
    $repoRoot = Split-Path $PSScriptRoot -Parent

    if ($From) {
        # Resolve relative paths against the current working directory
        $sourcePath = [System.IO.Path]::GetFullPath($From)
    }
    else {
        $sourcePath = Join-Path $repoRoot ".azure\site-config-template\frontend"
    }

    $destinationPath = Join-Path $repoRoot "FrontEnd.Nuxt\layers\site"

    if (-not (Test-Path $sourcePath)) {
        throw "Source path not found: $sourcePath"
    }

    if (-not (Test-Path $destinationPath)) {
        throw "Destination path not found: $destinationPath"
    }

    Write-Host "Copying brand assets..." -ForegroundColor Cyan
    Write-Host "  From: $sourcePath" -ForegroundColor Cyan
    Write-Host "  To:   $destinationPath" -ForegroundColor Cyan

    Copy-Item -Path "$sourcePath\*" -Destination $destinationPath -Recurse -Force

    Write-Host "OK Brand assets copied successfully" -ForegroundColor Green
}
catch {
    Write-Error "Failed to copy brand assets: $_"
    Write-Error $_.ScriptStackTrace
    exit 1
}
