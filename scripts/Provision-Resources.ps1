<#
.SYNOPSIS
Provisions Azure resources for the YoFi.V3 application.

.DESCRIPTION
This script creates Azure Resource Groups and deploys all required Azure resources
using Bicep templates. It provisions a Static Web App (in a dedicated frontend resource
group), Web App, Log Analytics Workspace, and Application Insights, then outputs the
deployment information needed for CI/CD pipelines.

When -WhatIf is specified, the script runs a what-if analysis instead of an actual
deployment. Resource groups are not created, and no changes are made to Azure. The
what-if output shows what resources would be created, modified, or deleted.

.PARAMETER ResourceGroup
The name of the primary Azure Resource Group to create or use (backend resources).
This parameter is required.

.PARAMETER ResourceGroupFE
The name of the Azure Resource Group for the frontend Static Web App. Keeping the
frontend in a separate resource group allows the backend to be torn down and
reprovisioned without losing the Static Web App custom domain configuration.
This parameter is required.

.PARAMETER Location
The Azure region where the primary Resource Group will be created (e.g., "eastus", "westus2").
This parameter is required.

.PARAMETER StaticWebAppLocation
The Azure region where the Static Web App will be created. Static Web Apps are only
available in a limited set of regions (westus2, centralus, eastus2, westeurope, eastasia).
This parameter is required.

.PARAMETER ParametersFile
Path to the parameters.json file from the site config repo (infra/parameters.json).
This file supplies site-specific values such as database name, Key Vault reference,
Postgres server details, and custom domain names.
This parameter is required.

.PARAMETER WhatIf
When specified, runs a what-if analysis using 'az deployment group what-if' instead of
performing an actual deployment. Resource groups are not created and no changes are made
to Azure. Use this to preview what resources would be created or modified.

