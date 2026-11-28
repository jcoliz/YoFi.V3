<#
.SYNOPSIS
Tests connectivity to an Azure PostgreSQL Flexible Server using Entra authentication.

.DESCRIPTION
This script verifies that your local machine can reach an Azure Database for
PostgreSQL Flexible Server and authenticate successfully using Entra (Azure AD)
token authentication. It runs a simple query (SELECT version()) to confirm both
network access and correct database permissions.

Use this after opening a firewall rule for your public IP to confirm the rule
is in effect and the server is accessible before running migrations.

The script:
1. Determines the admin username (signed-in user or service principal)
2. Acquires an Entra token for the ossrdbms-aad resource
3. Connects via psql and runs SELECT version()

.PARAMETER PostgresServerFqdn
The fully qualified domain name of the PostgreSQL Flexible Server
(e.g., postgres-c4hhecxpcwtgq.postgres.database.azure.com).

.PARAMETER DatabaseName
The name of the target database (e.g., appname_deploymentname).

.PARAMETER ServicePrincipal
When specified, auto-detects the admin username from the authenticated service
principal instead of the signed-in user. Use this in pipeline scenarios.

.EXAMPLE
.\Test-PostgresConnection.ps1 `
    -PostgresServerFqdn postgres-c4hhecxpcwtgq.postgres.database.azure.com `
    -DatabaseName appname_deploymentname
Tests the connection as the currently signed-in user.

.EXAMPLE
.\Test-PostgresConnection.ps1 `
    -PostgresServerFqdn postgres-c4hhecxpcwtgq.postgres.database.azure.com `
    -DatabaseName appname_deploymentname `
    -ServicePrincipal
Tests the connection as the authenticated service principal (pipeline usage).

.NOTES
Requires:
- psql CLI installed and available in PATH
- Azure CLI authenticated as an Entra admin for the PostgreSQL server
- For manual use: `az login` as a user who is an Entra admin
- A firewall rule allowing your current public IP (see README for az CLI command)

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

    [Parameter()]
    [switch]
    $ServicePrincipal
)

$ErrorActionPreference = "Stop"

try {
    # Check for psql prerequisite
    if (-not (Get-Command psql -ErrorAction SilentlyContinue)) {
        Write-Host "ERROR: psql not found in PATH." -ForegroundColor Red
        Write-Host ""
        Write-Host "Install PostgreSQL client tools:" -ForegroundColor Yellow
        Write-Host "  winget install PostgreSQL.PostgreSQL.18 --interactive" -ForegroundColor Yellow
        Write-Host ""
        Write-Host "During installation, you can select only the cli tools." -ForegroundColor Yellow
        Write-Host ""
        Write-Host "After installing, ensure the PostgreSQL bin directory is in your PATH," -ForegroundColor Yellow
        Write-Host "then re-open your terminal and try again." -ForegroundColor Yellow
        exit 1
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

    # Test connection by running SELECT version()
    Write-Host "Testing connection..." -ForegroundColor Cyan
    Write-Host "  Server:   $PostgresServerFqdn" -ForegroundColor Cyan
    Write-Host "  Database: $DatabaseName" -ForegroundColor Cyan

    $result = psql "host=$PostgresServerFqdn dbname=$DatabaseName user=$adminUser sslmode=require" `
        --command "SELECT version();" `
        --tuples-only `
        --no-align
    if ($LASTEXITCODE -ne 0) {
        throw "psql failed with exit code $LASTEXITCODE"
    }

    Write-Host "OK Connection successful" -ForegroundColor Green
    Write-Host "Server version: $($result.Trim())" -ForegroundColor Green
}
catch {
    Write-Error "Failed to connect to PostgreSQL: $_"
    Write-Error $_.ScriptStackTrace
    exit 1
}
finally {
    # Clean up the token from the environment
    Remove-Item env:PGPASSWORD -ErrorAction SilentlyContinue
}
