---
status: Draft
target_release: B2
prd_document: PRD-REPORTS.md
parent: Feature 2207 Reports
ado: Story 2280
---

# Technical Design: User-Defined Custom Reports

## Scope

This design covers Story 2280, **User - Defines a custom report
(report-custom)**, in [PRD-REPORTS.md](PRD-REPORTS.md).

In scope:

- Tenant-scoped custom report definitions and their create, edit, preview, list,
  and delete workflows.
- Viewer access to catalog entries and unsaved previews; Editor (or Owner) access
  to create, edit, and delete.
- Customization of every existing definition-level report parameter.
- Native YoFi.V3 XLSX export and import of custom report definitions.
- Inclusion in complete workspace-data deletion.

Built-in report calculation, the financial summary, charts, drill-down, year
selection, depth/period overrides, budgets, and transaction data are unchanged.
This story persists definition defaults, not a user's per-report display
preferences. A custom report can participate in all existing annual, monthly,
and multi-year presentation modes without a separate period property in its
stored definition.

## Architectural Considerations

This follows the existing BFF and Clean Architecture patterns. Custom report
metadata is a tenant-scoped Entity persisted through `IDataProvider`; report
calculation remains in
[`ReportsFeature.cs`](../../../src/Application/Features/ReportsFeature.cs).
The Controllers project performs authorization and logging only.

No new dependency or ADR is required. There is no cache: the catalog normally
contains only the eleven built-ins plus a small number of custom definitions,
so loading it with one tenant-scoped query is simpler and avoids invalidation
bugs after CRUD and import operations.

The category scope is persisted as a small canonical string rather than as
serialized filtering logic. This keeps the entity and XLSX format stable while
allowing the existing report engine to derive its internal `ReportDefinition`,
drill-down token, and chart inversion. Category grouping still occurs in the
existing tenant/date-constrained report query.

## Design Decisions

| Decision | Alternatives considered | Rationale |
| --- | --- | --- |
| Store one `CustomReport` row per definition | Persist JSON in tenant settings; persist one row per editable field | A row gives normal CRUD, validation, uniqueness, deletion, export, and import behavior. |
| Reserve the `c-` prefix for custom report IDs | Use one shared ID namespace; reserve a fixed set of current built-in IDs | A future built-in can be added without accidentally resolving to an existing custom ID. The base `Key` GUID remains the stable CRUD/import identity, while user-visible custom IDs use `c-...`. |
| Keep the base `Key` GUID and add a separate editable `ReportId` string | Use the GUID as the route/report ID | The PRD requires a user-editable, URL-safe ID and auto-generated IDs such as `c-expenses-1`; the `c-` prefix identifies it as custom, and the GUID remains the stable import and CRUD key. |
| Expose `*`, `Expenses`, and a category path in a free-form Category Scope field | A fixed selector, multiple category predicates, or a report-expression language | The PRD asks users to customize the existing scope parameter, and current reports can be represented by these three forms without adding a new query language. |
| Preview through a Viewer-authorized, non-persisting endpoint | Generate previews only in the browser; temporarily save a draft | Only the backend knows all category aggregation and drill-down rules, while authorization must not permit persistence for a Viewer. |
| Use hard delete after confirmation | Soft delete or retain in an archive | The PRD has a confirmed delete workflow and no restore/archive requirement. |
| Treat native custom-report imports as create-only | Upsert by Key; replace by ReportId | The user chose create-only semantics. Existing-key and report-ID collisions are row failures, not failures of the workbook or other worksheets. |
| Add per-row import issues to `ImportWorksheetResultDto` | Return only aggregate failed counts | The user requires erroneous reports to be skipped and reported; aggregate counts alone cannot identify the bad rows. |
| Store definition defaults, not the current year or transient depth/period overrides | Store the complete current report UI state | Existing year and display controls are user preferences. A definition owns only the values currently present in the built-in report definition. |

The PRD uses the term **Reader**. The implemented role is `TenantRole.Viewer`;
this design treats Viewer as the required Reader behavior. Owner users inherit
Editor and Viewer capabilities through the existing authorization policy.

## Entities

Add `CustomReport` in
[`src/Entities/Models`](../../../src/Entities/Models), deriving from
`BaseTenantModel`. It represents a user-owned report definition and has the
following summary XMLdoc: “Represents a tenant-scoped, user-defined report
definition.”

| Property | Type | Nullability / validation | Meaning |
| --- | --- | --- | --- |
| `TenantId` | `long` | Inherited, required | Workspace scope. |
| `Key` | `Guid` | Inherited; generated when absent | Stable CRUD/import identity. |
| `ReportId` | `string` | Required; 1-100; lowercase `c-...` URL-safe slug | Editable custom-namespace ID used in report routes and links. |
| `Name` | `string` | Required; trimmed; 1-100 | Display name. |
| `CategoryScope` | `string` | Required; trimmed; 1-200 | `*`, `Expenses`, or a sanitized category root. |
| `CategoryColumnHeader` | `string` | Required; trimmed; 1-100 | First table-column heading. |
| `DefaultDepth` | `int` | 1-4 | Default category hierarchy depth. |
| `HasMonthColumns` | `bool` | Required | Default monthly/annual presentation. |
| `IncludesUncategorized` | `bool` | Required | Whether the existing report engine includes uncategorized splits. |
| `SortDescending` | `bool` | Required | Sibling ordering by signed aggregate amount. |
| `CreatedAt` | `DateTimeOffset` | Required; UTC offset | Creation audit timestamp. |
| `ModifiedAt` | `DateTimeOffset` | Required; UTC offset | Last-definition-change audit timestamp. |
| `Tenant` | `Tenant?` | Navigation | Parent workspace; cascade deletion. |

