# Implementation Workflow

**Purpose:** Systematic approach for implementing PRD stories from planning through merge and confirmation.

**Target audience:** Any agent (or human) executing or coordinating implementation work. The primary
responsibility for development remains with the human developer; agents execute the parts they are able
to and report the rest.

**Philosophy:** Incremental progress in phases, with **user-controlled commits after each phase**. Always
run the relevant tests after changes. Never claim a step was done without direct evidence.

---

## Agent Ground Rules

1. **Do what you can, report what you cannot.** If you lack access to Azure DevOps, cannot create a branch,
   or cannot commit, say so and continue with the parts you can perform. Draft the branch name or commit
   message and ask the user to perform the action. Never imply a branch, commit, or work-item change
   happened unless you have direct evidence.
2. **The user commits.** After each phase, present a summary and a drafted commit message (under 100 words,
   following [`docs/COMMIT-CONVENTIONS.md`](../COMMIT-CONVENTIONS.md)), then wait for the user to commit
   before starting the next phase. Do not commit directly.
3. **Read before writing.** Each phase names the documents to read first. Read them. Do not design or
   implement from memory of what the code "probably" looks like; open the neighboring implementation.
4. **Implement only what the current phase and scenario require.** Diff only the files needed for this
   phase's exit criterion. If implementation reveals a gap, raise it or update and re-approve the design;
   do not invent scope or pre-build for later scenarios.
5. **Use the application containers safely.** Never stop or tear down containers. Follow
   [`AGENTS.md`](../../AGENTS.md) and refresh containers only through the project's scripts.

---

## Phases and Exit Criteria

Feature development goes through these phases. Not every feature touches every layer, but when it does,
this is the order. A phase is not complete until its exit criterion is met and the output is committed.

| # | Phase | Exit criterion |
| --- | --- | --- |
| 1 | Planning | Work item Active, branch created, PRD and Design both `status: Approved`, scope agreed |
| 2 | Entities | Domain model compiles in `src/Entities` |
| 3 | Data & Migrations | DbContext configured, migration generated and reviewed, data integration tests from the design pass |
| 4 | Application Features & Unit Tests | Features implemented, unit tests pass, code coverage and complexity meets standard |
| 5 | Application Integration Tests | Tests listed in the design pass against the real database |
| 6 | Controllers & API | Endpoints implemented, auth rules validated, controller integration tests pass |
| 7 | Back End Validation | Existing functional tests still pass against the new backend with the unchanged frontend |
| 8 | Front End | TypeScript client regenerated; UI implemented with `data-test-id`s from the design; format, lint, typecheck, and component tests pass |
| 9 | Functional Tests | Each scenario from the design passes individually against the containers |
| 10 | Merge & Confirm | Branch merged to `main`, CI passes, documents and work item updated |

Commit scope and message format follow [`docs/COMMIT-CONVENTIONS.md`](../COMMIT-CONVENTIONS.md).

---

## Testing Gate

Use [`docs/TESTING-STRATEGY.md`](../TESTING-STRATEGY.md) for test selection and ownership, and use
[`scripts/Run-Tests.ps1`](../../scripts/Run-Tests.ps1) for execution. The design identifies which test
layers are required for a feature; run the phase-specific gate before advancing.

Never run `dotnet test` at the solution root. Integration and functional test requirements are owned by
their project READMEs and scripts, not repeated in this workflow.

---

## Reference Implementations

Use these as the pattern for new code. Open and read them; do not rely on memory.

**Backend:**

- Transaction CRUD: [`TransactionsController.cs`](../../src/Controllers/TransactionsController.cs), [`TransactionsFeature.cs`](../../src/Application/Features/TransactionsFeature.cs)
- Tenancy: [`BaseTenantModel.cs`](../../src/Entities/Models/BaseTenantModel.cs)
- Logging: [`docs/LOGGING-POLICY.md`](../LOGGING-POLICY.md)
- Validation: [`docs/VALIDATION-POLICY.md`](../VALIDATION-POLICY.md)

**Testing:**

