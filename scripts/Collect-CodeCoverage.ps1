<#
.SYNOPSIS
Runs unit tests and collects Application and Entities code coverage metrics.

.DESCRIPTION
This script executes the Unit test project with code coverage collection focused on
Application and Entities assemblies. Functional and integration test projects are not
included.

.EXAMPLE
.\Collect-CodeCoverage.ps1
Runs unit tests and generates an Application and Entities code coverage report.

.NOTES
Requires ReportGenerator to be installed globally:
    dotnet tool install -g dotnet-reportgenerator-globaltool

The unit coverage report is generated in .\bin\coverage\ and opens automatically in your browser.

Coverage configuration is defined in tests\coverlet.runsettings.

.LINK
https://github.com/danielpalme/ReportGenerator
#>

[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

try {
    $repoRoot = Split-Path $PSScriptRoot -Parent
    $testsDir = "$repoRoot/tests"
    $unitTestPath = "$testsDir/Unit"
    $coverletSettingsPath = "$testsDir/coverlet.runsettings"
    $outputDir = "$repoRoot/bin/coverage"

    # Verify the unit test project exists
    if (-not (Test-Path $unitTestPath)) {
        throw "Unit test directory not found: $unitTestPath"
    }

    if (-not (Test-Path $coverletSettingsPath)) {
        throw "Coverlet settings file not found: $coverletSettingsPath"
    }

    Write-Host "Collecting unit code coverage for Application and Entities" -ForegroundColor Cyan
    Write-Host ""

    & "$PSScriptRoot/Run-Tests.ps1" -Unit -Coverage
    if ($LASTEXITCODE -ne 0) {
        throw "Unit test execution failed with exit code $LASTEXITCODE"
    }

    # Generate a report only from unit-test coverage output
    Write-Host "`nGenerating unit code coverage report..." -ForegroundColor Cyan
    reportgenerator `
        -reports:"$unitTestPath/TestResults/*/coverage.cobertura.xml" `
        -targetdir:"$outputDir"
    if ($LASTEXITCODE -ne 0) {
        throw "Report generation failed with exit code $LASTEXITCODE"
    }

    Write-Host "`nOK Unit code coverage report generated successfully" -ForegroundColor Green
    Write-Host "`nCoverage report available at:" -ForegroundColor Cyan
    Write-Host "  $outputDir/index.html" -ForegroundColor White
    Write-Host "`nOpening report in browser..." -ForegroundColor Cyan
    Start-Process "$outputDir/index.html"
}
catch {
    Write-Error "Failed to collect code coverage: $_"
    Write-Error $_.ScriptStackTrace
    exit 1
}