Invariants:

1. `ReportId` is stored in canonical lowercase and must match
   `^c-[a-z0-9]+(?:-[a-z0-9]+)*$` and have at most 100 characters. The `c-`
   prefix is a permanent custom-report namespace.
2. Built-in IDs must remain outside the `c-` namespace. Report catalog
   construction fails fast if a built-in definition uses a `c-` ID, preventing a
   future built-in from silently occupying the custom namespace.
3. `CategoryScope` is case-insensitively canonicalized for the reserved values
   `*` and `Expenses`; other values use the existing `CategoryHelper` sanitation.
4. `DefaultDepth` is constrained to the same 1-4 range exposed by the frontend.

## Data

Update
[`ApplicationDbContext.cs`](../../../src/Data/PostgreSQL/ApplicationDbContext.cs):

- Add `DbSet<CustomReport> CustomReports`.
- Configure a unique index on `Key`.
- Configure a unique composite index on `(TenantId, ReportId)` because report
  resolution and ID conflict checks are always tenant-scoped.
- Configure a check constraint requiring the `ReportId` format
  `^c-[a-z0-9]+(?:-[a-z0-9]+)*$`, in addition to the 100-character database
  length limit. This prevents invalid custom IDs from entering through import or
  direct persistence.
- Mark `ReportId`, `Name`, `CategoryScope`, `CategoryColumnHeader`,
  `CreatedAt`, and `ModifiedAt` as required with lengths from the table above.
- Configure both booleans and `DefaultDepth` as required; do not add database
  defaults because definitions are always materialized by the Application
  layer.
- Configure the `Tenant` foreign key with `DeleteBehavior.Cascade`.

Add migration `AddCustomReports`. It creates the `CustomReports` table and both
indexes for PostgreSQL and for the checked-in provider migration set. No JSON or
provider-specific conversion is needed.

The unique `(TenantId, ReportId)` index is the final collision guard. The
Application feature performs a deterministic validation check first so normal
duplicate submissions return a useful 400 response; a race is translated to a
409 data conflict. The check constraint independently enforces the custom ID
namespace.

No new `IDataProvider` surface is required. Queries and CRUD use the existing
generic provider operations.

Extend complete workspace deletion in
[`TenantDataAdminFeature.cs`](../../../src/Application/Features/TenantDataAdminFeature.cs)
to delete `CustomReport` rows for the tenant in the same transaction. Add
`CustomReports` to `TenantDataDeletionCountsDto`.

## Data Integration Tests

Create `tests/Integration.Data/CustomReportTests.cs`, deriving from
[`PostgreSqlTestBase`](../../../tests/Integration.Data/PostgreSqlTestBase.cs).

| Test | Summary XMLdoc tag |
| --- | --- |
| `CustomReportSchema_RoundTripsAllDefinitionFields` | **Given** a migrated PostgreSQL database, **when** a custom report is persisted, **then** every column, length-bounded value, boolean, UTC timestamp, custom-ID check constraint, and default-depth value round-trips. |
| `CustomReportIndexes_AllowTenantReuseAndRejectTenantDuplicateReportId` | **Given** tenants with custom reports, **when** the same ReportId is used in a different tenant or repeated in one tenant, **then** cross-tenant reuse succeeds and the duplicate tenant ID is rejected by the database. |
| `CustomReportConstraint_RejectsIdOutsideCustomNamespace` | **Given** a migrated PostgreSQL database, **when** a custom report is persisted without the `c-` prefix or with an invalid slug, **then** the check constraint rejects the row. |
| `CustomReportForeignKey_CascadesWhenTenantIsDeleted` | **Given** a tenant with a custom report, **when** the tenant is deleted, **then** the report row is deleted by cascade. |
| `CustomReportQuery_ReturnsOnlyCurrentTenantDefinitions` | **Given** reports for two tenants, **when** filtering by `TenantId`, **then** only definitions for the requested tenant are returned. |

## Application Features

### DTO contracts

Update [`ReportsDto.cs`](../../../src/Application/Dto/ReportsDto.cs).

Expand `ReportDefinitionDto` with backward-compatible trailing properties:

```csharp
public record ReportDefinitionDto(
    string Id,
    string Name,
    int DefaultDepth,
    bool HasMonthColumns,
    bool IncludesUncategorized,
    bool InvertChartValues = false,
    bool IsCustom = false,
    Guid? Key = null,
    string CategoryScope = "*",
    string CategoryColumnHeader = "Category",
    bool SortDescending = false);
```

Summary: “Built-in or custom report metadata used to populate the report
selector and edit pane.” Existing serialized properties retain their names and
types. The old frontend ignores the new trailing JSON properties.

Add:

```csharp
public record CustomReportDefinitionEditDto(
    string Id,
    string Name,
    string CategoryScope,
    string CategoryColumnHeader,
    int DefaultDepth,
    bool HasMonthColumns,
    bool IncludesUncategorized,
    bool SortDescending);
```

Summary: “Validated input defining one custom report.” 

Add:

