# Production Environment

## Deployments

The production environment runs on Azure resources. See [Production Infrastructure ADR](../docs/adr/0006-production-infrastructure.md) for a discussion.

This environment can be deployed to different resource groups with different configurations. Common deployments include:

* Release. Final customer-facing long-lived deployment.
* UAT. Run on production-grade infrastructure without branding. It is intended
for scenario validation only — outsiders may access it but should not rely on it for anything
long-term.

## Composition

The ARM template here (`main.bicep`) works for all production deployments, hosted on Azure cloud infrastructure.

### Includes

* Azure App Service backend
* App Insights & Log Analytics
* Azure Static Web App
* Custom domain for backend (optional) (e.g. `api.sitename.net`)
* Custom domain for frontend (e.g. `uat.sitename.net`)
* Functional tests against deployed bits

### To come

* Branding layer (frontend site config)

### Requires

* Shared Postgres Database (separate resource group)
* Shared Key Vault (separate resource group)

## Deployment Process

Production deployments are **only** ever deployed by Azure Pipelines.

UAT deploys on alpha pre-release tags. Release excludes them:

```yaml
# uat.yaml
trigger:
  tags:
    include: ['*-alpha*.*']

# release.yaml (future)
trigger:
  tags:
    include: ['*']
    exclude: ['*-*']
```
To deploy: tag a commit with a pre-release tag and push it.

```powershell
git tag 0.0.0-alpha.0 -m "Initial Release"
git push --tags
```

## Seeding

Seeding is split across two sources:

### `src\BackEnd\appsettings.json` (checked into main repo)

- Roles: `Administrator`, `Functional Tests`

### Site config repo `config.toml`

- JWT Issuer, Audience, Lifespan
- Workspaces with roles for ad-hoc testing

> [!TODO]
> Invitations for a Functional Tests user, an Administrator, and any ad-hoc users desired, to follow.

---

## Provisioning Steps

### Pre-requisites

* A shared Azure Key Vault for storing secrets
* A shared PostgreSQL Flexible Server that is already provisioned and reachable
* The Azure DevOps pipeline service principal and the deploying user must both be configured as Entra admins on that shared PostgreSQL server, or later migration and validation steps will fail
* Local workstation firewall access must be allowed for PostgreSQL connectivity from your machine

### JWT Key in Azure Key Vault

1. Create a JWT key for the deployment.
2. Store it in Azure Key Vault. Use the Audience value matching the Jwt:Audience setting in your site configuration.

```powershell
$env:JWT_KEY = ./scripts/New-JwtKey.ps1
az keyvault secret set --vault-name <kv-name> --name "<Audience>--Jwt--Key" --value $env:JWT_KEY
```

### Create a site config repo

Create a private site config repository for the deployment. Follow the
[Site Config Template README](../infra/site-config-template/README.md) to bootstrap and populate it.
The provisioning script expects `infra/parameters.json` from that repo; the pipeline requires
`backend/config.toml` and `frontend/` from it as well.

Ensure the site config repo is checked into your personal Azure DevOps project with the name
expected by the pipeline you're targeting, e.g.

*  `Site.YoFi.UAT/Site.YoFi.UAT` for [UAT](.azure\pipelines\uat.yaml)

> [!TODO]
> Release pipeline to follow

### Functional test user password in Key Vault

Production deployments must have a user registered having the Functional Test role. Currently, we seed a user name and password in the site config repo. In the future, we should move to seeding an invitation, then claiming it after production is live.

Create a password and save it to a file locally

```powershell
.\scripts\New-Password.ps1 -OutFile out/pw0
```

The user's password must be available to the deployment pipeline, so it can run functional tests against the deployed bits. Add the password to the key vault.

```powershell
az keyvault secret set --vault-name <kv-name> --name "{Deployment}--testPword" --file out/pw0
```

Likewise, if we're seeding the test user (which is the current required state, because invitations are not implemented yet),
the backend seeder needs the password at runtime. So, we must also set the password with a key which will be found
by the backend configuration.

```powershell
az keyvault secret set --vault-name <kv-name> --name "{Deployment}--IdentitySeeder--Site--Users--0--Password" --file out/pw0
```

Double-check that the configuration key, e.g. `IdentitySeeder--Site--Users--0--Password` exactly matches the form used in your `backend/config.toml`.

Currently we use `YoFi-Release` and `YoFi-UAT` for deployment monikers.

### Provision Azure Resources without custom domains

