<#
.SYNOPSIS
Applies a PostgreSQL migration SQL file using Entra authentication.

.DESCRIPTION
This script applies an idempotent migration SQL file to an Azure Database for
PostgreSQL Flexible Server using Entra (Azure AD) token authentication. It can
be used both manually by a developer (signed-in user) and by the CI/CD pipeline
(service principal).

The script:
1. Determines the admin username (service principal or signed-in user)
2. Acquires an Entra token for the ossrdbms-aad resource
3. Applies the SQL file via psql

.PARAMETER PostgresServerFqdn
The fully qualified domain name of the PostgreSQL Flexible Server
(e.g., postgres-c4hhecxpcwtgq.postgres.database.azure.com).

.PARAMETER DatabaseName
The name of the target database (e.g., listswebapp_uat).

.PARAMETER MigrationSqlPath
Path to the migration SQL file to apply.

.PARAMETER ServicePrincipal
When specified, auto-detects the admin username from the authenticated service
principal instead of the signed-in user. Use this in pipeline scenarios.

.EXAMPLE
.\Apply-PostgresMigration.ps1 `
    -PostgresServerFqdn postgres-c4hhecxpcwtgq.postgres.database.azure.com `
    -DatabaseName listswebapp_uat `
    -MigrationSqlPath ./migration.sql
Applies the migration SQL file as the signed-in user.

.EXAMPLE
.\Apply-PostgresMigration.ps1 `
    -PostgresServerFqdn postgres-c4hhecxpcwtgq.postgres.database.azure.com `
    -DatabaseName listswebapp_uat `
    -MigrationSqlPath ./migration.sql `
    -ServicePrincipal
Applies the migration SQL file as the authenticated service principal (pipeline usage).

.NOTES
Requires:
- psql CLI installed and available in PATH
- Azure CLI authenticated as an Entra admin for the PostgreSQL server
- For manual use: `az login` as a user who is an Entra admin
- For pipeline use: service connection authenticated as a service principal that is an Entra admin

.LINK
https://learn.microsoft.com/en-us/azure/postgresql/flexible-server/how-to-configure-sign-in-azure-ad-authentication
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)]
    [string]
    $PostgresServerFqdn,

    [Parameter(Mandatory=$true)]
    [string]
    $DatabaseName,

    [Parameter(Mandatory=$true)]
    [string]
    $MigrationSqlPath,

    [Parameter()]
    [switch]
    $ServicePrincipal
)

$ErrorActionPreference = "Stop"

try {
    # Validate migration SQL file exists
    if (-not (Test-Path $MigrationSqlPath)) {
        throw "Migration SQL file not found: $MigrationSqlPath"
    }

    # Determine admin username
    if ($ServicePrincipal) {
        Write-Host "Detecting admin username from service principal..." -ForegroundColor Cyan
        $appId = az account show --query user.name -o tsv
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to get current account info with exit code $LASTEXITCODE"
        }
        $adminUser = az ad sp show --id $appId --query displayName -o tsv
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to get service principal display name with exit code $LASTEXITCODE"
        }
    } else {
        Write-Host "Detecting admin username from signed-in user..." -ForegroundColor Cyan
        $adminUser = az ad signed-in-user show --query userPrincipalName -o tsv
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to get signed-in user UPN with exit code $LASTEXITCODE"
        }
    }

    Write-Host "Admin user: $adminUser" -ForegroundColor Cyan

    # Acquire Entra token for PostgreSQL
    Write-Host "Acquiring Entra token for PostgreSQL..." -ForegroundColor Cyan
    $env:PGPASSWORD = az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to acquire access token with exit code $LASTEXITCODE"
    }

    # Strip UTF-8 BOM if present (dotnet ef on Windows emits BOM; psql can't handle it)
    $sqlBytes = [System.IO.File]::ReadAllBytes((Resolve-Path $MigrationSqlPath))
    if ($sqlBytes.Length -ge 3 -and $sqlBytes[0] -eq 0xEF -and $sqlBytes[1] -eq 0xBB -and $sqlBytes[2] -eq 0xBF) {
        Write-Host "Stripping UTF-8 BOM from migration file..." -ForegroundColor Yellow
        $sqlBytes = $sqlBytes[3..($sqlBytes.Length - 1)]
        $tempSqlPath = [System.IO.Path]::GetTempFileName() + ".sql"
        [System.IO.File]::WriteAllBytes($tempSqlPath, $sqlBytes)
        $sqlFileToApply = $tempSqlPath
    } else {
        $sqlFileToApply = $MigrationSqlPath
    }

    # Apply migration SQL via psql
    Write-Host "Applying migration: $MigrationSqlPath" -ForegroundColor Cyan
    Write-Host "  Server:   $PostgresServerFqdn" -ForegroundColor Cyan
    Write-Host "  Database: $DatabaseName" -ForegroundColor Cyan

    psql "host=$PostgresServerFqdn dbname=$DatabaseName user=$adminUser sslmode=require" `
        -f $sqlFileToApply
    if ($LASTEXITCODE -ne 0) {
        throw "psql failed with exit code $LASTEXITCODE"
    }

    Write-Host "OK Migration applied successfully" -ForegroundColor Green
}
catch {
    Write-Error "Failed to apply PostgreSQL migration: $_"
    Write-Error $_.ScriptStackTrace
    exit 1
}
finally {
    # Clean up the token from the environment
    Remove-Item env:PGPASSWORD -ErrorAction SilentlyContinue
    # Clean up temp file if BOM was stripped
    if ($tempSqlPath -and (Test-Path $tempSqlPath)) {
        Remove-Item $tempSqlPath -ErrorAction SilentlyContinue
    }
}