```csharp
public record CustomReportPreviewDto(
    CustomReportDefinitionEditDto Definition,
    int? Year = null,
    int? DisplayDepth = null,
    bool? ShowMonths = null,
    ReportPeriodMode? PeriodMode = null,
    int? StartYear = null,
    int? EndYear = null);
```

Summary: “Unsaved custom report definition plus the same report-period inputs as
the existing report endpoint.”

### Validation

Add `CustomReportDefinitionEditDtoValidator` with ordered rules:

1. `Id` is not empty — “Report ID is required.”
2. Trimmed/canonical `Id` is at most 100 characters and matches
   `^c-[a-z0-9]+(?:-[a-z0-9]+)*$` — “Report ID must start with c- and then use
   lowercase letters, numbers, and single hyphens, with no trailing hyphen.”
3. `Name` is required after trimming and at most 100 characters — “Report name
   is required.” / “Report name cannot exceed 100 characters.”
4. `CategoryScope` is required after trimming and at most 200 characters —
   “Category scope is required.” / “Category scope cannot exceed 200
   characters.”
5. `CategoryColumnHeader` is required after trimming and at most 100 characters.
6. `DefaultDepth` is 1 through 4 — “Display depth must be between 1 and 4.”

`ReportsFeature` supplies context-dependent validation:

- `Id` must use the custom `c-` namespace. The backend also verifies that the
  built-in catalog has no `c-` ID, so a future catalog change cannot overwrite
  the namespace.
- `(TenantId, Id)` must not match a different custom report.
- Category text is sanitized; an empty result is invalid except for `*` or
  `Expenses`.

### Reports feature

Update
[`ReportsFeature.cs`](../../../src/Application/Features/ReportsFeature.cs):

| Method | Contract |
| --- | --- |
| `GetAvailableReportsAsync(CancellationToken)` | Returns `IReadOnlyList<ReportDefinitionDto>` containing the existing built-ins in their current order followed by custom definitions ordered case-insensitively by `Name`, then `Id`. Every query is filtered by current `TenantId`. |
| `PreviewReportAsync(CustomReportPreviewDto, CancellationToken)` | Validates and maps the supplied edit DTO to an ephemeral internal `ReportDefinition`, builds a normal `ReportResultDto` with existing aggregation, and never adds or updates an entity. |
| `CreateCustomReportAsync(CustomReportDefinitionEditDto, CancellationToken)` | Validates the definition, sets a new `Key`, tenant, UTC audit values, persists it, and returns its `ReportDefinitionDto`. |
| `UpdateCustomReportAsync(Guid key, CustomReportDefinitionEditDto, CancellationToken)` | Loads the current-tenant row by `Key`, applies all editable fields, validates namespace membership and uniqueness, updates `ModifiedAt`, persists, and returns the updated definition. |
| `DeleteCustomReportAsync(Guid key, CancellationToken)` | Loads and removes the current-tenant row; it is a hard delete. |
| `GetReportAsync(...)` | Preserves its public signature but resolves the requested ID from built-ins or the current tenant's custom rows. A custom ID missing from that tenant produces 404. |

`CustomReportNotFoundException` derives from `ResourceNotFoundException`, uses
resource type `Custom report`, and is mapped by the existing handler to 404.
Duplicate report IDs or IDs outside the custom namespace use
`ValidationException` and 400. A uniqueness race uses `DataConflictException`
and 409. Invalid year, depth, category scope, or period arguments remain
`ValidationException` and 400.

Category scope maps to the current internal definition as follows:

| Stored scope | Internal rule | Transaction drill-down token |
| --- | --- | --- |
| `*` | `ReportCategoryFilter.All` | `null` |
| `Expenses` | `ReportCategoryFilter.Expenses` | `Expenses` |
| Any sanitized category root | `ReportCategoryFilter.Root` with that root | `^` + canonical root |

The existing `TransactionCategoryFilter` behavior therefore remains entirely
server-owned. `InvertChartValues` is derived as `!SortDescending` for both
built-ins and custom definitions.

### Native XLSX export

Add `CustomReportExportWorksheetWriter` implementing
[`IExportWorksheetWriter`](../../../src/Application/Services/IExportWorksheetWriter.cs):

| Property | Value |
| --- | --- |
| `DataType` | `CustomReports` |
| `WorksheetName` | `CustomReports` |
| `FileNamePart` | `custom-reports` |
| `SupportsDateFilter` | `false` |

Write one row per tenant report, ordered by `ReportId`, with columns:
`Key`, `ReportId`, `Name`, `CategoryScope`, `CategoryColumnHeader`,
`DefaultDepth`, `HasMonthColumns`, `IncludesUncategorized`, `SortDescending`,
`CreatedAt`, `ModifiedAt`. Timestamps use ISO-8601 UTC text, matching the
existing native export writer.

### Native XLSX import

Add `NativeYoFiCustomReportWorksheetHandler` implementing
[`IImportWorksheetHandler`](../../../src/Application/Services/IImportWorksheetHandler.cs):

| Property | Value |
| --- | --- |
| `FormatId` | `yofi.v3` |
| `WorksheetName` | `CustomReports` |
| `DataType` | `CustomReports` |
| `DependencyOrder` | `100` |
| `RequiresWorksheetNames` | Empty |

The required columns are `ReportId`, `Name`, `CategoryScope`,
`CategoryColumnHeader`, `DefaultDepth`, `HasMonthColumns`,
`IncludesUncategorized`, and `SortDescending`. `Key` and audit timestamp
columns are optional. Formula cells and duplicate nonblank Keys/ReportIds
within the worksheet are row failures.

