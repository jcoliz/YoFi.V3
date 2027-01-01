# Contributing to YoFi.V3

## Development Setup

### Prerequisites

- .NET 10.0 SDK
- Node.js 24+ with pnpm
- Visual Studio 2022 or VS Code with recommended extensions
- Docker Desktop or Docker Engine, running for Aspire, integration tests, and container workflows

### Quick Start (Recommended)

For first-time setup, use the automated development setup script:

```powershell
git clone --recurse-submodules https://github.com/jcoliz/YoFi.V3.git
cd YoFi.V3
.\scripts\Setup-Development.ps1
```

This script will:
- Verify all required tools are installed (.NET 10 SDK, Node.js 24+, pnpm, Docker)
- Restore .NET dependencies
- Install frontend npm packages
- Build the solution
- Run tests to verify your setup is working correctly

After setup completes, start the development environment:

```powershell
.\scripts\Start-LocalDev.ps1
```

## Interactive API reference

Controller operation titles in the OpenAPI document start with the action method
name, followed by its XML summary. Scalar displays these titles in its navigation.

Open `/scalar/v1` on the backend, select **ScalarLogin** in **Authentication**,
enter an existing YoFi username and password, and click **Authorize**. Scalar
uses the token automatically for protected requests. The **Bearer** scheme
remains available if you prefer to paste an existing JWT.

After signing in, use **Refresh** in Scalar's authentication panel to obtain a new
access token without re-entering your password. Refresh tokens rotate: each refresh
replaces the previous refresh token, which can no longer be used. If the refresh
token expires or is revoked, authorize again.

The reference uses `POST /api/auth/token`, a form-encoded adapter supporting
`password` and `refresh_token` grants. It delegates to the existing login and
refresh implementations; the JSON `POST /api/auth/login` and
`POST /api/auth/refresh` APIs are unchanged. The adapter returns `access_token`,
`token_type`, and `refresh_token`; it is not a general-purpose OAuth authorization
server and does not support clients or scopes.

Scalar persists authentication, including the longer-lived refresh token, in this
browser's local storage across reloads.
Use development accounts, avoid shared browsers, and clear the authentication
when finished. Clearing Scalar's stored credentials does not revoke an issued
JWT. Do not pre-fill real credentials in the server configuration.

## Architecture

See [Architecture Decision Records](adr/README.md) for key design decisions.

This project follows Clean Architecture with clear separation:
- **Entities** - Pure data models (no logic)
- **Application** - Business logic organized as Features
- **Controllers** - Thin HTTP layer (pass-through to Application)
- **BackEnd** - Host project for the API
- **FrontEnd.Nuxt** - Vue/Nuxt SPA

## Coding Standards

### C# (.NET)

- Follow [Microsoft C# Coding Conventions](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions)
- Use nullable reference types (`<Nullable>enable</Nullable>`)
- Prefer modern C# features (records, pattern matching, etc.)
- Keep controllers thin - business logic goes in Application Features

### TypeScript/Vue

- Use TypeScript for all code
- Follow Vue 3 Composition API patterns
- Use Nuxt auto-imports (avoid manual imports)
- Keep components small and focused
- Fix all linter warnings
- Follow all prettier formatting guidelines

### Dependency Management

- .NET NuGet package versions are managed centrally in [`Directory.Packages.props`](../Directory.Packages.props). Keep `PackageReference` entries in project files versionless and update package versions in that file.
- The `jcoliz.FunctionalTests` Git submodule manages its NuGet versions independently.
- Frontend dependencies remain declared in `src/FrontEnd.Nuxt/package.json` and locked by `pnpm-lock.yaml`.

## Testing

- Write unit tests for all Application Features
- Write application integrations tests when Application Features affect the data layer
- Unit Tests live in `tests/Unit/`
- Run tests: `.\scripts\Run-Tests.ps1` for unit and frontend tests. Use `-Integration` to run all integration tests, or `-Application`, `-Data`, or `-Controller` to run one integration suite. Use `-Settings <path>` to pass a .runsettings file to the selected .NET test suites; relative paths are resolved from the invocation directory.
- Integration tests use PostgreSQL Testcontainers with isolated databases and real EF migrations. The script checks Docker before running any selected suites; application containers are not required.
- Aim for high coverage of business logic

## Pull Request Process

1. Create a feature branch from `main`
2. Make your changes with clear, atomic commits following our [Commit Conventions](COMMIT-CONVENTIONS.md)
3. Ensure all tests pass
4. Update documentation if needed
5. Create PR with clear description
6. Wait for CI checks to pass

## AI-Assisted Contributions

Using AI tools to help write code, tests, or documentation is welcome. However, every pull request must have a human author who takes full responsibility for the contribution.

- **Understand your code**: You must be able to explain the architectural and implementation decisions in your PR during code review.
- **No autonomous PRs**: Unsupervised PRs opened directly by AI agents or bots will be closed.
- **Keep it reviewable**: AI makes it easy to generate large diffs. Keep PRs small, focused, and thoroughly tested before submitting.

## Code Review Guidelines

- Be respectful and constructive
- Focus on code quality, not personal preferences
- Explain the "why" behind suggestions
- Approve when satisfied, or request changes with specific feedback