- Application Integration: [`TransactionsFeatureTests.cs`](../../tests/Integration.Application/TransactionsFeatureTests.cs) and [`tests/Integration.Application/README.md`](../../tests/Integration.Application/README.md)
- Data Integration: [`TransactionTests.cs`](../../tests/Integration.Data/TransactionTests.cs) and [`tests/Integration.Data/README.md`](../../tests/Integration.Data/README.md)
- Controller Integration: [`TransactionsControllerTests.cs`](../../tests/Integration.Controller/TransactionsControllerTests.cs)
- Frontend Component: [`src/FrontEnd.Nuxt/tests/README.md`](../../src/FrontEnd.Nuxt/tests/README.md)
- Functional: [`tests/Functional/README.md`](../../tests/Functional/README.md)

**Frontend:**

- Pages: [`transactions.vue`](../../src/FrontEnd.Nuxt/app/pages/transactions.vue)
- Rules: [`src/FrontEnd.Nuxt/.roorules`](../../src/FrontEnd.Nuxt/.roorules)

---

## Phase 1: Planning

**Read first:** [`docs/ARCHITECTURE.md`](../ARCHITECTURE.md), the ADRs in [`docs/adr`](../adr/README.md),
[`PRD-GUIDANCE.md`](PRD-GUIDANCE.md), [`DESIGN-TEMPLATE.md`](DESIGN-TEMPLATE.md).

### 1.1 Work item and branch

