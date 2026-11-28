<#
.SYNOPSIS
Grants an App Service managed identity DML-only access to a PostgreSQL database.

.DESCRIPTION
This script grants an Azure App Service managed identity DML-only (Data
Manipulation Language: SELECT, INSERT, UPDATE, DELETE) permissions on an Azure
Database for PostgreSQL Flexible Server. It creates the
Entra principal in PostgreSQL and grants CONNECT, USAGE, SELECT, INSERT, UPDATE,
DELETE on tables and USAGE, SELECT on sequences.

The script:
1. Retrieves the App Service managed identity principal ID via az webapp identity show
2. Determines the admin username (service principal or signed-in user)
3. Acquires an Entra token for the ossrdbms-aad resource
4. Connects via psql and runs idempotent DML role SQL

Run after the first Provision-Resources.ps1 deployment. Also run by the pipeline
via grant-postgres-app-role.yaml to handle redeployment scenarios.

.PARAMETER ResourceGroup
The resource group containing the App Service and PostgreSQL server.

.PARAMETER WebAppName
The App Service name, used for managed identity lookup and as the PostgreSQL role name.

.PARAMETER PostgresServerFqdn
The fully qualified domain name of the PostgreSQL Flexible Server
(e.g., postgres-c4hhecxpcwtgq.postgres.database.azure.com).

.PARAMETER DatabaseName
The name of the target database (e.g., listswebapp_uat).

.PARAMETER ServicePrincipal
When specified, auto-detects the admin username from the authenticated service
principal instead of the signed-in user. Use this in pipeline scenarios.

.EXAMPLE
.\Grant-AppServiceRole.ps1 -ResourceGroup rg-web-lwa-v4-uat-wus3 `
    -WebAppName web-c4hhecxpcwtgq `
    -PostgresServerFqdn postgres-c4hhecxpcwtgq.postgres.database.azure.com `
    -DatabaseName listswebapp_uat
Grants the App Service managed identity DML access as the signed-in user.

.EXAMPLE
.\Grant-AppServiceRole.ps1 -ResourceGroup rg-web-lwa-v4-uat-wus3 `
    -WebAppName web-c4hhecxpcwtgq `
    -PostgresServerFqdn postgres-c4hhecxpcwtgq.postgres.database.azure.com `
    -DatabaseName listswebapp_uat `
    -ServicePrincipal
Grants the App Service managed identity DML access as the authenticated service principal (pipeline usage).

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
    $ResourceGroup,

    [Parameter(Mandatory=$true)]
    [string]
    $WebAppName,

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
    # Retrieve the App Service managed identity principal ID
    Write-Host "Retrieving managed identity for App Service '$WebAppName'..." -ForegroundColor Cyan
    $identityJson = az webapp identity show --name $WebAppName --resource-group $ResourceGroup
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to get App Service identity with exit code $LASTEXITCODE"
    }
    $principalId = ($identityJson | ConvertFrom-Json).principalId
    if (-not $principalId) {
        throw "No managed identity principal ID found for App Service '$WebAppName'. Ensure system-assigned managed identity is enabled."
    }
    Write-Host "Principal ID: $principalId" -ForegroundColor Cyan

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

    # Grant the App Service managed identity DML-only access
    Write-Host "Granting DML access to '$WebAppName' on database '$DatabaseName'..." -ForegroundColor Cyan
    Write-Host "  Server:   $PostgresServerFqdn" -ForegroundColor Cyan
    Write-Host "  Database: $DatabaseName" -ForegroundColor Cyan

    # First, create the Entra principal in the 'postgres' database where pgaadauth is loaded
    Write-Host "Creating Entra principal for '$WebAppName'..." -ForegroundColor Cyan
    $createPrincipalSql = "SELECT * FROM pgaadauth_create_principal_with_oid('$WebAppName', '$principalId', 'service', false, false);"
    $createPrincipalSql | psql "host=$PostgresServerFqdn dbname=postgres user=$adminUser sslmode=require" --set ON_ERROR_STOP=1
    if ($LASTEXITCODE -ne 0) {
        throw "psql failed to create Entra principal with exit code $LASTEXITCODE"
    }

    # Then, grant DML permissions in the target database
    $sql = @"

GRANT CONNECT ON DATABASE "$DatabaseName" TO "$WebAppName";
GRANT USAGE ON SCHEMA public TO "$WebAppName";
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO "$WebAppName";
ALTER DEFAULT PRIVILEGES IN SCHEMA public
  GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO "$WebAppName";
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO "$WebAppName";
ALTER DEFAULT PRIVILEGES IN SCHEMA public
  GRANT USAGE, SELECT ON SEQUENCES TO "$WebAppName";
"@

    $sql | psql "host=$PostgresServerFqdn dbname=$DatabaseName user=$adminUser sslmode=require" --set ON_ERROR_STOP=1
    if ($LASTEXITCODE -ne 0) {
        throw "psql failed with exit code $LASTEXITCODE"
    }

    Write-Host "OK Role granted successfully" -ForegroundColor Green
}
catch {
    Write-Error "Failed to grant App Service role: $_"
    Write-Error $_.ScriptStackTrace
    exit 1
}
finally {
    # Clean up the token from the environment
    Remove-Item env:PGPASSWORD -ErrorAction SilentlyContinue
}
