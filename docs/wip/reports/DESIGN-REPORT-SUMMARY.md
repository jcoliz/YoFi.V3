---
status: In Review
target_release: Beta 2
ado: https://dev.azure.com/jcoliz/YoFiV3/_workitems/edit/2344
parent: Feature 2207 Reports
prd: PRD-REPORTS.md
---

# Technical Design: Financial Summary Report (report-summary)

## Scope

This design covers Story 2344, "User - Views a report summarizing their financial
situation," from [PRD-REPORTS.md](PRD-REPORTS.md).

In scope:

- A dedicated Financial Summary page for the selected workspace and calendar year.
- Annual Income, Taxes, Expenses, and Savings report sections.
- Calculated Net Income and Net Savings sections.
- Responsive two-column layout and reuse of the existing report table.
- Details links from the four report-backed sections to their corresponding
  detailed reports.
- The Expenses report's category-column heading change from `Category` to
  `Expenses`.
- Unit, Application integration, Controller integration, component, and
  functional coverage.

Charts, configurable category depth, month columns, custom reports, budget
comparisons, multi-year reporting, and new transaction drill-down behavior are
outside this story. The summary remains an annual view even after charts or
multi-year reporting are added. Existing report selection and the default
Expenses report remain unchanged.

Both acceptance criteria in Story 2344 are satisfied.

## Architectural Considerations

The summary follows the existing Clean Architecture and BFF flow. `ReportsFeature`
loads and aggregates one tenant-scoped, calendar-year split result set, builds
the four existing annual reports, and composes the two calculated sections.
The browser selects presentation state and renders the returned DTOs; it does
not reproduce report filtering or financial arithmetic.

No entity, persistence, dependency, background work, cache, or ADR is required.
The summary query reuses the current grouped split query. Expected data volume
and the existing one-year performance target do not justify a pre-aggregated
table or cache. The endpoint must materialize only one row per exact category
and month, not full transactions.

## Design Decisions

| Decision | Alternatives considered | Rationale |
| --- | --- | --- |
| Use a persistent Nuxt parent at `/reports`, with `/reports` as the summary index and `/reports/[key]` for one report | Add `/reports/summary`; put all controls only on the detail page | The outer route preserves the report and year selectors for the entire Reports workflow, while nested pages own either the summary or one detailed report. A summary is presentation, not a catalog item. |
| Return one composite BFF response from `GET /api/tenant/{tenantKey:guid}/reports/summary` | Make four report requests from Vue and calculate totals client-side; issue four report requests from a Vue composable | One endpoint gives one tenant/year snapshot, avoids four database executions, and keeps filtering and financial arithmetic authoritative in Application code. |
| Preserve signed split amounts throughout the summary | Display outflow magnitudes and use subtraction; invert Expenses and Taxes in the frontend | Existing report aggregation preserves signs, and the PRD states that unexpected signs remain visible. Net Income is therefore `Income + Taxes`; Net Savings is `Net Income + Expenses`. This was confirmed for this design. |
| Use calculated report-table responses with explicit total percentages | Add special calculation rows to the six tables; calculate percentages in Vue; create a separate calculation-only table component | Reusing `ReportResultDto` lets `ReportsTable` render every section consistently. Explicit `Totals.Percentage` preserves the BFF ownership of arithmetic and supports percentages whose denominator is not the section total. |
| Keep calculated-section drill-down disabled | Produce deep links from calculated rows; point every calculation to the All report | Calculated values span multiple report families and therefore have no single category filter contract. Report-backed sections retain the existing report drill-down behavior. |
| Open Details as `/reports/{reportId}?year={year}` | Keep detail selection local to the summary page; open a modal; use `/reports?report=...` | The route parameter is the canonical report identity, while the year remains query state shared by all report views. Browser history, refresh, copied links, and dynamic-route validation are straightforward. |
| Add a display-only `CategoryHeader` separate from `CategoryRoot` | Set the Expenses report's `CategoryRoot` to `Expenses`; change the label from the summary caller only | `CategoryRoot` currently controls filter-root removal while constructing the category tree. Reusing it as a label would hide the real first-level expense categories. A separate BFF field changes presentation without changing aggregation or the existing route contract. |