Preview applies the same field validator without persistence. A malformed row
is recorded in `SkippedRows` with `IsFailure=true`; worksheet-level schema
errors remain blocking `Errors`. At confirmed import, query existing tenant
Keys and ReportIds, then classify each collision as a row failure. Persist all
remaining new rows in one worksheet operation. Blank Keys receive a new GUID;
supplied audit timestamps are not trusted. Creation receives current UTC audit
timestamps.

Expand `ImportWorksheetResultDto` with an optional trailing
`IReadOnlyCollection<DataImportIssueDto>? Issues = null` property. Update its
summary: “Committed results and skipped row issues for one imported
worksheet.” A custom-report import reports the actual `Created`, `Skipped`,
`Updated=0`, `Failed`, and row-specific issues. Other handlers retain empty
issues and existing behavior. The worksheet's row failures do not prevent
other valid rows or other worksheets from importing.

Register the writer and handler in
[`ServiceCollectionExtensions.cs`](../../../src/Application/ServiceCollectionExtensions.cs).
Neither Original YoFi format nor sample-data generation gains a custom-report
mapping.

## Application Integration Tests

Extend
[`ReportsFeatureTests.cs`](../../../tests/Integration.Application/Tests/Reports/ReportsFeatureTests.cs):

| Test | Contract verified |
| --- | --- |
| `CustomReportCrud_PersistsAndListsTenantScopedDefinitions` — “Given a tenant and another tenant, when a custom report is created and listed, then only its workspace receives it with the saved defaults.” | CRUD persistence and tenant-scoped catalog query. |
| `GetReportAsync_CustomScopeUsesExistingSplitAggregation` — “Given transactions across roots and categories, when a custom category-scope report is requested, then the existing PostgreSQL grouping and hierarchy behavior include only the selected root.” | Custom metadata is translated into the same provider aggregation contract as a built-in definition. |
| `UpdateCustomReportAsync_ChangingReportIdLeavesOldIdUnavailable` — “Given a saved custom report, when its route ID changes, then the new ID resolves and the old ID is not found in the tenant.” | Tenant-scoped lookup and mutable route ID persistence. |
| `PreviewReportAsync_DoesNotPersistDefinition` — “Given an unsaved definition, when it is previewed, then results are returned and neither catalog metadata nor the report table changes.” | Preview executes the real report query while preserving no-write behavior. |
| `DeleteCustomReportAsync_RemovesOnlyCurrentTenantDefinition` — “Given matching data in two tenants, when one report is deleted, then the other tenant's definition remains.” | Tenant-scoped hard-delete persistence. |

Add `CustomReportImportTests.cs` to the Application integration project:

| Test | Contract verified |
| --- | --- |
| `NativeCustomReportImport_CommitsValidRowsAndReportsCollisions` — “Given valid c-namespace rows, an existing key, an existing report ID, and an invalid non-c- ID, when a native worksheet is imported, then valid rows commit while collision and namespace rows are skipped with row-specific issues.” | Real provider queries, create-only collision behavior, namespace validation, and one-worksheet partial success. |
| `NativeCustomReportImport_RollsBackUnexpectedPersistenceFailure` — “Given an unexpected database failure, when the valid report batch is persisted, then no partial rows from that worksheet commit.” | Keep the worksheet's unexpected-failure transaction atomic; expected row validation/collision skips are not transactions failures. |

Pure validation, DTO mapping, generated slug logic, and chart inversion remain
unit tests rather than extra Application integration cases.

## Controllers

Update
[`ReportsController.cs`](../../../src/Controllers/ReportsController.cs). Route
prefix remains `/api/tenant/{tenantKey:guid}/reports`.

| Method | Route | Tenant role | Request body | Success response | Error responses |
| --- | --- | --- | --- | --- | --- |
| GET | `/api/tenant/{tenantKey:guid}/reports/available` | Viewer | None | `200 IReadOnlyList<ReportDefinitionDto>` containing built-ins and custom definitions | 401 unauthenticated; 403 no tenant access |
| GET | `/api/tenant/{tenantKey:guid}/reports/{reportId}` | Viewer | None | `200 ReportResultDto` from either catalog source | 400 invalid period/year/depth; 404 ID unavailable in tenant |
| POST | `/api/tenant/{tenantKey:guid}/reports/preview` | Viewer | `CustomReportPreviewDto` | `200 ReportResultDto` with `Id` from the supplied definition | 400 invalid definition or report period |
| POST | `/api/tenant/{tenantKey:guid}/reports/custom` | Editor | `CustomReportDefinitionEditDto` | `201 ReportDefinitionDto`; `Location` identifies the new report route | 400 validation/namespace or duplicate ID; 409 concurrent conflict |
| PUT | `/api/tenant/{tenantKey:guid}/reports/custom/{key:guid}` | Editor | `CustomReportDefinitionEditDto` | `200 ReportDefinitionDto` | 400 validation/duplicate ID; 404 custom report not in tenant; 409 concurrent conflict |
| DELETE | `/api/tenant/{tenantKey:guid}/reports/custom/{key:guid}` | Editor | None | `204 No Content` | 404 custom report not in tenant; 409 concurrent conflict |

All errors are standard `ProblemDetails` or `HttpValidationProblemDetails`.

Controller XMLdoc:

- GET available: “Lists built-in and custom report definitions available to the
  current tenant.”