- [ ] Identify the ADO work item (Feature, Story, or Scenario) in the
      [YoFiV3 project](https://dev.azure.com/jcoliz/YoFiV3). Create one if it does not exist.
- [ ] Set the work item to **Active**. If you cannot, ask the user to do it.
- [ ] Create a branch named `{type}/{number}-{slug}`, for example `story/2225-transaction-splits`.
      `{type}` is `feature`, `story`, `scenario`, or `bug`. If you cannot create the branch, draft the
      name and ask the user.

### 1.2 Document conventions

- [ ] Documents are named `{DOC-TYPE}-{SLUG}.md`, for example `PRD-PAYEE-RULES.md`,
      `DESIGN-PAYEE-RULES.md`, and live in `docs/wip/{feature-area}/`.
- [ ] Every document that corresponds to an ADO item records that item in its YAML front matter (`ado:`).
- [ ] When multiple documents exist for one feature, each links to the others in its front matter
      (`prd_document:`, `design_document:`).
- [ ] Metadata goes in YAML front matter only, never in the document body.
- [ ] Check documents in each time they change status. Iterate each document to `Approved` before
      starting the next, and before leaving Planning.

### 1.3 PRD

- [ ] Locate the PRD in `docs/wip/{feature-area}/`. If none exists, create one from
      [`PRD-TEMPLATE.md`](PRD-TEMPLATE.md).
- [ ] Confirm the PRD is `status: Approved`.
- [ ] Agree with the user exactly which stories or scenarios are in scope for this pass. PRDs are often
      implemented in stages.

### 1.4 Design

- [ ] Locate the design document in the same directory as the PRD, or create one from
      [`DESIGN-TEMPLATE.md`](DESIGN-TEMPLATE.md). Follow the template's author instructions exactly:
      every section present, no "work remaining" lists, open questions resolved, Gherkin written,
      `data-test-id` table complete.
- [ ] Confirm the design is `status: Approved` and the PRD links to it.
- [ ] The design is the contract for every phase below. If implementation reveals a gap, update the
      design and get it re-approved rather than improvising.

**No commit of code for this phase.** Commit documents as they change status:
`docs([feature-slug]): add design for [stories]`.

---

## Phase 2: Entities

**Read first:** the Entities section of the design and the neighboring entity patterns in
[`src/Entities/`](../../src/Entities/).

- [ ] Implement entity changes in `src/Entities` exactly as specified in the design.
- [ ] Follow the repository rules for public documentation and validation.
- [ ] Build: `dotnet build src/Entities`
- [ ] Run unit tests: `.\scripts\Run-Tests.ps1 -Unit`. Iterate until passing.

**Commit:** `feat([feature-slug]): add [EntityName] entity`

Skip this phase if the design states no entity changes.

---

## Phase 3: Data & Migrations

**Read first:** the Data and Data Integration Tests sections of the design;
[`tests/Integration.Data/README.md`](../../tests/Integration.Data/README.md).

### 3.1 Configuration and migration

- [ ] Add `DbSet`s and `OnModelCreating` configuration (indexes, foreign keys, delete behavior,
      conversions) in the PostgreSQL data project under `src/Data/`, exactly as designed.
- [ ] Add or change `IDataProvider` capabilities only if the design calls for them.
- [ ] Build: `dotnet build`
- [ ] Create the migration: `.\scripts\Add-Migration.ps1 -Name "<MigrationNameFromDesign>"`
- [ ] Review the generated migration: confirm it matches the intended schema change and nothing else.

### 3.2 Data integration tests

- [ ] Implement every test listed in the design's Data Integration Tests section, in
      `tests/Integration.Data/`, using Given/When/Then comments.
- [ ] Run: `.\scripts\Run-Tests.ps1 -Integration -Filter "FullyQualifiedName~<Fixture>"`
- [ ] Iterate until all pass.

**Commits:** `feat([feature-slug]): add [EntityName] EF Core configuration` then
`tests(data): add [EntityName] data tests`

Skip this phase if the design states no data changes.

---

## Phase 4: Application Features & Unit Tests

**Read first:** the Application Features section of the design, the reference implementation in
[`TransactionsFeature.cs`](../../src/Application/Features/TransactionsFeature.cs), and
[`docs/VALIDATION-POLICY.md`](../VALIDATION-POLICY.md).

- [ ] Implement the DTOs, validators, exceptions, and Feature methods specified by the design.
- [ ] Apply [`AGENTS.md`](../../AGENTS.md) and the applicable `.roorules` policies for this layer.
- [ ] Build: `dotnet build src/Backend`
- [ ] Write unit tests in `tests/Unit/` covering normal, boundary, and error paths for logic that does
      not require a database. Update existing unit tests affected by signature changes.
- [ ] Run: `.\scripts\Run-Tests.ps1 -Unit`; iterate until all pass.
- [ ] Run: `.\scripts\Check-CodeCoverage.ps1`; resolve any reported coverage gaps.
- [ ] Run: `.\scripts\Check-CodeCoverage.ps1`; resolve risk hot-spot gaps. Do this **after** code coverage meets the standard.

**Commits:** `feat([feature-slug]): implement application layer`. If unit tests are written separately, they can be committed with
`tests(unit): add [feature-slulg] validation and logic tests`. If they're all together, include them with the `feat` commit.

---

## Phase 5: Application Integration Tests

**Read first:** the Application Integration Tests section of the design;
[`tests/Integration.Application/README.md`](../../tests/Integration.Application/README.md).

- [ ] Implement every test listed in the design, in `tests/Integration.Application/`, extending the
      fixture the design names. Use `FeatureTestBase` and Given/When/Then comments.
- [ ] Run: `.\scripts\Run-Tests.ps1 -Application -Filter "FullyQualifiedName~<Fixture>"`
- [ ] Iterate until all pass, then run the whole project once: `.\scripts\Run-Tests.ps1 -Application`

**Commit:** `tests(application): add tests for [feature-slug]`

**Checkpoint:** core business logic is verified against the database before any HTTP or UI work.

---

## Phase 6: Controllers

**Read first:** the Controllers section of the design;
[`TransactionsController.cs`](../../src/Controllers/TransactionsController.cs);
[`docs/LOGGING-POLICY.md`](../LOGGING-POLICY.md).

Do **not** regenerate the TypeScript API client in this phase. Regenerating it changes
[`apiclient.ts`](../../src/FrontEnd.Nuxt/app/utils/apiclient.ts), which is frontend code and may require
frontend changes to compile. That happens in Phase 8, after Phase 7 has proven the new backend works with
the unchanged frontend.

### 6.1 Endpoints

- [ ] Implement each endpoint with the route, tenant role, request/response types, and
      `[ProducesResponseType]` attributes from the design. Keep controllers thin: delegate to the Feature.
- [ ] Implement API logging according to [`docs/LOGGING-POLICY.md`](../LOGGING-POLICY.md).
- [ ] Add middleware, filters, authorization policies, or exception-to-status mappings if the design
      lists them.
- [ ] Follow the repository documentation rules for public controller and action members.
- [ ] Preserve backward compatibility with the currently deployed frontend. Any breaking change must
      already be itemized in the design.
- [ ] Build: `dotnet build src/Backend`. Iterate until passing.

### 6.2 Controller integration tests

- [ ] Add tests in `tests/Integration.Controller/` for the tests identified in the design. Typically, success, 400 validation,
      404 not-in-tenant, unauthorized, forbidden role, and tenant isolation.
- [ ] Run: `.\scripts\Run-Tests.ps1 -Controller -Filter "FullyQualifiedName~<Fixture>"`
- [ ] Iterate until all pass.

**Commits:** `feat([feature-slug]): add API endpoints` then
`tests(controller): add [feature-slug] API contract tests`

---

## Phase 7: Back End Validation

The backend deploys before the frontend, so the previous frontend must keep working against the new
backend. Verify this before starting UI work. At this point the frontend, including `apiclient.ts`, is
unchanged from `main`, which is exactly the production condition being simulated.

- [ ] Rebuild and start the containers: `.\scripts\Refresh-Container.ps1`
- [ ] Run the existing functional suite: `.\scripts\Run-Tests.ps1 -Functional`
- [ ] If anything fails, fix the backend (not the tests) until the existing suite is green.
- [ ] Do not stop the containers.

**Commit (only if fixes were needed):** `fix([feature-slug]): preserve compatibility with current frontend`

---

## Phase 8A: API client

Run from the repository root.

- [ ] Regenerate the TypeScript client: `pwsh -File ./scripts/Generate-ApiClient.ps1`
- [ ] Verify the new methods and DTOs named in the design's Controllers section appear in
      [`apiclient.ts`](../../src/FrontEnd.Nuxt/app/utils/apiclient.ts). Never hand-edit this file.
- [ ] Confirm the only generated-file change in `git diff` is `apiclient.ts`.
- [ ] From `src/FrontEnd.Nuxt/`, run `pnpm typecheck`. Fix any existing frontend code broken by the
      regenerated client (renamed methods, changed DTO shapes) before adding new UI.
- [ ] The same script also refreshes `tests/Functional/Infrastructure/TestControl/openapi-test-control.json`;
      the C# Test Control client regenerates from it when `tests/Functional` builds.

**Commit:** `build(api): regenerate API client for [feature-slug]`

## Phase 8B: Front End

**Read first:** the Front End and Component Tests sections of the design;
[`src/FrontEnd.Nuxt/.roorules`](../../src/FrontEnd.Nuxt/.roorules);
[`tests/Functional/docs/frontend-contract.md`](../../tests/Functional/docs/frontend-contract.md);
[`src/FrontEnd.Nuxt/tests/README.md`](../../src/FrontEnd.Nuxt/tests/README.md); the API Client
Generation pattern in [`.roorules`](../../.roorules).

- [ ] Work in `src/FrontEnd.Nuxt/`.
- [ ] Implement the pages, components, composables, stores, and utils named in the design, with the
      documented props and emits.
- [ ] For every component under `app/components`, derive its Nuxt auto-import name from the complete
      relative path and use that name in the template. Do not use only the filename for nested components.
- [ ] Prefer small components. Extract discrete sections into components even when used once.
- [ ] Apply **every** `data-test-id` from the design's Test IDs table, exactly as named. Add
      `data-test-id` to every interactive element and every element whose content changes materially
      from user action. Follow the frontend contract (naming, uniqueness, page-root-id, readiness).
- [ ] Handle loading, empty, success, and each error status the design lists.
- [ ] Add JSDoc to new or changed files.
- [ ] Verify phase completeness by running `.\scripts\Verify-Implementation.ps1 -Phase FrontEnd`

## Phase 8C: Component tests

- [ ] Implement only the tests listed in the design's Component Tests section in `src/FrontEnd.Nuxt/tests/`.
      Test behavior contracts, not markup.
- [ ] Iterate until `pnpm test:components` passes cleanly. Do this before moving onto final checks
- [ ] Verify phase completeness by running `.\scripts\Verify-Implementation.ps1 -Phase FrontEnd`

**Commits:** `feat([feature-slug]): implement UI` then `tests(frontend): add [feature-slug] component tests`

---

## Phase 9: Functional Tests

**Read first, before any functional test work:** [`tests/Functional/README.md`](../../tests/Functional/README.md)
and every guide it links, especially
[`WRITING-TESTS.md`](../../tests/Functional/docs/WRITING-TESTS.md),
[`writing-features.md`](../../tests/Functional/docs/writing-features.md),
[`writing-steps.md`](../../tests/Functional/docs/writing-steps.md),
[`writing-pages.md`](../../tests/Functional/docs/writing-pages.md), and
[`TEST-CONTROLS.md`](../../tests/Functional/docs/TEST-CONTROLS.md).
Also read the Functional Tests section of the design, which contains the Gherkin scenarios to implement
in priority order.

### 9.1 Environment

- [ ] Confirm the containers are running the current frontend (Phase 8C refreshed them). If anything
      has changed since, run `.\scripts\Refresh-Container.ps1` again. Agents may run this at any time
      without asking; run it after every backend or frontend change.
- [ ] Run the existing functional suite once: `.\scripts\Run-Tests.ps1 -Functional`. Fix any regression
      caused by the new frontend before adding scenarios.
- [ ] Never run `Stop-Container.ps1` or a compose-down command.

### 9.2 One scenario at a time

Work through the design's scenarios in priority order. For each scenario, implement, pass, present a
commit, and wait for the user before starting the next one.

- [ ] Copy the scenario's Gherkin from the design into the appropriate file in `tests/Functional/Features/`.
      Keep all `When` steps before `Then` steps. Reuse step wording from the Step Catalog
      (`tests/Functional/bin/Debug/net10.0/YoFi.V3.Tests.Functional.StepCatalog.md`).
- [ ] Build the test project: `dotnet build tests/Functional`. Watch the output for warnings about
      unbound steps; those are the step definitions you need.
- [ ] Implement **only** the step definitions, page/component object members, and Test Control
      endpoints this scenario needs. Do not pre-build steps or page objects for later scenarios.
- [ ] If a Test Control endpoint was added to
      [`TestControlController.cs`](../../src/Controllers/TestControlController.cs):
      1. From the repository root, run `pwsh -File ./scripts/Generate-ApiClient.ps1`. This refreshes
         `tests/Functional/Infrastructure/TestControl/openapi-test-control.json` (and `apiclient.ts`).
      2. Rebuild `tests/Functional`; the MSBuild target regenerates the C# Test Control client from that
         spec.
      3. Refresh the containers so the backend serves the new endpoint: `.\scripts\Refresh-Container.ps1`
- [ ] Run only this scenario:
      `.\scripts\Run-Tests.ps1 -Functional -Filter "FullyQualifiedName~<GeneratedScenarioName>"`
      The generated name is in `tests/Functional/obj/GeneratedFiles/.../<Feature>.feature.g.cs`.
- [ ] Iterate until this scenario passes. It is not necessary to re-run the full fixture or suite after
      every scenario.
- [ ] Present the commit message and wait for the user.

**Commit per scenario:** present a drafted commit message following
[`docs/COMMIT-CONVENTIONS.md`](../COMMIT-CONVENTIONS.md), including the scenario name and progress, then
wait for the user.

### 9.3 Full suite

After the last scenario:

- [ ] Run the complete functional suite against the containers: `.\scripts\Run-Tests.ps1 -Functional`
- [ ] Fix any failures. Do not proceed to merge with a red suite.

---

## Phase 10: Merge & Confirm

### 10.1 Documentation

- [ ] Confirm the build reports no documentation-policy violations.
- [ ] Update README files if a new pattern was introduced (frontend, test projects, scripts).
- [ ] Add an ADR in [`docs/adr`](../adr/README.md) if the design introduced a significant architectural
      decision.
- [ ] Run the full non-functional suite once more: `.\scripts\Run-Tests.ps1 -Unit -Integration -FrontEnd`

**Commit:** `docs([feature-slug]): update documentation`

### 10.2 Merge

Use the repository's approved merge path, whether that is a pull request or a direct merge. Perform
merge, push, and CI operations only when the current harness supports them and is authorized to do so.
Do not bypass required reviews or branch protections.

- [ ] Confirm the required phase checks pass and all intended changes are committed.
- [ ] Merge the feature branch to `main` through the repository's approved process.
- [ ] Confirm the Azure Pipelines CI run ([`.azure/pipelines/ci.yaml`](../../.azure/pipelines/ci.yaml))
      for the merged changes succeeds before marking the work implemented.
- [ ] If an action is unavailable or unauthorized, do not claim it is complete. Hand off the current
      branch and commit, completed checks and CI status, and the specific next action for the user.

### 10.3 Status updates

Document lifecycle: `Draft -> In Review -> Approved -> Implemented`.
ADO lifecycle: `New -> Active -> Resolved -> Closed`.

After the merge is on `main` and its CI is green:

- [ ] PRD: check off the acceptance criteria that were implemented. If every story in the PRD is done,
      set `status: Implemented`; otherwise leave it `Approved` and note which stories remain.
- [ ] Design: set `status: Implemented`.
- [ ] Update [`docs/PRODUCT-ROADMAP.md`](../PRODUCT-ROADMAP.md).
- [ ] Move the ADO work item from **Active** to **Resolved**. If the harness cannot perform or verify
      this transition, report the current state and hand off the requested transition.

**Commit:** `docs([feature-slug]): mark [stories] implemented`

### 10.4 Validation

Performed by a human after deployment to a cloud environment (UAT or Release). Features may be
validated individually or batched per deployment.

- [ ] Manually validate the feature in the deployed environment.
- [ ] After validation, move the ADO work item from **Resolved** to **Closed**. If the harness cannot
      perform or verify this transition, report the current state and hand off the requested transition.
- [ ] Documents stay `Implemented`; there is no "Closed" document status.

---

## Common Issues

**Tests fail after data layer changes:** check `OnModelCreating` configuration, confirm the migration was
generated and applied, look for tenant isolation violations.

**Functional tests cannot find elements:** confirm the containers were refreshed after the last frontend
change; compare page-object selectors with the design's Test IDs table; use deterministic waits, never
fixed delays.

**Gherkin steps report as unbound at build time:** the step wording does not match any definition. Check
the Step Catalog for the existing phrase, or implement the definition.

**API client missing new endpoints:** rebuild `src/WireApiHost` or rerun `Generate-ApiClient.ps1`; verify
`[HttpGet]`/`[HttpPost]` and `[ProducesResponseType]` attributes on the action.

**Authorization tests fail:** verify `[RequireTenantRole]` on the action, check the test authentication
handler configuration, ensure tenant context is set in test setup.

**Functional tests fail after backend-only changes (Phase 7):** this is the compatibility check working.
Fix the backend to keep the deployed frontend working; do not change the tests.

---

## Review comments

> ![WARNING]
> If you're reading this document in order to implement the workflow, you can stop reading now.
> The section below is for improvements about the document.

Things to pore over and think about how to improve

* **Push repetitive checks from prose into scripts/linters:** Items like checking XML doc warnings, verifying `git diff` only touches `apiclient.ts` during client regeneration, or checking scenario counts are prime candidates for small script assertions or checklists rather than relying on model diligence every time.

* **Tighten "do not pre-build" guardrails in Phases 4, 8, and 9:** Agents love anticipating future scenarios, adding helper methods "just in case," or touching unrelated files when fixing a test. Reinforcing scope discipline at the *end* of a phase ("diff only what this phase's exit criterion requires; revert accidental edits") often prevents sneaky scope creep.

* **Clarify "never stop containers" vs. rebuild/refresh behavior:** Ground Rule 5 says never to stop or tear down containers (refreshing is fine), while Phase 7/8/9 rely on `.\scripts\Refresh-Container.ps1`. Explicitly noting what `Refresh-Container.ps1` does (e.g., whether it recreates/restarts cleanly without `down -v` or touching unrelated containers) avoids hesitation or bad shell commands.

* **Phase 10 merge & status sequencing:** Define the required merge, CI, document, and ADO outcomes and their order, but make actions conditional on the harness's capabilities and authorization. When an action cannot be performed or verified, require a precise handoff rather than prescribing one set of Git commands for every environment.

### Push repetitive checks from prose into scripts/linters

#### 1. Add `scripts/Verify-Implementation.ps1`

A focused gate runner avoids embedding repetitive checks in the workflow.

```powershell
.\scripts\Verify-Implementation.ps1 -Phase Entities
.\scripts\Verify-Implementation.ps1 -Phase Application
.\scripts\Verify-Implementation.ps1 -Phase ApiClient
.\scripts\Verify-Implementation.ps1 -Phase Functional -DesignPath docs/wip/transactions/DESIGN-ADD-SPLIT.md
.\scripts\Verify-Implementation.ps1 -Phase Merge
```

Suggested switches:

- `-Phase` rather than separate scripts
- `-DesignPath` for design-derived checks
- `-Fix` optionally where safe
- Nonzero exit code for automation/CI

Checks could include:

- `git diff --check`
- phase-specific generated-file expectations
- XML documentation build warnings
- required design sections
- scenario coverage
- container state
- disallowed scope/accidental file changes

#### 2. Strengthen `Generate-ApiClient.ps1`

Make generation atomic and self-verifying:

- Capture the Git diff before generation.
- Verify only intended generated outputs changed.
- Verify both generated files exist and are newer than the build.
- Reject unexpected paths in the diff.
- Optionally verify DTO/method names supplied through `-RequiredType` or `-DesignPath`.
- Return nonzero unless every check passes.

Example:

```powershell
.\scripts\Generate-ApiClient.ps1 -DesignPath docs/wip/feature/DESIGN-FEATURE.md
```

This would replace the prose instructions for verifying `apiclient.ts` and generated-file scope.

The script already generates two outputs, so it should enforce this at the end:

```text
Unexpected generated change: src/Other.cs
Expected unchanged: backend source and unrelated frontend files
```

CI should not run this check in the general pipeline, as the workflow currently permits backend changes before frontend regeneration. It can remain a developer-phase gate.

#### 3. [X] Make `Check-CodeCoverage.ps1` fail on unacceptable metrics

Completed: It reports coverage and risk hotspots and returns a nonzero exit code for coverage gaps.
Risk hotspots remain warnings.

Potential follow-up enhancements:

- Add switches for coverage and complexity thresholds or centralize them in configuration.
- Emit a more structured machine-readable summary.

Example:

```powershell
.\scripts\Check-CodeCoverage.ps1
```

Script-owned messages would be preferable to:

```text
Ensure output does not contain warnings...
```

The script README can own exact thresholds if they must remain configurable.

#### 4. Add `Verify-FunctionalScenarios.ps1`

Parse the design’s Gherkin and compare it with:

- feature files under `tests/Functional/Features/`
- generated scenario names under `obj/`
- scenario count
- one scenario run at a time

Example:

```powershell
.\scripts\Verify-FunctionalScenarios.ps1 -DesignPath docs/wip/transactions/DESIGN-ADD-SPLIT.md
```

It should report missing, extra, and implemented scenarios:

```text
MISSING: Add a single split when the transaction is balanced
MATCHED: 3 of 5
```

Avoid full Gherkin-semantic parsing initially. A canonical scenario-name list is sufficient and much lower risk. A design front-matter field could later specify the feature file path:

```yaml
functional_feature: tests/Functional/Features/Transactions.feature
```

#### 5. [X] Add build warning gates

Complete: Fixing this by adding `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` to the build props. Now warnings will cause
failures, which is included in the "iterate until passing" concept.

Instead of repeating XML documentation or lint instructions, introduce two scripts:

- `Test-BuildWarnings.ps1 -Project src/Application`
- `Test-BuildWarnings.ps1 -Project src/Controllers`

Or extend `Run-Tests.ps1` with:

```powershell
.\scripts\Run-Tests.ps1 -Unit -WarningsAsErrors
```

The existing project policy can define which warnings are errors. Then the workflow only states: **Run the build gate**.

For generated build warnings, scripts should emit the exact project and warning ID, with a short failing summary rather than dumping the whole build log.

#### 6. Centralize phase scope validation

A small `Test-PhaseDiff.ps1` could verify phase-specific file boundaries:

```powershell
.\scripts\Test-PhaseDiff.ps1 -Phase Entities
.\scripts\Test-PhaseDiff.ps1 -Phase Application
.\scripts\Test-PhaseDiff.ps1 -Phase ApiClient
.\scripts\Test-PhaseDiff.ps1 -Phase Functional -ScenarioName "Add a single split"
```

It would report:

- unexpected changed files
- generated versus hand-edited files
- files introduced too early
- accidental unrelated edits

This directly addresses scope creep and is more reliable than a final prose checklist.

#### 7. Add a workflow manifest

For designs, add a machine-readable phase gate manifest in front matter or a validated companion section:

```yaml
gates:
  data: true
  application: true
  controller: true
  frontend: true
  functional: true
```

Scripts could derive scope and required test projects instead of agents searching for rules.

#### Suggested implementation order

1. Enhance `Generate-ApiClient.ps1` with diff and output validation.
2. Add fail-on-warning behavior to `Collect-CodeCoverage.ps1`.
3. Add scenario-name validation for designs and feature files.
4. Add a single `Verify-Implementation.ps1` entry point.
5. Only then reduce workflow prose to calling those gates.

The workflow should contain phase sequencing and command entry points; each script should own assertions and failure details.