It works best to provision the entire deployment without custom domains first. Then, set up DNS entries, and
finally re-reploy with the custom domains.

> [!NOTE]
> This environment crosses two resource groups. `ResourceGroupFE` contains only the front end static web app. `ResourceGroup` contains everything else.
> This is to make ephemeral deployments easier to manage. We can tear down the primary resource group, and leave the front end resource group still running.
> This is helpful because assigning custom domains to static web apps include some manual steps, so it's simpler to leave the front end up all the time.

Remove parameters `frontEndDomain` and `backEndDomain` from your `parameters.json` file.

Then run a complete deployment.

```powershell
.\Provision-Resources.ps1 -ResourceGroup "<resource_group>" -ResourceGroupFE "<resource_group>" -Location "<location>" -ParametersFile "<path/to/parameters.json>"
```
### Setup DNS configuration for front-end

Review the output of the provisioning script. Look for the frontend endpoint:

```text
Endpoints:
  Frontend: https://{unique}.azurestaticapps.net
```

Set a `CNAME` record in DNS settings for your domain's subdomain to that endpoint. The following steps work
best once that record successfully starts to resolve. Run `dig` and confirm that the expected frontend endpoint is returned.

```bash
dig sub.your-domain.com
```

> [!TODO]
> DNS configuration for backend will follow. For now, access the backend through it's default `web-xxx`
> name.

### Provision Azure Resources **with** custom domains

Now, add the `frontEndDomain` parameter to `parameters.json`, replacing with your own domain setup of course.
    ```
    "frontEndDomain": { "value": "sub.your-domain.com" },
    ```

Then run the provisioning script exactly as before.

### Static Web App Token in Key Vault

The deployment script will output the static web app key. Add this to the Azure Key Vault so that the deployment pipeline can use it to deploy the front end.

```powershell
az keyvault secret set --vault-name <kv-name> --name "{Deployment}--azureStaticAppApiToken" --value "<token-from-deployment-output>"
```

Currently we use `YoFi-Release` and `YoFi-UAT` for deployment monikers.

### Test connection from your local machine

```powershell
./scripts/Test-PostgresConnection.ps1 `
    -PostgresServerFqdn "<postgres_fqdn>" `
    -DatabaseName "<database_name>"
```

A successful run prints the server version and exits cleanly.

### Apply PostgreSQL Migrations

Apply migrations from your local machine to verify the migration SQL works correctly before the pipeline runs it.

Generate a migration script locally

```powershell
.\scripts\Export-PostgresMigration.ps1
```

This will generate a Migration SQL script '.\out\postgres-migration.sql'

Next, we will apply it to the remote server

```powershell
.\scripts\Apply-PostgresMigration.ps1 `
    -PostgresServerFqdn "<postgres_fqdn>" `
    -DatabaseName "<database_name>" `
    -MigrationSqlPath .\out\postgres-migration.sql
```

### Grant DML access to App Service

Grant DML-only access to the newly-deployed App Service managed identity. This is only needed after the first provisioning.

```powershell
.\scripts\Grant-AppServiceRole.ps1 -ResourceGroup <resource_group> `
    -WebAppName <web_name> `
    -PostgresServerFqdn <postgres_fqdn> `
    -DatabaseName <database_name>
```

### Create Azure Pipeline

In Azure Pipelines, create a new pipeline using the [UAT](../.azure/pipelines/uat.yaml)
pipeline definition. Set these pipeline variables:

| Variable | Description | Where Found |
|----------|-------------|-------------|
| `azureServiceConnectionName` | Service connection to use for deployment | Pipeline settings > service connections |
| `keyVaultName` | Name of the Azure Key Vault holding environment secrets | Site config infra/parameters.json |
| `postgresServerFqdn` | Azure PostgreSQL server FQDN | Site config infra/parameters.json |
| `postgresDatabaseName` | Azure PostgreSQL database name | Site config infra/parameters.json |
| `azureAppServiceName` | App Service name (just the `web-xxx` fragment) | Deployment script outputs |
| `azureAppServiceUrl` | Full URL of the backend API | Deployment script outputs |
| `appInsightsConnectionString` | Application Insights connection string | Deployment script outputs |
| `azureFrontEndUrl` | Location of deployed frontend | Deployment script outputs |

### Deploy the pipeline

To deploy to UAT:

```powershell
git tag 0.0.0-alpha.0 -m "Initial Release"
git push --tags
```