- Preview: “Calculates an unsaved report definition without persisting it.”
- Create: “Creates a custom report definition in the current tenant.”
- Update: “Updates a custom report definition in the current tenant.”
- Delete: “Permanently deletes a custom report definition from the current
  tenant.”

Add `[LoggerMessage]` events for starting/success on preview, create, update, and
delete. Log the route report ID or stable `Key` and affected count only; do not
log category scope, name, category values, financial results, or request DTOs.
There is no new global exception mapping.

The backend is deployed first. Added DTO properties are trailing and
backward-compatible; the old frontend ignores them. Existing GET routes,
authorization, and result shapes continue to work. There are no breaking
changes.

## Controller Integration tests

Extend
[`ReportsControllerTests.cs`](../../../tests/Integration.Controller/ReportsControllerTests.cs):

| Test | Endpoint behavior |
| --- | --- |
| `GetAvailableReports_AsViewer_ReturnsBuiltInAndTenantCustomReports` — “Given a tenant custom report and another tenant's report, when a Viewer lists the catalog, then it sees built-ins plus only its own custom report.” | Authenticated Viewer GET; 200; ordered catalog; DTO edit metadata present; other-tenant custom definition absent. |
| `PreviewCustomReport_AsViewer_ReturnsResultWithoutSaving` — “Given a valid unsaved definition, when a Viewer posts a preview, then the report result is 200 and a subsequent catalog request has no new custom entry.” | Viewer POST `/preview`; valid body/year; 200 result; persistence remains unchanged. |
| `CreateCustomReport_AsViewer_ReturnsForbidden` — “Given a Viewer, when it posts a custom definition, then no report is persisted and 403 is returned.” | Viewer POST `/custom`; 403. |
| `CreateCustomReport_AsEditor_ReturnsCreatedDefinition` — “Given an Editor and valid data, when it creates a report, then 201 returns the definition and a subsequent Viewer GET resolves it.” | Editor POST; 201 JSON and `Location`; Viewer GET verification. |
| `UpdateCustomReport_AnotherTenantKey_ReturnsNotFound` — “Given a custom report in another tenant, when the current Editor uses its key, then the request returns 404 without mutation.” | Editor PUT; 404 tenant isolation. |
| `UpdateCustomReport_DuplicateOrInvalidNamespaceId_ReturnsValidationProblem` — “Given an existing custom ID or an ID outside the c- namespace, when an Editor renames to it, then 400 validation ProblemDetails is returned.” | Editor PUT; 400 errors identify `Id`. |
| `DeleteCustomReport_AsEditor_ReturnsNoContent` — “Given a custom report, when an Editor deletes it, then 204 is returned and the catalog no longer contains it.” | Editor DELETE; 204 then 200 catalog without deleted ID. |
| `CustomReportEndpoints_WithoutAuthentication_ReturnUnauthorized` — “Given no authenticated user, when custom write and preview endpoints are called, then 401 is returned.” | 401 contracts. |

Extend
[`TenantDataAdminControllerTests.cs`](../../../tests/Integration.Controller/TenantDataAdminControllerTests.cs)
to verify that custom reports appear in native export options/workbooks, import
result issues identify skipped report rows, and complete deletion counts include
`CustomReports`.

## Front End

Update the report shell and detail route:

### `app/composables/useReportContext.ts`

Add `refreshCatalog(): Promise<void>` to the provided context. Summary: “Shares
catalog, report period state, and catalog refresh across the Reports routes.”
After save, ID rename, delete, or import-driven refresh, the shell replaces the
catalog atomically and re-resolves the current route. Saved-display preferences
for a renamed or deleted custom ID are left unused; they do not migrate to a
new route ID.

### `app/pages/reports.vue`

Change the shell call to `ReportsClient.getAvailableReports`, whose method is
the generated asynchronous replacement for the current signature. It retains
the existing `loading`, empty, malformed-catalog, `ErrorDisplay`, and
latest-request-wins behavior. The catalog supports both built-in and custom
metadata without separate requests.

### `app/pages/reports/[key].vue`

Summary: “Loads, previews, and optionally edits one built-in or custom report.”

- Derive `canEditReports` from `currentTenant.role` being `Editor` or `Owner`.
- Show **Edit Report** for every role that can view a report. A Viewer can open
  the pane, edit a draft, Preview, Revert, and cancel, but cannot Save.
- For a built-in, create draft `Name="{source} (Custom {N})"` and
  `Id="c-{source}-{N}"`; N is one above the highest matching
  `c-{source}-N` suffix in the full catalog. The user can choose another
  valid `c-...` ID. For a custom definition, initialize the editor from its
  saved metadata.
- Use generated `ReportsClient.previewCustomReport(...)` for Preview. Keep the
  current year, period mode, start/end range, and any display override in the
  request. Replace the visualization with the preview result and show a
  non-dismissible “Preview — not saved” marker until Revert or a new saved load.
- Use `createCustomReport` or `updateCustomReport` for Save. After success,
  refresh the catalog and route to the returned `Id`. On a create, route to the
  new report; on an ID rename, route to the renamed ID. A successful save closes
  the editor and loads the saved result.
- Revert resets every draft field to the last catalog definition, closes
  preview-only state, and requests the saved report. It performs no localStorage
  mutation beyond the already-existing display settings.
- Cancel closes the editor and restores the last saved result.
- Delete is rendered only for an existing custom report and only when
  `canEditReports`; successful deletion refreshes the catalog and navigates to
  the Summary route.
