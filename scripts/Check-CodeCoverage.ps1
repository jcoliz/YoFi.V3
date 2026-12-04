<# 
.SYNOPSIS
Checks unit test code coverage and fails on coverage gaps.

.DESCRIPTION
Runs unit tests with coverage, generates an HTML report, and prints coverage and risk
gaps. Successful checks produce no output. Coverage gaps fail the script; risk hotspots
are reported as warnings.
#>

[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

try {
    $repoRoot = Split-Path $PSScriptRoot -Parent
    $unitTestPath = Join-Path $repoRoot "tests\Unit"
    $outputDir = Join-Path $repoRoot "bin\coverage"

    & "$PSScriptRoot/Run-Tests.ps1" -Unit -Coverage -Quiet
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    $reportOutput = & reportgenerator `
        -reports:"$unitTestPath/TestResults/*/coverage.cobertura.xml" `
        -targetdir:"$outputDir" 2>&1
    if ($LASTEXITCODE -ne 0) {
        $reportOutput | ForEach-Object { Write-Host $_ }
        exit $LASTEXITCODE
    }

    Import-Module (Join-Path $PSScriptRoot "CodeCoverageUtilities.psm1") -Force

    $lowCoverageClasses = @(Get-LowCoverageClasses -ReportPath "$outputDir/index.html")
    $riskHotspots = @(Get-RiskHotspots -ReportPath "$outputDir/index.html")

    $hasCoverageGaps = $false
    if ($lowCoverageClasses.Count -gt 0) {
        $hasCoverageGaps = $true
        Write-Host "Coverage gaps (>=10 uncovered lines and <90% line coverage):" -ForegroundColor Red
        foreach ($class in $lowCoverageClasses) {
            Write-Host "  $($class.Name): $($class.Uncovered) uncovered lines, $($class.Percentage)% line coverage"
        }
    }

    if ($riskHotspots.Count -gt 0) {
        Write-Host "Risk hotspots (warnings):" -ForegroundColor Yellow
        foreach ($hotspot in $riskHotspots) {
            Write-Host "  $($hotspot.Assembly) $($hotspot.Class)::$($hotspot.Method) - CRAP $($hotspot.CrapScore), complexity $($hotspot.CyclomaticComplexity)"
        }
    }

    if ($hasCoverageGaps) {
        exit 1
    }

    exit 0
}
catch {
    Write-Host $_.Exception.Message
    exit 1
}
