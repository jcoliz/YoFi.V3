<#
.SYNOPSIS
    Run selected unit, integration, functional, and frontend component tests.

.DESCRIPTION
    Runs unit and frontend component tests by default. Use -Unit, -Integration, -Application,
    -Data, -Controller, -Functional, and -FrontEnd in any combination to select test suites.
    Use -Integration to run all integration suites, or use a specific integration switch to run only that suite.
    Each selected .NET test project is built by
    dotnet test; the solution is not built.

    Test projects included:
    - tests/Unit - Unit tests for Application layer
    - tests/Integration.Application - Selective integration tests for Application database contracts
    - tests/Integration.Data - Integration tests for Data layer
    - tests/Integration.Controller - Integration tests for Controller layer
    - tests/Functional - Functional tests against running containers
    - src/FrontEnd.Nuxt/tests - Frontend component tests via npm run test:components

    Integration tests require Docker for PostgreSQL Testcontainers.
    Functional tests require Docker and the application containers to be running.
    Use Start-Container.ps1 -Build -NoBrowser to start application containers.
    Leave application containers running after tests.

.PARAMETER Unit
    Run unit tests.

.PARAMETER Integration
    Check Docker availability and run all three integration test projects.

.PARAMETER Application
    Check Docker availability and run only the Integration.Application test project.

.PARAMETER Data
    Check Docker availability and run only the Integration.Data test project.

.PARAMETER Controller
    Check Docker availability and run only the Integration.Controller test project.

.PARAMETER Functional
    Check Docker availability and run functional tests.

.PARAMETER Filter
    Pass a dotnet test filter expression to every selected .NET test project.
    Frontend component tests always run in full.

.PARAMETER Coverage
    Collect XPlat Code Coverage for every selected .NET test project.

.PARAMETER Settings
    Pass a .runsettings file to every selected .NET test project.
    Relative paths are resolved from the directory where the script was invoked.

.PARAMETER Quiet
    Minimize successful output. Test failures still print their output.

.PARAMETER FrontEnd
    Run frontend component tests. Requires Node and installed frontend dependencies.

.EXAMPLE
    .\Run-Tests.ps1 -FrontEnd

    Runs frontend component tests without running .NET tests.

.EXAMPLE
    .\Run-Tests.ps1

    Runs unit and frontend component tests.

.EXAMPLE
    .\Run-Tests.ps1 -Unit -Integration -Filter "FullyQualifiedName~Transaction"

    Runs matching unit and integration tests.

.EXAMPLE
    .\Run-Tests.ps1 -Application

    Runs only the Integration.Application test suite.

.EXAMPLE
    .\Run-Tests.ps1 -Unit -Coverage

    Cleans and runs the unit test project with code coverage.

.EXAMPLE
    .\Run-Tests.ps1 -Functional -Settings tests\Functional\runsettings\container.runsettings

    Runs functional tests using the specified runsettings file.

.EXAMPLE
    .\Run-Tests.ps1 -Functional

    Checks Docker and runs functional tests against running containers.
#>

[CmdletBinding()]
param(
    [switch]$Unit,
    [switch]$Integration,
    [switch]$Application,
    [switch]$Data,
    [switch]$Controller,
    [switch]$Functional,
    [switch]$FrontEnd,
    [switch]$Coverage,
    [switch]$Quiet,
    [string]$Filter,
    [string]$Settings
)

$ErrorActionPreference = "Stop"

if ($Coverage -and -not [string]::IsNullOrWhiteSpace($Settings)) {
    throw "-Settings and -Coverage cannot be used together"
}

if (-not [string]::IsNullOrWhiteSpace($Settings)) {
    $invocationDirectory = (Get-Location).ProviderPath
    if (-not [System.IO.Path]::IsPathRooted($Settings)) {
        $settingsPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath(
            (Join-Path $invocationDirectory $Settings)
        )
    }
    else {
        $settingsPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Settings)
    }

    if (-not (Test-Path -LiteralPath $settingsPath -PathType Leaf)) {
        throw "Settings file not found: $settingsPath"
    }

    $Settings = $settingsPath
}

if (-not $Unit -and -not $Integration -and -not $Application -and -not $Data -and -not $Controller -and -not $Functional -and -not $FrontEnd) {
    $Unit = $true
    if (-not $Coverage) {
        $FrontEnd = $true
    }
}

if ($Integration -or $Application -or $Data -or $Controller -or $Functional) {
    Import-Module (Join-Path $PSScriptRoot "DockerUtilities.psm1") -Force
}

# Ensure we're in the repository root
$repoRoot = Split-Path $PSScriptRoot -Parent
Push-Location $repoRoot