- 400 responses remain in the editor so the user can correct fields. 401/403
  remain visible as an API failure and do not switch to a saved-success state.
  404 closes stale edit state and refreshes the catalog. 409 tells the user the
  definition changed or conflicts and offers Retry by refreshing/reopening.

### `app/components/reports/DefinitionEditor.vue`

Auto-import name: `ReportsDefinitionEditor`.

Summary: “Edits and validates all fields of a built-in-derived or custom report
draft.”

Props:

| Prop | Type | Meaning |
| --- | --- | --- |
| `modelValue` | `CustomReportDefinitionEditDto` | Current draft. |
| `isCustom` | `boolean` | Whether the source report is persisted. |
| `canSave` | `boolean` | Editor/Owner capability. |
| `loading` | `boolean` | Preview request is pending. |
| `saving` | `boolean` | Save request is pending. |
| `problem` | `IProblemDetails \| undefined` | API or server validation problem. |

Emits:

```ts
'update:modelValue': [CustomReportDefinitionEditDto]
preview: [CustomReportDefinitionEditDto]
save: [CustomReportDefinitionEditDto]
revert: []
delete: []
cancel: []
```

The component trims text for emitted requests but does not silently change the
text shown during editing. It mirrors the backend slug, length, and depth
constraints; server validation remains authoritative. The report ID field
normalizes lowercase and requires the fixed `c-` prefix, which is not a
user-selectable namespace. Category Scope help text states the accepted forms:
`*`, `Expenses`, or a category root such as `Home:Utilities`. Hide Save and
Delete and show a Viewer notice when `canSave=false`.

### `app/components/reports/DeleteCustomDialog.vue`

Auto-import name: `ReportsDeleteCustomDialog`.

Summary: “Confirms permanent deletion of the selected custom report definition.”

Props: `show: boolean`, `reportName: string`, `loading: boolean`.
Emits: `update:show: [boolean]`, `confirm: []`.
The dialog names the report, explains that the action cannot be undone, disables
both buttons while deleting, and defaults keyboard focus to Cancel.

Update existing
[`SelectionControls.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/SelectionControls.vue)
to describe options as “built-in or custom report” and render no special
optgroup; ordering comes from the backend. Existing
[`DisplayControls.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/DisplayControls.vue)
is unchanged because its overrides apply equally to custom reports.

Update
[`ExportDataPane.vue`](../../../src/FrontEnd.Nuxt/app/components/workspace/ExportDataPane.vue)
and
[`ImportDataPane.vue`](../../../src/FrontEnd.Nuxt/app/components/workspace/ImportDataPane.vue)
display names for the `CustomReports` data type. Import results render each
returned issue with worksheet, row, field, and message while allowing other
worksheet results to remain visible.

### Test IDs

| Locator hierarchy | Element | Purpose |
| --- | --- | --- |
| `report-actions` | Action toolbar | Scope custom-report actions. |
| ├─ `edit-button` | Edit button | Open a draft for either report type. |
| `custom-report-editor` | Editor root | Scope the draft and its actions. |
| ├─ `viewer-notice` | Viewer notice | Explain that Preview is allowed but Save is not. |
| ├─ `name` | Name input | Edit display name. |
| ├─ `report-id` | ID input | Edit route ID. |
| ├─ `category-scope` | Scope input | Edit all/categories/root filter. |
| ├─ `category-header` | Header input | Edit category column heading. |
| ├─ `default-depth` | Depth select | Select 1-4 default levels. |
| ├─ `month-columns` | Checkbox/select | Select default monthly display. |
| ├─ `include-uncategorized` | Checkbox | Select uncategorized inclusion. |
| ├─ `sort-descending` | Checkbox | Select signed descending sibling sort. |
| ├─ `validation-error` | Validation summary | Locate client/server field errors. |
| ├─ `preview-button` | Preview button | Calculate an unsaved draft. |
| ├─ `save-button` | Save button | Persist a draft for Editor/Owner. |
| ├─ `revert-button` | Revert button | Return to last saved definition. |
| ├─ `delete-button` | Delete button | Open custom-report confirmation. |
| └─ `cancel-button` | Cancel button | Close the editor without persistence. |
| `preview-marker` | Status marker | Identify an unsaved preview result. |
| `delete-custom-report-dialog` | Confirmation modal root | Scope hard-delete confirmation. |
| ├─ `cancel-button` | Cancel button | Abort deletion. |
| └─ `confirm-button` | Confirm button | Permanently delete. |
| `report-selector` | Existing report select | Includes saved custom definitions. |
| `report-result` | Existing result region | Shows saved or preview result. |

## Component Tests

Add focused Vitest coverage:

