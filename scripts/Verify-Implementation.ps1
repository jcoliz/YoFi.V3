<#
.SYNOPSIS
Runs implementation phase verification gates.

.PARAMETER Phase
The implementation phase to verify.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet("FrontEnd")]
    [string]$Phase
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path $PSScriptRoot -Parent
$frontEndDir = Join-Path $repoRoot "src\FrontEnd.Nuxt"
$refreshContainerScript = Join-Path $PSScriptRoot "Refresh-Container.ps1"

function Invoke-PnpmStep {
    param(
        [Parameter(Mandatory)]
        [string]$Name,

        [Parameter(Mandatory)]
        [string[]]$Arguments
    )

    Write-Host "[$Name]" -ForegroundColor Cyan
    & pnpm @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Name failed with exit code $LASTEXITCODE"
    }
}

try {
    if ($Phase -ne "FrontEnd") {
        throw "Phase '$Phase' is not implemented"
    }

    if (-not (Test-Path $frontEndDir)) {
        throw "Frontend directory not found: $frontEndDir"
    }

    Push-Location $frontEndDir
    try {
        Invoke-PnpmStep -Name "Component tests" -Arguments @("test:components")
        Invoke-PnpmStep -Name "Format" -Arguments @("run", "format")
        Invoke-PnpmStep -Name "Lint" -Arguments @("run", "lint")
        Invoke-PnpmStep -Name "Typecheck" -Arguments @("typecheck")
    }
    finally {
        Pop-Location
    }

    Write-Host "[Refresh containers]" -ForegroundColor Cyan
    & $refreshContainerScript
    if ($LASTEXITCODE -ne 0) {
        throw "Refresh-Container.ps1 failed with exit code $LASTEXITCODE"
    }

    Write-Host "OK FrontEnd implementation verification passed" -ForegroundColor Green
    exit 0
}
catch {
    Write-Error "FrontEnd implementation verification failed: $_"
    exit 1
}