try {
    $selectedSuites = @()
    if ($Unit) {
        $selectedSuites += @{ Name = "Unit"; Path = "tests\Unit" }
    }
    if ($Integration) {
        $selectedSuites += @(
            @{ Name = "Application Integration"; Path = "tests\Integration.Application" }
            @{ Name = "Data Integration"; Path = "tests\Integration.Data" }
            @{ Name = "Controller Integration"; Path = "tests\Integration.Controller" }
        )
    } else {
        if ($Application) {
            $selectedSuites += @{ Name = "Application Integration"; Path = "tests\Integration.Application" }
        }
        if ($Data) {
            $selectedSuites += @{ Name = "Data Integration"; Path = "tests\Integration.Data" }
        }
        if ($Controller) {
            $selectedSuites += @{ Name = "Controller Integration"; Path = "tests\Integration.Controller" }
        }
    }
    if ($Functional) {
        $selectedSuites += @{ Name = "Functional"; Path = "tests\Functional" }
    }
    if ($FrontEnd) {
        $selectedSuites += @{ Name = "FrontEnd"; Path = "src\FrontEnd.Nuxt" }
    }

    function Run-TestsWithCoverage {
        param(
            [string]$TestProjectPath,
            [string]$TestName,
            [string]$SettingsPath,
            [string]$Filter,
            [switch]$Quiet
        )

        if (-not $Quiet) {
            Write-Host "Running $TestName with code coverage..." -ForegroundColor Cyan
        }
        Push-Location $TestProjectPath
        try {
            Remove-Item TestResults -Recurse -Force -ErrorAction SilentlyContinue
            $testArgs = @(
                'test',
                '--collect',
                'XPlat Code Coverage',
                '--settings',
                $SettingsPath
            )
            if (-not [string]::IsNullOrWhiteSpace($Filter)) {
                $testArgs += @('--filter', $Filter)
            }

            if ($Quiet) {
                $capturedOutput = & dotnet @testArgs 2>&1
            }
            else {
                & dotnet @testArgs 2>&1 | Tee-Object -Variable capturedOutput | ForEach-Object { Write-Host $_ }
            }
            $exitCode = $LASTEXITCODE
            if ($exitCode -ne 0) {
                if ($Quiet -and $capturedOutput) {
                    $capturedOutput | ForEach-Object { Write-Host $_ }
                }
                throw "$TestName execution failed with exit code $exitCode"
            }
            return $capturedOutput
        }
        finally {
            Pop-Location
        }
    }

    # Strip ANSI escape sequences from a string for reliable regex matching.
    function ConvertFrom-AnsiString {
        param([string]$Text)
        return [System.Text.RegularExpressions.Regex]::Replace($Text, '\x1B\[[0-9;]*[mGKHF]', '')
    }

    # Extract test counts and durations from test runner output.
    function ConvertFrom-TestOutput {
        param([string]$Output)

        # Strip ANSI codes so regex patterns work regardless of terminal color output.
        $plain = ConvertFrom-AnsiString $Output

        # Vitest format: "Tests  71 passed (71)" or "Tests  1 failed | 70 passed (71)"
        # Duration: "Duration  1.65s (...)"
        if ($plain -match 'Tests\s+(?:\d+ failed \| )?(\d+) passed') {
            $count = [int]$Matches[1]
            $duration = "N/A"
            if ($plain -match 'Duration\s+([\d.]+[smh]+)') {
                $duration = $Matches[1]
            }
            return @{ Count = $count; Duration = $duration }
        }

        # dotnet test format: "Passed: N ... Duration: X"
        # Capture the full duration up to the assembly suffix, including values like "1 m 27 s".
        if ($plain -match 'Passed:\s+(\d+).*?Duration:\s+([^\r\n]+?)(?:\s+-\s+|[\r\n]|$)') {
            return @{
                Count = [int]$Matches[1]
                Duration = $Matches[2].Trim()
            }
        }

        # node:test format: "pass N"
        if ($plain -match '(?m)^[^\r\n]*?\bpass\s+(\d+)\s*$') {
            $count = [int]$Matches[1]
            $duration = "N/A"
            if ($plain -match '(?m)^[^\r\n]*?\bduration_ms\s+([\d.]+)\s*$') {
                $duration = "$($Matches[1]) ms"
            }
            return @{ Count = $count; Duration = $duration }
        }
        return @{ Count = 0; Duration = "N/A" }
    }

    if (-not $Quiet) {
        Write-Host "Running selected tests..." -ForegroundColor Cyan
    }
    if ($Integration -or $Application -or $Data -or $Controller -or $Functional) {
        Write-Host "`nChecking Docker availability..." -ForegroundColor Cyan
        if (-not (Test-DockerRunning)) {
            Write-Host "ERROR Docker is not running or not available. Start Docker Desktop or the Docker daemon and try again." -ForegroundColor Red
            exit 1
        }
    }

    if ($Coverage) {
        $coverletSettingsPath = Join-Path $repoRoot "tests\coverlet.runsettings"
        $outputDir = Join-Path $repoRoot "bin\coverage"

        if (-not (Test-Path $coverletSettingsPath)) {
            throw "Coverlet settings file not found: $coverletSettingsPath"
        }

        if (-not $Quiet) {
            Write-Host "`nCleaning coverage output..." -ForegroundColor Cyan
        }
        Remove-Item $outputDir -Recurse -Force -ErrorAction SilentlyContinue

        foreach ($suite in $selectedSuites) {
            if ($suite.Name -eq "FrontEnd") {
                continue
            }

            if (-not $Quiet) {
                Write-Host "`nCleaning $($suite.Name) test project and dependencies..." -ForegroundColor Cyan
            }
            & dotnet clean $suite.Path --nologo --verbosity quiet 2>&1 | Out-Null
            if ($LASTEXITCODE -ne 0) {
                throw "Cleaning $($suite.Name) test project failed with exit code $LASTEXITCODE"
            }
        }
    }

    foreach ($suite in $selectedSuites) {
        if (-not $Quiet) {
            Write-Host "`nRunning $($suite.Name) tests..." -ForegroundColor Cyan
        }
        if ($suite.Name -eq "FrontEnd") {
            Push-Location $suite.Path
            try {
                & npm run test:components 2>&1 | Tee-Object -Variable capturedOutput | ForEach-Object { Write-Host $_ }
                $suite.ExitCode = $LASTEXITCODE
            } finally {
                Pop-Location
            }
            $suite.Stats = ConvertFrom-TestOutput -Output ($capturedOutput -join "`n")
            continue
        }

        if ($Coverage) {
            try {
                $capturedOutput = Run-TestsWithCoverage `
                    -TestProjectPath $suite.Path `
                    -TestName "$($suite.Name) tests" `
                    -SettingsPath $coverletSettingsPath `
                    -Filter $Filter `
                    -Quiet:$Quiet
                $suite.ExitCode = 0
            }
            catch {
                if (-not $Quiet) {
                    Write-Host "ERROR $_" -ForegroundColor Red
                }
                $suite.ExitCode = 1
                $capturedOutput = @()
            }
            $suite.Stats = ConvertFrom-TestOutput -Output ($capturedOutput -join "`n")
            continue
        }

        $testArgs = @('test', $suite.Path)
        if (-not [string]::IsNullOrWhiteSpace($Settings)) {
            $testArgs += @('--settings', $Settings)
        }
        if (-not [string]::IsNullOrWhiteSpace($Filter)) {
            $testArgs += @('--filter', $Filter)
        }

        & dotnet @testArgs 2>&1 | Tee-Object -Variable capturedOutput | ForEach-Object { Write-Host $_ }
        $suite.ExitCode = $LASTEXITCODE
        $suite.Stats = ConvertFrom-TestOutput -Output ($capturedOutput -join "`n")
    }

    # Summary
    if (-not $Quiet) {
        Write-Host "`n==================== TEST SUMMARY ====================" -ForegroundColor Cyan
    }
    $totalTests = 0
    $hasFailures = $false
    foreach ($suite in $selectedSuites) {
        $totalTests += $suite.Stats.Count
        if (-not $Quiet) {
            Write-Host "$($suite.Name.PadRight(24)) $($suite.Stats.Count.ToString().PadLeft(4)) tests in $($suite.Stats.Duration)" -ForegroundColor White
        }
        if ($suite.ExitCode -ne 0) {
            if (-not $Quiet) {
                Write-Host "WARNING $($suite.Name) tests failed" -ForegroundColor Yellow
            }
            $hasFailures = $true
        }
    }
    if (-not $Quiet) {
        Write-Host "======================================================" -ForegroundColor Cyan
        Write-Host "TOTAL:                    $($totalTests.ToString().PadLeft(4)) tests" -ForegroundColor Cyan
        Write-Host "======================================================`n" -ForegroundColor Cyan
    }

    if ($hasFailures) {
        exit 1
    }

    if (-not $Quiet) {
        Write-Host "OK All selected tests passed" -ForegroundColor Green
    }
    exit 0

} finally {
    Pop-Location
}