| File/test | Required behavior |
| --- | --- |
| `src/FrontEnd.Nuxt/tests/report-definition-editor.test.ts` — `emits the editable definition for preview and save` | Every field participates in the emitted draft; Editor mode enables Save and Viewer mode hides it. |
| `src/FrontEnd.Nuxt/tests/report-definition-editor.test.ts` — `validates report id name depth and category scope` | Client errors match backend constraints and invalid input emits no preview/save event. |
| `src/FrontEnd.Nuxt/tests/report-definition-editor.test.ts` — `preserves draft after an API problem` | A `problem` prop is shown without resetting the current draft. |
| `src/FrontEnd.Nuxt/tests/report-custom.test.ts` — `generates the next custom report id and name` | Existing `c-expenses-1`, `c-expenses-3` produce `c-expenses-4`, independently for other base IDs. |
| `src/FrontEnd.Nuxt/tests/report-custom.test.ts` — `calls preview as a Viewer without persisting` | Preview uses the generated client and never calls create/update for a Viewer. |
| `src/FrontEnd.Nuxt/tests/report-custom.test.ts` — `routes to the returned ID after create or rename` | A successful create or update refreshes the catalog and selects the server-returned ID. |
| `src/FrontEnd.Nuxt/tests/report-custom.test.ts` — `revert and cancel discard an unsaved preview` | Both actions restore saved metadata and result state without persistence. |
| `src/FrontEnd.Nuxt/tests/report-delete-custom-dialog.test.ts` — `confirms only once and protects dismissal while deleting` | Confirmation emits once, and Cancel/Escape are blocked while deletion is pending. |
| `src/FrontEnd.Nuxt/tests/report-custom.test.ts` — `renders import row issues without failing successful worksheets` | Row, field, message, and failed count are shown while valid-created counts remain visible. |

No page-level unit tests are added; complete navigation and authorization flows
are functional scenarios.

## Functional Tests

Reuse the existing report, workspace, transaction, role, and navigation phrases
from
[`YoFi.V3.Tests.Functional.StepCatalog.md`](../../../tests/Functional/bin/Debug/net10.0/YoFi.V3.Tests.Functional.StepCatalog.md)
and follow the organization of
[`Reports.feature`](../../../tests/Functional/Features/Reports.feature). Phrases not
yet in the generated catalog are marked `# NEW`.

```gherkin
@category:feature-2207
@category:reports
@category:story-2280
@explicit:wip
Feature: Define custom reports

  Background:
    Given the application is running
    And I am logged in as a user with "Editor" role
    And I have a workspace with the following transactions:
      | Date       | Payee       | Amount  | Category       |
      | 2025-01-15 | Utility     | -100.00 | Home:Utilities |
      | 2025-02-15 | Restaurant  | -40.00  | Food:Dining    |

  @pri:1
  Scenario: Editor creates a custom report from a built-in report
    When user visits the "Reports" page
    And I select report year 2025
    And I select the "Expenses" report
    And I edit the current report as a custom report # NEW
    And I set the custom report definition: # NEW
      | Field                  | Value     |
      | Name                   | Household |
      | ID                     | c-home-1  |
      | Category Scope         | Home      |
      | Category Column Header | Household |
    And I preview the custom report definition # NEW
    And I save the custom report definition # NEW
    Then the selected report should be "Household"
    And the displayed report should be "Household"
    And the report should include the category Utilities
    And the report should not include the category Dining
    And the report grand total should be -100

  Scenario: Viewer previews a custom definition but cannot save it
    Given "viewer" can view data in "Test Workspace"
    When I switch to user "viewer"
    And user visits the "Reports" page
    And I select report year 2025
    And I select the "Expenses" report
    And I edit the current report as a custom report # NEW
    And I set the custom report definition: # NEW
      | Field          | Value |
      | Category Scope | Home  |
    And I preview the custom report definition # NEW
    Then I see an unsaved custom report preview # NEW
    And the custom report save action is unavailable # NEW
    And the report should include the category Utilities
    And the report should not include the category Dining

  Scenario: Editor updates and reverts a custom report
    Given I have a custom report: # NEW
      | ID       | Name      | Category Scope |
      | c-home-1 | Household | Home           |
    When user visits the "Reports" page
    And I select report year 2025
    And I select the "Household" report
    And I edit the current custom report # NEW
    And I set the custom report definition: # NEW
      | Field          | Value |
      | Category Scope | Food  |
    And I preview the custom report definition # NEW
    And I revert the custom report definition # NEW
    Then the displayed report should be "Household"
    And the custom report definition fields should be: # NEW
      | Field          | Value |
      | Category Scope | Home  |
    And the report should include the category Utilities
    And the report should not include the category Dining

  Scenario: Custom reports are isolated by workspace
    Given editor-user owns a workspace called "Personal Reports"
    And I have a custom report in "Personal Reports": # NEW
      | ID            | Name            | Category Scope |
      | c-personal-1  | Personal Detail | Home           |
    And editor-user owns a workspace called "Shared Reports"
    When user visits the "Reports" page
    And I select the "Shared Reports" workspace
    Then the report picker does not contain "Personal Detail" # NEW

  Scenario: Editor permanently deletes a custom report after confirmation
    Given I have a custom report: # NEW
      | ID       | Name      | Category Scope |
      | c-home-1 | Household | Home           |
    When user visits the "Reports" page
    And I select the "Household" report
    And I edit the current custom report # NEW
    And I delete the custom report definition # NEW
    And I confirm permanent custom report deletion # NEW
    Then the report picker does not contain "Household" # NEW
    And page heading is "Reports"
```

## Functional Test Support

The custom-report isolation scenario requires an API-backed setup step rather than
UI setup. Add a Test Control endpoint so functional tests can create an exact
custom report in a specified test workspace without invoking the production
custom-report endpoint as the behavior under test.

### Test Control API

Add this route to
[`TestControlController`](../../../src/Controllers/TestControlController.cs):

