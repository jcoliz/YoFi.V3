# Nuxt Layers

This directory contains Nuxt [layers](https://nuxt.com/docs/guide/going-further/layers) used to compose the frontend application.

## How Layers Work

In Nuxt, **the layer doing the extending always wins over the layers being extended**. This means:

- A layer that extends another layer will override any conflicting values from the extended layer.
- The main application (in `FrontEnd.Nuxt/`) is itself a layer, and it auto-discovers layers placed in this `layers/` directory — no `extends` configuration is needed in `nuxt.config.ts`.

## Layer Structure

```
layers/
├── base/       # Default branding and assets (committed to main repo)
└── site/       # Site-specific overrides (gitignored; optionally populated by deployment pipeline or manually by developers)
```

### `base/` — Default Branding

Contains the default `appConfig` values and placeholder public assets used when no site layer is present. This is what developers see when running locally without site-specific configuration.

- `nuxt.config.ts` — default `appConfig` (site name, logos, description, debug logging, etc.)
- `public/` — generic placeholder favicons, icons, logos, and `site.webmanifest`

### `site/` — Site-Specific Overrides

Contains deployment-specific branding that overrides the `base` layer. This directory is **gitignored** (only a `.gitkeep` placeholder is committed) and is populated in two ways:

1. **Build pipeline** — copies the site-specific frontend configuration from the private site config repository into this directory before running `nuxt build`
2. **Local development** — use the scripts below to copy brand assets from the template or a local path

Because `site` extends `base`, the `site` layer's values win. When `site/` is empty (local development without brand assets), the `base` layer values are used as fallback — no errors, no missing assets.

## Local Development Scripts

| Script                                                                     | Description                                                                                                                       |
| -------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------- |
| [`scripts/Copy-BrandAssets.ps1`](../../scripts/Copy-BrandAssets.ps1)       | Copies site-specific frontend configuration from `.azure/site-config-template/frontend` (or any `-From` path) into `layers/site/` |
| [`scripts/Restore-BrandAssets.ps1`](../../scripts/Restore-BrandAssets.ps1) | Removes site-specific files from `layers/site/`, returning it to its original state.                                              |

## Site Configuration Repository Template

[`.azure/site-config-template/frontend/`](../../.azure/site-config-template/frontend/) contains a working example of what the private site repository's `frontend/` folder should look like. Copy this template as a starting point when setting up a new site.

## Further Reading

- [PRD-BRANDING.md](../../plans/v4/PRD-BRANDING.md) — product requirements and design rationale
- [Nuxt Layers documentation](https://nuxt.com/docs/guide/going-further/layers)