## Entities

No entity changes are required. The summary reads existing tenant-scoped
`Transaction` and `Split` rows and derives no new persisted domain state.

## Data

No `DbContext`, entity configuration, migration, index, constraint, value
conversion, or `IDataProvider` capability is added.

The summary uses the existing `IDataProvider` LINQ and execution contracts. It
requires no PostgreSQL Data project or provider implementation change.

## Data Integration Tests

No Data integration tests are required because no schema or EF model changes are
introduced. The tenant-scoped aggregation contract is tested at the Application
integration layer.

## Application Features

### Split aggregation helper

Refactor the existing split aggregation entirely within the Application layer,
in [`ReportsFeature.cs`](../../../src/Application/Features/ReportsFeature.cs),
into a private `GetSplitAmountsAsync(int year)` helper. This is an internal
feature-level extraction that composes the existing `IDataProvider` query and
calls the existing provider execution methods. It must retain all existing
behavior:

1. Validate the requested year between 1 and 9999.
2. Filter parent transactions by `ITenantProvider.CurrentTenant.Id` and by the
   inclusive calendar-year boundaries.
3. Select all transaction splits with category, transaction month, and amount.
4. Group by exact category and month for provider translation.
5. Execute once with `ToListNoTrackingAsync`.

`GetReportAsync` continues to call this helper for one report. `GetSummaryAsync`
calls it once and passes the resulting collection to each of four report builders.
This prevents both client-side evaluation and four repeated provider executions.

### Summary response DTOs

Add the following public DTOs to
[`ReportsDto.cs`](../../../src/Application/Dto/ReportsDto.cs):

```csharp
public record ReportSummaryResultDto(
    int Year,
    IReadOnlyList<ReportSummarySectionDto> LeftSections,
    IReadOnlyList<ReportSummarySectionDto> RightSections);

public record ReportSummarySectionDto(
    string Id,
    string Name,
    string? DetailReportId,
    bool IsCalculated,
    string PercentageLabel,
    ReportResultDto Report);
```

`ReportSummaryResultDto` summary: "An annual financial summary grouped into the
left and right presentation columns." `ReportSummarySectionDto` summary:
"One report-backed or calculated table displayed in the financial summary."

`LeftSections` order is exactly:

1. `income`, detail report `income-detail`;
2. `taxes`, detail report `taxes-detail`;
3. `net-income`, calculated.

`RightSections` order is exactly:

1. `expenses`, detail report `expenses-detail`;
2. `savings`, detail report `savings-detail`;
3. `net-savings`, calculated.

`PercentageLabel` is `% Total` for the four existing reports, `% of Income` for
Net Income, and `% of Net Income` for Net Savings. `IsCalculated` is `true` only
for the final section in each column and controls drill-down rendering.

Add a nullable percentage to the existing totals DTO:

```csharp
public record ReportTotalsDto(
    decimal[]? MonthlyAmounts,
    decimal AnnualTotal,
    decimal? Percentage);
```

`Percentage` is the section's displayed total divided by its applicable
denominator. Ordinary reports return `1` when `AnnualTotal` is nonzero and
`null` when it is zero, matching current footer behavior. The additional
response field is backward compatible with the existing frontend, which ignores
unknown JSON properties.

Add a required `string CategoryHeader` property to `ReportResultDto` immediately
after `CategoryRoot`. Its XMLdoc summary is "Column heading used for the report's
category column." Set it from a new `CategoryColumnHeader` value on the internal
report definition:

| Report definition | Category header |
| --- | --- |
| Income / Income Detail | `Income` |
| Taxes / Taxes Detail | `Taxes` |
| Expenses / Expenses Detail | `Expenses` |
| Savings / Savings Detail | `Savings` |
| Transfers | `Transfer` |
| All / All Detail | `Category` |

The existing `CategoryRoot` retains its structural meaning and remains `null`
for Expenses. The new response property is additive and ignored by the
currently deployed frontend.

### Summary feature

Add this public method to
[`ReportsFeature`](../../../src/Application/Features/ReportsFeature.cs):

