# Site Configuration Template

This directory is the **bootstrappable starting point** for a private site config repository.
A site config repo holds everything needed to configure one specific deployment of this application —
frontend branding, backend config, and infrastructure parameters — while keeping those values out of
the main open-source repository.

## The four-domain split

Site configuration is divided across four sources, each serving a distinct purpose:

| Domain | File(s) | Applied via | Contains |
|--------|---------|-------------|----------|
| **Frontend** | `frontend/` | Copied to `FrontEnd.Nuxt/layers/site/` before Nuxt build | Site name, logos, favicons, Open Graph tags, `appConfig` overrides |
| **Backend** | `backend/config.toml` | Baked into deployment artifact; loaded by `Program.cs` via `AddTomlFile` | JWT issuer/audience, seeded users/roles/lists/entitlements, Swagger toggle |
| **Infrastructure** | `infra/parameters.json` | Fed to `Provision-Resources.ps1` → Bicep | Azure region, database name, Entra admins, Key Vault reference, custom domain |
| **Secrets** | *(not in this repo)* | Read at runtime from Azure Key Vault via Managed Identity | JWT signing key, user passwords |

> [!WARNING]
> **Never put secrets in this repo.** JWT keys and passwords belong in Azure Key Vault only.
> See the Key Vault section below for the naming convention.

---

## Bootstrap: creating a new site config repo

1. **Create a private repository** (e.g., in Azure DevOps or GitHub).

2. **Copy this template** into the root of the new repo:

   ```powershell
   # From the main ListsWebApp repo root:
   Copy-Item .azure/site-config-template/* <path-to-your-new-repo>/ -Recurse
   ```

3. **Commit the placeholder content** as the initial commit so you have a clean baseline.

4. **Replace placeholder values** step by step:
   - `frontend/nuxt.config.ts` — update `appConfig` keys (name, description, siteUrl, images)
   - `frontend/public/` — replace placeholder images with real brand assets
   - `backend/config.toml` — update JWT issuer/audience, seeded users, lists, entitlements
   - `infra/parameters.json` — update Azure region, database name, Entra admins, Key Vault, custom domain

5. **Configure the Azure DevOps pipeline** with two variables pointing at this repo:

   | Pipeline Variable | Purpose | Example |
   |-------------------|---------|---------|
   | `siteConfigRepo` | URL of this private site config repo | `https://dev.azure.com/org/project/_git/site-config-mysite` |
   | `siteConfigServiceConnection` | ADO service connection with read access to this repo | `sc-site-config-mysite` |