| Method | Route | Request | Success response | Errors |
| --- | --- | --- | --- | --- |
| POST | `/testcontrol/users/{username}/workspaces/{tenantKey:guid}/reports/custom/seed` | `CollectionRequest<CustomReportDefinitionEditDto>` | `201 IReadOnlyCollection<ReportDefinitionDto>` | 400 validation; 401/403 test-user/workspace access failure; 404 user or workspace |

The action follows the existing transaction and payee-rule seed patterns:

- Decorate with `[Authorize("TestControlTenantContext")]` so the Test Control
  client can establish tenant context without a browser session.
- Call the existing `ValidateUserWorkspaceAccessAsync` helper. Both the username
  and workspace name must carry the `__TEST__` prefix, and the named user must
  have a role in that workspace.
- Inject `ReportsFeature` from services after tenant context has been resolved.
- Let `CollectionRequestValidator<CustomReportDefinitionEditDto>` perform request
  validation, then call `CreateCustomReportAsync` for each item.
- Do not add test-only logic to the production `ReportsController` or bypass the
  Application validation/normalization paths.
- Log only the request count and committed count through the controller's
  existing `[LoggerMessage]` pattern; do not log report names or scopes.

Register
`CollectionRequest<CustomReportDefinitionEditDto>` with
`CollectionRequestValidator<CustomReportDefinitionEditDto>` in the Controllers
service registration, alongside the existing transaction and payee-rule
collection validators.

The seed endpoint is create-only. Duplicate custom report IDs in the same
workspace return the same validation failure as production creation. Each
seeded definition uses the existing `ReportsFeature` audit timestamps and returns
the production `ReportDefinitionDto`, including its stable `Key`.

### Functional test client and step support

Regenerate the checked-in Test Control OpenAPI/client as part of the normal
frontend/API-client generation workflow. Do not edit the generated C# client.

Add one functional setup step:

```gherkin
Given I have a custom report in "{workspaceName}":
  | ID | Name | Category Scope | Category Column Header | Default Depth | Monthly Columns | Include Uncategorized | Sort Descending |
```

Required table fields are `ID`, `Name`, and `Category Scope`. The step supplies
these defaults when omitted:

| Field | Default |
| --- | --- |
| Category Column Header | `Category` when scope is `*`; otherwise the scope |
| Default Depth | `1` |
| Monthly Columns | `false` |
| Include Uncategorized | `false` |
| Sort Descending | `false` |

The step:

1. Resolves the tracked `__TEST__` workspace key from `ITestContext`.
2. Uses the logged-in test user's stored username; if that user is not supplied
   by the scenario, uses the current editor user used to own the workspace.
3. Sends `TestControl_SeedCustomReportsAsync` with one or more
   `CustomReportDefinitionEditDto` values.
4. Records the returned custom report key/ID for cleanup and later UI assertions.
5. Does not navigate or change the current frontend route.

For the common “I have a custom report” phrase without a workspace name, use the
current tracked workspace. The workspace-qualified phrase remains necessary for
the isolation scenario, because that scenario owns more than one workspace.

### Test Control integration tests

Extend `TestControlControllerTests` with:

| Test | Required contract |
| --- | --- |
| `SeedCustomReports_WithTestUserAccess_CreatesDefinitionsInTargetWorkspace` — “Given a test user and workspace, when valid custom reports are seeded, then typed definitions are returned and persisted only in that tenant.” | 201, `ReportDefinitionDto` fields and Key, real tenant-scoped persistence. |
| `SeedCustomReports_InvalidDefinition_ReturnsValidationProblemWithoutPersistence` — “Given one invalid c-namespace/field value, when the request is sent, then 400 is returned and no report in the batch persists.” | Automatic collection validation and atomic no-write expectation. |
| `SeedCustomReports_WithoutWorkspaceRole_ReturnsForbidden` — “Given a test user without a role in the target test workspace, when seeding is requested, then 403 is returned.” | Existing Test Control user/workspace access guard. |
| `SeedCustomReports_NonTestResource_ReturnsForbidden` — “Given a user or workspace without the __TEST__ prefix, when seeding is requested, then 403 is returned.” | Prevent Test Control seeding of production-like resources. |

The controller test must use the generated DTO contract and the same test user/
workspace tracking helpers as precise transaction seeding. Workspace cleanup
already removes the tenant and its cascaded `CustomReport` rows; no separate
custom-report cleanup registry is required.

## Open Questions

None. The requested decisions were resolved as follows:

- The editor exposes all current definition-level fields, including
  `CategoryColumnHeader` and signed sort direction.
- Category Scope is a free-form `*`, `Expenses`, or sanitized category root.
- Delete is an immediate hard delete after confirmation.
- Native import is create-only; bad report rows are skipped and reported without
  aborting other valid rows or worksheets.

## Completion Checklist

- [ ] Every PRD acceptance criterion in scope is traceable to this design.
- [ ] Every section is present; untouched layers are stated explicitly.
- [ ] Every endpoint lists tenant role, request/response shape, and error statuses.
- [ ] Every new exception has a status-code mapping.
- [ ] Every index, foreign key, and conversion is covered by Data integration tests.
- [ ] Backward compatibility with the previous frontend is stated; breaking changes are itemized.
- [ ] Every `data-test-id` used in Gherkin is present in the Test IDs table.
- [ ] Gherkin has all `When` steps before `Then` steps and marks unavailable catalog steps.
- [ ] No “TBD”, “to be finalized”, or “work remaining” text appears.
- [ ] Open Questions contains no unresolved item.
- [ ] All relative links resolve to existing files.
- [ ] The template instruction block is not present.