```csharp
public Task<ReportSummaryResultDto> GetSummaryAsync(int? year = null);
```

XMLdoc summary: "Gets the current tenant's annual financial summary."

`year` is the selected calendar year; `null` uses the current UTC year. Values
outside 1–9999 throw `ValidationException` for parameter `year` and are mapped
to HTTP 400. All data is tenant-scoped by the shared split query.

After one query:

1. Build the `income`, `taxes`, `expenses`, and `savings` reports at display
   depth 1 with `showMonths=false`.
2. Read only their `Totals.AnnualTotal` values for calculations.
3. Build `net-income = income + taxes`.
4. Build `net-savings = net-income + expenses`.
5. Do not subtract the Savings report from Expenses. Explicit Savings is shown
   for context; it is already part of the residual represented by Net Savings
   along with unclassified cash remaining in accounts.

For Net Income, create rows:

| Row | Annual total | Percentage |
| --- | ---: | ---: |
| Income | Income report total | `Income / Income`, or `null` when Income is zero |
| Taxes | Taxes report total | `Taxes / Income`, or `null` when Income is zero |
| Footer Total | `Income + Taxes` | `Net Income / Income`, or `null` when Income is zero |

For Net Savings, create rows:

| Row | Annual total | Percentage |
| --- | ---: | ---: |
| Net Income | Net Income total | `Net Income / Net Income`, or `null` when Net Income is zero |
| Expenses | Expenses report total | `Expenses / Net Income`, or `null` when Net Income is zero |
| Footer Total | `Net Income + Expenses` | `Net Savings / Net Income`, or `null` when Net Income is zero |

Calculated rows use depth 1, `IsSubtotal=false`, and no monthly amounts. Their
`CategoryPath` and `CategoryName` are both the displayed row name. Calculated
`ReportResultDto.CategoryRoot` is `null`, `CategoryHeader` is `Category`, and
`TransactionCategoryFilter` is `null`. Never silently substitute absolute
values: signed refunds and savings rates greater than 100% remain visible.

### Existing report metadata

Set the internal `expenses` and `expenses-detail` definitions'
`CategoryColumnHeader` to `Expenses`. Keep `CategoryRoot=null`, the
`ReportCategoryFilter.Expenses` inclusion rule, and the
`TransactionCategoryFilter` value unchanged. For these report IDs, table and
summary category-column headings become `Expenses` without removing top-level
expense categories from the result tree; "All" reports display `Category`.

## Application Integration Tests

Extend
[`ReportsFeatureTests.cs`](../../../tests/Integration.Application/Tests/Reports/ReportsFeatureTests.cs)
with:

1. `GetSummaryAsync_UsesOneTenantAndCalendarYearAndBuildsSignedSections`
   — "Composes annual income, taxes, expenses, savings, and calculated totals
   from only the current tenant and calendar year."
   - Seed all four report families at January 1 and December 31, one outside-year
     row, and matching rows in another tenant.
   - Verify each section's annual total, left/right order, detail report IDs,
     Net Income arithmetic, and Net Savings arithmetic.
   - This proves EF Core translates the shared grouped split query and applies
     tenant/date predicates; mocked or LINQ-to-Objects unit tests cannot prove
     that provider contract.
2. Extend the fixture's query verification only if the data-provider abstraction
   can observe executions; otherwise use an Application unit test to verify the
   summary invokes the shared provider result once. Do not add a database-only
   test merely to count method calls.

## Controllers

Add this literal route to
[`ReportsController.cs`](../../../src/Controllers/ReportsController.cs):

| Method | Route | Tenant role | Request body | Success response | Error responses |
| --- | --- | --- | --- | --- | --- |
| GET | `/api/tenant/{tenantKey:guid}/reports/summary?year={int?}` | Viewer or above | None | `200 ReportSummaryResultDto` | `400` for an invalid year or model-binding failure; `401`/`403` from existing auth; `500` for an unhandled failure. All errors are `ProblemDetails`. |