6. **Populate Key Vault secrets** (see [Key Vault](#key-vault-secrets) below).

---

## Front End configuration (`frontend/`)

The `frontend/` folder is a [Nuxt Layer](https://nuxt.com/docs/guide/going-further/layers) that
overrides the base layer at `FrontEnd.Nuxt/layers/base/`. The pipeline copies it to
`FrontEnd.Nuxt/layers/site/` before the Nuxt build runs.

### `frontend/nuxt.config.ts`

Update the `appConfig` keys for your site:

| Key | Description | Example |
|-----|-------------|---------|
| `name` | Site display name | `'My Lists App'` |
| `description` | Site description (used in meta tags) | `'My personal lists app'` |
| `ogImage` | Open Graph image path (relative to `public/`) | `'/og-image.png'` |
| `debugLogging.minimumLevel` | Log level for production | `'info'` (use `'debug'` only for dev/UAT) |

Support for these will be added in the future:

| Key | Description | Example |
|-----|-------------|---------|
| `logo` | Path to 24×24 in-app logo (relative to `public/`) | `'/brand-24.png'` |
| `logoLarge` | Path to 96×96 in-app logo (relative to `public/`) | `'/brand-96.png'` |
| `siteUrl` | Canonical site URL (used in Open Graph tags) | `'https://www.mysite.com'` |

### `frontend/public/` — brand assets

Replace the placeholder images with your real brand assets:

| File | Size | Purpose |
|------|------|---------|
| `favicon.ico` | multi-size | Browser tab favicon |

Support for these will be added in the future:

| File | Size | Purpose |
|------|------|---------|
| `brand-24.png` | 24×24 | In-app logo (sidebar, header) |
| `brand-96.png` | 96×96 | In-app logo large variant |
| `favicon-16x16.png` | 16×16 | Browser tab favicon |
| `favicon-32x32.png` | 32×32 | Browser tab favicon |
| `apple-touch-icon.png` | 180×180 | iOS home screen icon |
| `android-chrome-192x192.png` | 192×192 | Android home screen icon |
| `android-chrome-512x512.png` | 512×512 | Android splash screen icon |
| `og-image.png` | 1200×630 | Open Graph / social share image |
| `site.webmanifest` | — | Web app manifest (update `name`, `short_name`) |

**Workflow tips:**

- Design an SVG icon, then use [favicon.io SVG converter](https://favicon.io/svg-favicon/) to generate the favicon set.
- Remove all padding from `brand-24.png` and `brand-96.png` — the app handles its own padding.
- The placeholder assets use the [Check All](https://icons8.com/icon/114321/check-all) icon by [Icons8](https://icons8.com). Do not ship without replacing them.

**Local development:** Use the scripts in the main repo's [`scripts/`](../../scripts/) directory:

| Script | Description |
|--------|-------------|
| [`Copy-BrandAssets.ps1`](../../scripts/Copy-BrandAssets.ps1) | Copies `frontend/` into `FrontEnd.Nuxt/layers/site/` |
| [`Restore-BrandAssets.ps1`](../../scripts/Restore-BrandAssets.ps1) | Removes locally copied brand assets |

---

## Back End Config (`backend/config.toml`)

The `config.toml` file holds non-secret, environment-specific settings. It is baked into the
deployment artifact at build time by the `copy-config.yaml` pipeline step, then loaded at
runtime by `Program.cs` via `AddTomlFile`.

> [!NOTE]
> Config changes require a rebuild and redeploy. This is intentional — all config changes
> go through the CI/CD pipeline with version control and audit trail.

### Settings reference

| Setting | Description | UAT example | Prod example |
|---------|-------------|-------------|--------------|
| `Startup.EnableSwaggerUi` | Show Swagger UI | `true` | `false` |
| `Jwt.Issuer` | JWT issuer claim | `"ListsWebApp.UAT"` | `"ListsWebApp"` |
| `Jwt.Audience` | JWT audience claim — also used to derive Key Vault secret prefix | `"ListsWebApp.UAT"` | `"ListsWebApp"` |
| `Jwt.Lifespan` | Access token lifetime | `"00:05:00"` | `"00:15:00"` |
| `[[IdentitySeeder.Site.Roles]]` | Additional roles to seed (Name, Id) | — | — |
| `[[IdentitySeeder.Site.Users]]` | Users to seed (Name, Email, Roles) | Test users | Real seeded users (if any) |
| `[[IdentitySeeder.Site.Tenants]]` | Workspaces to seed (Key, Name, Description, OwnerName) | Test workspaces | Real seeded workspaces (if any) |
| `[[IdentitySeeder.Site.TenantRoles]]` | Workspace roles to seed (Key, UserName, Role) | Test entitlements | Real entitlements (if any) |

---

## Infrastructure Configuration (`infra/parameters.json`)

The `parameters.json` file is fed to `Provision-Resources.ps1` → Bicep when an operator
provisions Azure resources for this site. It is **not** used by the CI/CD pipeline directly —
infrastructure provisioning is a manual step run from a local clone of this repo.

### Parameters reference

| Parameter | Required | Description | Example |
|-----------|----------|-------------|---------|
| `staticWebAppLocation` | Yes | Azure region for Static Web App | `"westus2"` |
| `databaseName` | Yes | PostgreSQL database name | `"listswebapp"` |
| `entraAdmins` | Yes | Entra principals granted PostgreSQL admin access (include the ADO service principal so the pipeline can run migrations) | see template |
| `keyVaultName` | Yes | Name of the shared Key Vault resource | `"kv-mykeyvault"` |
| `keyVaultGroup` | Yes | Resource group containing the shared Key Vault | `"rg-central"` |
| `customDomain` | Yes | Custom domain for the Static Web App frontend | `"www.mysite.com"` |
| `location` | No | Azure region for all other resources; defaults to resource group location | `"westus2"` |
| `suffix` | No | Unique suffix appended to resource names; auto-generated if omitted | — |

### Provisioning

Run from a local clone of this site config repo:

```powershell
.\scripts\Provision-Resources.ps1 `
    -ResourceGroup "<resource_group>" `
    -ResourceGroupFE "<resource_group_fe>" `
    -Location "<location>" `
    -StaticWebAppLocation "<static_webapp_region>" `
    -ParametersFile "<path/to/this/repo>/infra/parameters.json"
```

See the [production deployment README](./README.md) for more details.

---

## Directory structure

```text
site-config-repo/              ← your private repo (bootstrapped from this template)
├── README.md                  ← this file
├── frontend/                     ← Nuxt layer: copied to FrontEnd.Nuxt/layers/site/ at build time
│   ├── nuxt.config.ts         ← appConfig overrides (name, logos, siteUrl, logging)
│   └── public/                ← brand assets (favicons, logos, og-image, webmanifest)
├── backend/
│   └── config.toml            ← environment config (JWT, seeded users/lists/entitlements)
├── infra/
│   └── parameters.json        ← infrastructure parameters (region, database, Key Vault, domain)
```