.EXAMPLE
.\Provision-Resources.ps1 `
    -ResourceGroup "yofi-rg" `
    -ResourceGroupFE "yofi-fe-rg" `
    -Location "eastus" `
    -StaticWebAppLocation "eastus2" `
    -ParametersFile "C:\repos\site-config\infra\parameters.json"
Creates resource groups in East US and provisions all resources with the Static Web App in East US 2.

.EXAMPLE
.\Provision-Resources.ps1 `
    -ResourceGroup "yofi-rg" `
    -ResourceGroupFE "yofi-fe-rg" `
    -Location "eastus" `
    -StaticWebAppLocation "eastus2" `
    -ParametersFile "C:\repos\site-config\infra\parameters.json" `
    -WhatIf
Previews what resources would be created or modified without making any changes to Azure.

.OUTPUTS
The script outputs deployment information including:
- Resource names (Static Web App, Web App, Log Analytics, App Insights)
- Endpoints (Frontend URL, Backend API URL)
- Deployment pipeline inputs (tokens and connection strings)
- DNS settings for custom domain verification

.NOTES
Requires Azure CLI to be installed and authenticated.
The script uses the Bicep template located at ../infra/main.bicep.

.LINK
https://learn.microsoft.com/en-us/azure/azure-resource-manager/bicep/overview
#>

[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory=$true)]
    [string]
    $ResourceGroup,
    [Parameter(Mandatory=$true)]
    [string]
    $ResourceGroupFE,
    [Parameter(Mandatory=$true)]
    [string]
    $Location,
    [Parameter(Mandatory=$true)]
    [string]
    $StaticWebAppLocation,
    [Parameter(Mandatory=$true)]
    [string]
    $ParametersFile,
    [Parameter()]
    [switch]
    $WhatIf
)

$ErrorActionPreference = "Stop"

try {
    if (-not (Test-Path $ParametersFile)) {
        throw "Parameters file not found: $ParametersFile"
    }

    $Top = "$PSScriptRoot/.."
    $TemplatePath = "$Top/infra/main.bicep"

    if (-not (Test-Path $TemplatePath)) {
        throw "Bicep template not found: $TemplatePath"
    }

    if ($WhatIf) {
        Write-Host "Running what-if analysis for Resource Group $ResourceGroup..." -ForegroundColor Cyan
        Write-Host "(No changes will be made to Azure)" -ForegroundColor Yellow
        Write-Host ""

        az deployment group what-if --resource-group $ResourceGroup --template-file $TemplatePath --parameters "@$ParametersFile" --parameter staticWebAppLocation=$StaticWebAppLocation --parameter frontEndResourceGroup=$ResourceGroupFE
        if ($LASTEXITCODE -ne 0) {
            throw "What-if analysis failed with exit code $LASTEXITCODE"
        }

        Write-Host ""
        Write-Host "What-if analysis complete. No changes were made." -ForegroundColor Green
    }
    else {
        Write-Host "Creating Resource Group $ResourceGroup in $Location..." -ForegroundColor Cyan
        az group create --name $ResourceGroup --location $Location
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to create resource group with exit code $LASTEXITCODE"
        }

        Write-Host "Creating Frontend Resource Group $ResourceGroupFE in $Location..." -ForegroundColor Cyan
        az group create --name $ResourceGroupFE --location $Location
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to create frontend resource group with exit code $LASTEXITCODE"
        }

        Write-Host "Deploying to Resource Group $ResourceGroup..." -ForegroundColor Cyan

        $DeploymentName = "Deploy-$(Get-Random)"
        Write-Verbose "Deployment name: $DeploymentName"

        $result = az deployment group create --name $DeploymentName --resource-group $ResourceGroup --template-file $TemplatePath --parameters "@$ParametersFile" --parameter staticWebAppLocation=$StaticWebAppLocation --parameter frontEndResourceGroup=$ResourceGroupFE | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0) {
            throw "Deployment failed with exit code $LASTEXITCODE"
        }

        $staticWebAppName = $result.properties.outputs.staticWebAppName.value
        $webAppName = $result.properties.outputs.webAppName.value
        $webAppDefaultHostName = $result.properties.outputs.webAppDefaultHostName.value
        $appInsightsName = $result.properties.outputs.appInsightsName.value
        $backEndDomainVerificationId = $result.properties.outputs.backEndDomainVerificationId.value

        Write-Verbose "Retrieving deployment token for Static Web App..."
        $deploymentToken = az staticwebapp secrets list --name $staticWebAppName --resource-group $ResourceGroup --query "properties.apiKey" -o tsv
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to retrieve Static Web App token with exit code $LASTEXITCODE"
        }

        Write-Verbose "Retrieving Application Insights connection string..."
        $insightsConnectionString = az monitor app-insights component show --app $appInsightsName --resource-group $ResourceGroup --query connectionString --output tsv
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to retrieve App Insights connection string with exit code $LASTEXITCODE"
        }

        Write-Host ""
        Write-Host "Deployment completed successfully!" -ForegroundColor Green
        Write-Host ""
        Write-Host "Resources provisioned:" -ForegroundColor Cyan
        Write-Output "  Static Web App: $staticWebAppName"
        Write-Output "  Web App: $webAppName"
        Write-Output "  Log Analytics Workspace: $($result.properties.outputs.logAnalyticsName.value)"
        Write-Output "  App Insights: $appInsightsName"
        Write-Host ""
        Write-Host "Endpoints:" -ForegroundColor Cyan
        Write-Output "  Frontend: https://$($result.properties.outputs.staticWebHostName.value)"
        Write-Output "  Backend API: https://$webAppDefaultHostName"
        Write-Host ""
        Write-Host "Deployment Pipeline Inputs:" -ForegroundColor Cyan
        Write-Output "  azureStaticAppApiToken: $deploymentToken"
        Write-Output "  azureAppServiceName: $webAppName"
        Write-Output "  backendBaseUrl: https://$webAppDefaultHostName"
        Write-Output "  appInsightsConnectionString: $insightsConnectionString"
        Write-Host ""
        Write-Host "DNS Settings:" -ForegroundColor Cyan
        Write-Output "  backEndDomainVerificationId: $backEndDomainVerificationId"
        Write-Host ""
    }
}
catch {
    Write-Error "Failed to provision resources: $_"
    Write-Error $_.ScriptStackTrace
    exit 1
}