Action summary XMLdoc: "Gets the tenant's annual income, expense, and savings
summary." Parameter XMLdoc describes `year` as the calendar year or current UTC
year when omitted. The action validates nothing itself and delegates directly
to `ReportsFeature.GetSummaryAsync(year)`.

Add `[LoggerMessage]` partial methods:

- Event 5, Debug: `"{Location}: Starting financial summary for {Year}"`.
- Event 6, Information: `"{Location}: OK financial summary for {Year}"`.

Use the resolved response year in the success event. Do not log tenant keys,
categories, amounts, or calculated values.

No new exception mapping is required. `ValidationException` already maps to 400.
The literal `summary` route takes precedence over `{reportId}`. The endpoint is
additive: existing `/available`, `/years`, and `/{reportId}` contracts are
unchanged. The summary does not appear in `/available`, so the currently deployed
frontend cannot offer an unsupported report.

Regenerate the TypeScript client with
[`Generate-ApiClient.ps1`](../../../scripts/Generate-ApiClient.ps1). The new
frontend calls `ReportsClient.getSummary(year, tenantKey)`.

## Controller Integration tests

Extend
[`ReportsControllerTests.cs`](../../../tests/Integration.Controller/ReportsControllerTests.cs):

1. `GetSummary_AsViewer_ReturnsOrderedAnnualSections`
   — “Returns the left and right annual summary sections for a Viewer.”
   - Seed income, taxes, expenses, and savings in a dedicated tenant and request
     `GET /api/tenant/{tenantKey}/reports/summary?year=2034`.
   - Expect 200 JSON, no monthly arrays, the six section IDs in order,
     calculated totals, detail IDs, and percentage labels.
2. `GetSummary_WithoutAuthentication_ReturnsUnauthorized`
   — “Requires authentication for the financial summary endpoint.”
   - Request the route without authentication and expect 401 Problem Details.
3. `GetSummary_WithoutTenantAccess_ReturnsForbidden`
   — “Does not disclose summary data to a user without tenant access.”
   - Create a client authorized for another tenant and expect 403 Problem Details.
4. `GetSummary_InvalidYear_Returns400ProblemDetails`
   — “Rejects an invalid summary calendar year.”
   - Request `?year=0` and `?year=not-a-year`; expect 400 and the existing
     validation shape.

## Front End

Refactor the existing
[`app/pages/reports.vue`](../../../src/FrontEnd.Nuxt/app/pages/reports.vue)
into the persistent Reports route shell. Keep its page metadata, authentication
guard, workspace selection, catalog discovery, year discovery, Report selector,
Year selector, `ErrorDisplay`, and loading state for discovery.

The shell renders
[`app/pages/reports/index.vue`](../../../src/FrontEnd.Nuxt/app/pages/reports/index.vue)
or
[`app/pages/reports/[key].vue`](../../../src/FrontEnd.Nuxt/app/pages/reports/[key].vue)
through `<NuxtPage>`. The Report selector remains visible on both routes. Add a
leading `Summary` option with the empty string as its selection value; it is
frontend navigation state and must not be added to `ReportDefinitionDto` or the
built-in catalog.
Actual report options follow catalog order. The selector displays `Summary` on
the index route and the route's report ID on a detail route. Selecting Summary
navigates to `/reports?year={year}`; selecting a report navigates to
`/reports/{reportId}?year={year}`.

Keep the Year selector visible in the shell. It continues to use the
workspace-wide `userPreferences` key and remains shared by summary and every
detail route. Year changes replace the current child route's `year` query so
refresh and copied links preserve the selected year.

Add
[`app/pages/reports/index.vue`](../../../src/FrontEnd.Nuxt/app/pages/reports/index.vue)
with JSDoc summary: "Displays the selected workspace's annual financial
summary." It inherits page metadata and authentication behavior from the parent
and has no `order` metadata. Render `Financial Summary` as the child heading.
Its `/reports` index route remains the Reports menu destination through the
parent shell.

The page:

1. Injects the shell's ready state, current tenant key, selected year, and year
   availability rather than rediscovering metadata.
2. Calls `ReportsClient.getSummary(year, tenantKey)` whenever the ready tenant or
   year changes. A valid year with no matching data still displays all six
   zero-value sections.
