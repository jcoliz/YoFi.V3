//
// Provisions a complete set of needed production resources for
// YoFi.V3 production deployments
//
// Includes:
//    * Azure Static Web App hosting the front-end Nuxt application
//    * Azure App Service hosting the back-end .NET API
//    * PostgreSQL database on an existing Flexible Server
//    * Key Vault role assignments for reading secrets from a shared Key Vault
//    * Custom domain for the Static Web App
//
// Non-secret environment configuration (JWT issuer/audience, user details,
// swagger settings) is handled by config.toml baked into the deployment
// artifact. Secrets (JWT key, user passwords) are stored in a shared
// Key Vault and read at runtime by the application.

@description('Primary location for all resources')
param location string = resourceGroup().location

@description('Location for static web app resources. Static Web Apps are only available in a limited set of regions.')
@allowed([
  'westus2'
  'centralus'
  'eastus2'
  'westeurope'
  'eastasia'
])
param staticWebAppLocation string

@description('Unique suffix for all resources in this deployment')
param suffix string = uniqueString(subscription().id,resourceGroup().id)

@description('Resource group where the front end static web app will be deployed')
param frontEndResourceGroup string

@description('Name of the existing PostgreSQL server')
param postgresServerName string

@description('Resource group containing the existing PostgreSQL server')
param postgresServerGroup string

@description('FQDN of the existing PostgreSQL server')
param postgresServerFqdn string

@description('Name of the PostgreSQL database to create')
param databaseName string

@description('Name of the shared Key Vault resource')
param keyVaultName string

@description('Resource group containing the shared Key Vault')
param keyVaultGroup string

@description('Optional custom domain name for frontend')
param frontEndDomain string = ''

@description('Optional custom domain for backend')
param backEndDomain string = ''

// Reference the existing shared Key Vault in a separate resource group
resource kv 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  scope: resourceGroup(keyVaultGroup)
  name: keyVaultName
}

// Provision Static Web App for front-end, in dedicated resource group
module frontend './AzDeploy.Bicep/Web/staticapp-withdomain.bicep' = {
  name: 'frontend'
  scope: resourceGroup(frontEndResourceGroup)
  params: {
    suffix: suffix
    location: staticWebAppLocation
    customDomain: frontEndDomain
  }
}

// Provision Web App with App Insights and Log Analytics for backend API
module backend './AzDeploy.Bicep/Web/webapp-appinsights.bicep' = {
  name: 'backend'
  params: {
    suffix: suffix
    location: location
    customDomain: backEndDomain
    configuration: union(
      [
        {
          name: 'Startup__AllowedCorsOrigins__0'
          value: 'https://${frontend.outputs.defaultHostname}'
        }
        {
          name: 'KeyVaultEndpoint'
          value: kv.properties.vaultUri
        }
      ],
      !empty(frontEndDomain) ? [
        {
          name: 'Startup__AllowedCorsOrigins__1'
          value: 'https://${frontEndDomain}'
        }
      ] : []
    )
  }
}

// Assign Key Vault Reader and Key Vault Secrets User roles to the backend Web App
module kvRole './AzDeploy.Bicep/Web/webapp-kv-role.bicep' = {
  name: 'kv-role'
  params: {
    keyVaultName: keyVaultName
    keyVaultGroup: keyVaultGroup
    webAppName: backend.outputs.webAppName
  }
}

// Create the application database on the existing PostgreSQL server
module postgresDatabase './AzDeploy.Bicep/Postgres/postgres-database.bicep' = {
  name: 'postgres-database'
  scope: resourceGroup(postgresServerGroup)
  params: {
    serverName: postgresServerName
    databaseName: databaseName
  }
}

// Set the PostgreSQL connection string on the backend Web App
module postgresConfig './AzDeploy.Bicep/Web/webapp-postgres-config.bicep' = {
  name: 'postgres-config'
  params: {
    webAppName: backend.outputs.webAppName
    serverFqdn: postgresServerFqdn
    databaseName: postgresDatabase.outputs.databaseName
  }
}

output webAppName string = backend.outputs.webAppName
output webAppDefaultHostName string = backend.outputs.webAppDefaultHostName
output webAppPrincipal string = backend.outputs.webPrincipal
output appInsightsName string = backend.outputs.appInsightsName
output logAnalyticsName string = backend.outputs.logAnalyticsName
output staticWebAppName string = frontend.outputs.name
output staticWebHostName string = frontend.outputs.defaultHostname
output postgresDatabaseName string = postgresDatabase.outputs.databaseName

//Put this as a TXT DNS entry on ASUID.{yourdomain.com}')
output backEndDomainVerificationId string = backend.outputs.customDomainVerificationId