3. Clears stale content while loading and uses the existing latest-request-wins
   guard for tenant, year, route, and unmount changes.
4. Renders a child loading state, `ErrorDisplay`, and Retry for the summary
   request. Catalog and year failures remain owned by the shell.

### Shared route-shell context

> [!IMPORTANT]
> This part I need to review and understand more deeply.
> Everything else I'm happy with.

Add
[`app/composables/useReportWorkspace.ts`](../../../src/FrontEnd.Nuxt/app/composables/useReportWorkspace.ts).
JSDoc summary: "Provides report catalog, workspace-year, and route state to
nested Reports pages."

Export two functions:

```ts
export function provideReportWorkspace(): ReportWorkspaceContext
export function useReportWorkspace(): ReportWorkspaceContext
```

The context exposes:

| Member | Type | Meaning |
| --- | --- | --- |
| `tenantKey` | `ComputedRef<string>` | Active workspace key. |
| `definitions` | `Ref<ReportDefinitionDto[]>` | Ordered built-in catalog. |
| `years` | `Ref<number[]>` | Available calendar years. |
| `selectedYear` | `Ref<number | undefined>` | Effective workspace year. |
| `ready` | `Ref<boolean>` | Metadata load completed successfully. |
| `selectReport` | `(reportId: string \| null) => Promise<void>` | Navigate to Summary for `null`, otherwise a detail route. |
| `selectYear` | `(year: number) => Promise<void>` | Persist and replace the current route's year query. |

The parent calls `provideReportWorkspace` once and renders the selectors after
authentication. Nested pages call `useReportWorkspace`. Do not create a second
Pinia store or duplicate catalog/year API calls.

### Report selection controls

Add
[`app/components/reports/SelectionControls.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/SelectionControls.vue),
auto-imported as `ReportsSelectionControls`. JSDoc summary: "Selects Summary or
a built-in report and the shared workspace year."

Props:

| Prop | Type | Meaning |
| --- | --- | --- |
| `definitions` | `ReportDefinitionDto[]` | Ordered report options. |
| `years` | `number[]` | Available calendar years. |
| `selectedReportId` | `string` | Current report ID, or the empty string for Summary. |
| `selectedYear` | `number | undefined` | Effective shared year. |
| `disabled` | `boolean` (default `false`) | Disables both selectors during a metadata refresh. |

Emits:

| Event | Payload | Meaning |
| --- | --- | --- |
| `update:selectedReportId` | `string` | Empty for Summary, otherwise a catalog report ID. |
| `update:selectedYear` | `number` | Newly selected workspace year. |

The component renders the stable HTML IDs `report-selection` and
`report-year-selection`. The parent shell handles emitted values by calling the
context navigation methods.

Update
[`DisplayControls.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/DisplayControls.vue)
to own only Depth, Display, and Reset. Remove its catalog, year, report
selection, and navigation events. Its `ReportsDisplayControls` auto-import name
is unchanged. This separates persistent route controls from report-specific
presentation controls and keeps the latter off the summary index.

Add
[`app/components/reports/Summary.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/Summary.vue),
auto-imported as `ReportsSummary`, with JSDoc summary: "Renders the two-column
collection of financial summary sections."

Props:

| Prop | Type | Meaning |
| --- | --- | --- |
| `summary` | `ReportSummaryResultDto` | Ordered left/right section collections and year. |

It renders each side as a Bootstrap `col-12 col-lg-6`. Each section shows a
heading, its table, and a Details link only when `DetailReportId` is present.
Details links point to:

```text
/reports/{detailReportId}?year={summary.Year}
```

Add
[`app/components/reports/SummarySection.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/SummarySection.vue),
auto-imported as `ReportsSummarySection`, with JSDoc summary: "Displays one
financial summary table and its optional detailed-report link."

Props:

| Prop | Type | Meaning |
| --- | --- | --- |
| `section` | `ReportSummarySectionDto` | Table data, calculation status, percentage label, and optional detail report ID. |
| `year` | `number` | Calendar year included in the Details link. |

The section component uses the backend section ID as its
`data-test-id`. For example, the Income section is
`<section data-test-id="income">` and contains a plain `<h2>Income</h2>`.
These values are unique among each column's section siblings. The heading is
identified semantically within that parent and needs no independent locator.

The component renders
[`ReportsTable`](../../../src/FrontEnd.Nuxt/app/components/reports/Table.vue)
with `percentageLabel=section.percentageLabel`,
`totalLabel="Total"`, and `drilldownEnabled=!section.isCalculated`. Existing
standalone report behavior remains the default: `% Total`, `Grand total`, and
drill-down enabled.

Update `ReportsTable` props:

| Prop | Type | Default | Meaning |
| --- | --- | --- | --- |
| `percentageLabel` | `string` | `% Total` | Percentage-column header. |
| `totalLabel` | `string` | `Grand total` | Footer row label. |
| `drilldownEnabled` | `boolean` | `true` | Whether report values render as transaction links. |

Its JSDoc summary remains "Displays an annual report with optional monthly
columns, category hierarchy, and totals." Footer percentage uses
`report.totals.percentage`; it no longer infers 100% from a nonzero total. When
`drilldownEnabled` is false, render the same values as plain text and omit all
drill-down `data-test-id` elements and anchors. The first category-column
heading uses `report.categoryHeader`, falling back to
`report.categoryRoot ?? 'Category'` only for responses produced before that
field existed.

The new
[`app/pages/reports/[key].vue`](../../../src/FrontEnd.Nuxt/app/pages/reports/[key].vue)
page has JSDoc summary: "Displays one built-in report selected by its route
parameter." It keeps authenticated-workspace behavior but has no `order`
metadata, so the dynamic route is not a separate top-level navigation item.
Read `[key]` as the selected report ID. Use the shell-provided catalog to validate
the value: an unknown ID shows a not-found `Load Failed` state and does not
request a report. `/reports/expenses` is the canonical default detail route when
a caller needs to open a report rather than the summary.

The parent shell resolves `year` from the query string before the saved workspace
preference. A requested year must be present in year availability; an absent or
invalid query value uses the saved/default year. The shell keeps the valid
effective year in the query string so either child route remains shareable.

The shell's Report select calls `selectReport`; it therefore changes child route
without remounting the Reports shell or rediscovering metadata. The dynamic page
retains the existing Depth, Display, and Reset controls because those settings
are specific to one report. The latest-request-wins guard covers report, year,
workspace, and route changes. A valid `[key]` always takes precedence over the
previously saved report ID; a successful selection updates that saved ID.

Navigation links and onboarding copy that intend to open detailed reports must
target a specific report route. Links that conceptually open the report overview
continue to target `/reports`. Existing functional report scenarios can first
visit `/reports`, then select the desired report through the always-visible
shell selector without changing their `I select the ... report` step.

### Test IDs

| Locator hierarchy | Element | Purpose |
| --- | --- | --- |
| `reports-page` | Reports shell root `<section>` | Scope all Reports page locators and the persistent shell. |
| ├─ `report-selection-controls` | Selection controls container | Scope the shared route and year controls. |
| │&nbsp;&nbsp;├─ `#report-selection` | Report `<select>` | Select Summary or a catalog report. |
| │&nbsp;&nbsp;└─ `#report-year-selection` | Year `<select>` | Select the shared workspace year. |
| ├─ `loading` | Shell or child loading status | Verify catalog, year, summary, or detail loading. |
| ├─ `report-result` | Loaded child content | Scope the active Summary or detail result. |
| │&nbsp;&nbsp;└─ `report-summary` | Summary collection | Scope the complete six-section summary. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;├─ `left-column` | Left layout column | Scope Income, Taxes, and Net Income sections. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;│&nbsp;&nbsp;└─ `{section.id}` (`income`, `taxes`, `net-income`, etc.) | One summary `<section>` | Scope one named section heading, table, and Details link. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;│&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;├─ `<h2>` | Section heading | Identify Income, Taxes, Net Income, Expenses, Savings, or Net Savings. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;│&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;├─ `details` | Details `<a>` | Open the corresponding detail report when present. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;│&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;└─ `report-table` | Existing report `<table>` | Scope that section's rows and totals. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;│&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;├─ `report-row` | One category/calculation `<tr>` | Verify category rows and calculated source rows. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;│&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;└─ `report-grand-total` | Footer total `<td>` | Verify the section's total. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;└─ `right-column` | Right layout column | Scope Expenses, Savings, and Net Savings sections. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;└─ `section` | One summary section | Repeat the same scoped `section` contract for the right column. |
| │&nbsp;&nbsp;└─ `report-display-controls` | Detail-only controls container | Scope report-specific depth, period, and reset controls. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;├─ `report-depth-selector` | Depth `<select>` | Select category depth. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;├─ `report-period-selector` | Display `<select>` | Select annual or monthly display. |
| │&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;└─ `report-reset` | Reset `<button>` | Restore that report's definition defaults. |

The scoped section-ID, `details`, `left-column`, and `right-column` names replace
the longer page-prefixed test IDs originally proposed. Stable HTML `id` values
identify the two global selectors; new `data-test-id` values are used only for
containers or repeated elements that semantic selection cannot scope reliably.
Each known section uses its section ID as a scoped `data-test-id`: `income`,
`taxes`, `net-income`, `expenses`, `savings`, or `net-savings`. These values are
unique among section siblings in their parent column and do not need to be
globally unique. Tests select the known `data-test-id` and separately verify the
scoped `<h2>` text when validating its visible label. The `right-column`
sections contain the same child hierarchy as
the `left-column` sections; the abbreviated final row avoids duplicating the
entire subtree.

## Component Tests

Extend
[`reports.test.ts`](../../../src/FrontEnd.Nuxt/tests/reports.test.ts):

| Test name | Required behavior |
| --- | --- |
| `renders report footer percentages from response metadata` | A calculated footer percentage is shown exactly from `ReportTotalsDto.Percentage`; zero denominator renders an em dash. |
| `renders calculated tables without transaction drill-down links` | `drilldownEnabled=false` preserves all values, custom labels, and removes every drill-down anchor. |
| `uses the Expenses category heading` | Existing and summary Expenses reports show `Expenses` as the first column header. |
| `uses the detail route parameter before saved report preferences` | A valid `key` selects that report regardless of the saved selection. Changing the selector navigates to the new key route and retains the year. |
| `uses a valid detail year query before saved preferences` | A valid `year` query selects that year and is retained by year/report navigation; invalid or unavailable years recover to saved/default behavior. |
| `keeps global selectors in the Reports shell` | Summary and detail routes expose the same Report and Year selectors; changing Report updates the child route without rediscovering catalog or year metadata. |
| `limits display controls to detail reports` | Summary renders no Depth, Display, or Reset controls; a detail report retains them. |

Add focused tests in a new
`report-summary.test.ts` beside the existing report tests:

| Test name | Required behavior |
| --- | --- |
| `requests one summary for the restored workspace year` | Page passes the existing workspace year and tenant key to `getSummary`, and persists the backend default when no valid saved year exists. |
| `places sections in the required left and right order` | `ReportsSummary` renders the BFF order unchanged in its two columns. |
| `links report-backed sections to the matching detail report` | Every Details link contains the expected report ID and summary year; calculated sections emit no link. |
| `shares year changes with regular reports` | Year selection updates the existing workspace settings key, not a summary-specific key. |
| `shows summary errors and retries the same request` | API and storage failures use the established error display; Retry reuses the selected year without rediscovering unrelated report catalog state. |
| `ignores stale summary requests` | Rapid year/workspace changes and unmount do not render or persist an older response or failure. |

Do not add assertions for Bootstrap layout classes, exact HTML nesting, or
currency formatting.

Update the existing report functional scenarios so workflows requiring a table
first open `/reports/expenses` (or another specific report route) rather than
assuming that `/reports` is the detail page. Keep the existing report selector
contract in the detail page. The summary scenarios below enter through
`/reports`.

## Functional Tests

Add the following scenarios to
[`Reports.feature`](../../../tests/Functional/Features/Reports.feature), in
priority order. New step phrases are marked `# NEW`.
The Summary and detail routes share the shell's existing `I select report year
2025` step; do not add a summary-specific year step.

```gherkin
@pri:1
@category:story-2344
Scenario: View the annual financial summary
  Given I have a workspace with the following transactions:
    | Date       | Payee       | Amount   | Category          |
    | 2025-01-15 | Employer    | 1000.00  | Income:Salary     |
    | 2025-01-20 | Revenue     | -100.00  | Taxes:Income      |
    | 2025-02-10 | Supermarket | -400.00  | Food:Groceries    |
    | 2025-02-15 | Bank        | -200.00  | Savings:Emergency |
  When user visits the "Financial Summary" page # NEW
  And I select report year 2025
  Then the Income summary total should be 1000.00 # NEW
  And the Taxes summary total should be -100.00 # NEW
  And the Net Income summary total should be 900.00 # NEW
  And the Expenses summary total should be -400.00 # NEW
  And the Savings summary total should be -200.00 # NEW
  And the Net Savings summary total should be 500.00 # NEW

@pri:1
@category:story-2344
Scenario: Open the detailed report behind a summary section
  Given I have a workspace with a transaction:
    | Date       | Payee    | Amount  | Category      |
    | 2025-03-15 | Employer | 1000.00 | Income:Salary |
  When user visits the "Financial Summary" page # NEW
  And I select report year 2025
  And I open the Income summary details # NEW
  Then the displayed report should be "Income Detail"
  And the report year should be 2025
  And the report should include the category Salary

@pri:2
@category:story-2344
Scenario: Calculated percentages use signed summary totals
  Given I have a workspace with the following transactions:
    | Date       | Payee       | Amount  | Category       |
    | 2025-04-15 | Employer    | 1000.00 | Income:Salary  |
    | 2025-04-20 | Tax payment | -250.00 | Taxes:Federal  |
    | 2025-05-01 | Store       | -600.00 | Home:Supplies  |
  When user visits the "Financial Summary" page # NEW
  And I select report year 2025
  Then the Net Income summary total should be 750.00 # NEW
  And the Net Income summary percentage should be 75.00% # NEW
  And the Net Savings summary total should be 150.00 # NEW
  And the Net Savings summary percentage should be 20.00% # NEW

@pri:2
@category:story-2344
Scenario: Summary calculations show undefined percentages when the denominator is zero
  Given I have a workspace with a transaction:
    | Date       | Payee    | Amount  | Category       |
    | 2025-06-15 | Tax paid | -100.00 | Taxes:Federal  |
  When user visits the "Financial Summary" page # NEW
  And I select report year 2025
  Then the Net Income summary percentage should be unavailable # NEW
  And the Net Savings summary percentage should be unavailable # NEW
```

Implement step scoping from `reports-page` through `report-result`,
`report-summary`, its `left-column` or `right-column`, and
`{sectionId}`. Within that section, scope `report-table` or `details`;
do not rely on table position or duplicate Details link order. When a step is
also intended to validate the visible name, assert the section's `<h2>` text.
The Details scenario must verify the generated detail link by navigating
through the browser. Follow
[`tests/Functional/README.md`](../../../tests/Functional/README.md); do not run
against Aspire and do not stop containers.

## Open Questions

- None.

## Completion Checklist

- [ ] Every Story 2344 acceptance criterion is traceable to this design.
- [ ] Every section is present, including explicit statements for untouched layers.
- [ ] The endpoint documents tenant role, request parameters, response, and error statuses.
- [ ] Signed Net Income and Net Savings arithmetic is covered in Application and functional tests.
- [ ] No entity, migration, index, constraint, or data-provider capability is introduced.
- [ ] Backend-first deployment remains compatible with the existing report frontend.
- [ ] Every new test ID used by the Gherkin appears in the Test IDs table.
- [ ] Every Gherkin scenario places all `When` steps before every `Then` step.
- [ ] New functional steps are marked `# NEW`.
- [ ] No unresolved placeholders or deferred implementation decisions appear.
- [ ] Open Questions is empty.
- [ ] All relative links resolve to existing files or files named for this design.
