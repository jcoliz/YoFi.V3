---
status: Draft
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
| Add a dedicated `/reports/summary` page rather than adding Summary to the existing report catalog | Insert a synthetic Summary item into `ReportDefinitionDto`; replace the current Reports page with a summary landing page | A new page can be deployed after the backend without teaching an old frontend about a catalog item whose response shape it cannot request. It also preserves Expenses as the existing default report. |
| Return one composite BFF response from `GET /api/tenant/{tenantKey:guid}/reports/summary` | Make four report requests from Vue and calculate totals client-side; issue four report requests from a Vue composable | One endpoint gives one tenant/year snapshot, avoids four database executions, and keeps filtering and financial arithmetic authoritative in Application code. |
| Preserve signed split amounts throughout the summary | Display outflow magnitudes and use subtraction; invert Expenses and Taxes in the frontend | Existing report aggregation preserves signs, and the PRD states that unexpected signs remain visible. Net Income is therefore `Income + Taxes`; Net Savings is `Net Income + Expenses`. This was confirmed for this design. |
| Use calculated report-table responses with explicit total percentages | Add special calculation rows to the six tables; calculate percentages in Vue; create a separate calculation-only table component | Reusing `ReportResultDto` lets `ReportsTable` render every section consistently. Explicit `Totals.Percentage` preserves the BFF ownership of arithmetic and supports percentages whose denominator is not the section total. |
| Keep calculated-section drill-down disabled | Produce deep links from calculated rows; point every calculation to the All report | Calculated values span multiple report families and therefore have no single category filter contract. Report-backed sections retain the existing report drill-down behavior. |
| Open Details in the same Reports page in a new view state | Open a modal; duplicate report rendering on the summary page | A normal `NuxtLink` to `/reports?report=...&year=...` gives a stable, shareable affordance and reuses the existing detailed report page. |
| Add a display-only `CategoryHeader` separate from `CategoryRoot` | Set the Expenses report's `CategoryRoot` to `Expenses`; change the label from the summary caller only | `CategoryRoot` currently controls filter-root removal while constructing the category tree. Reusing it as a label would hide the real first-level expense categories. A separate BFF field changes presentation without changing aggregation or the existing route contract. |

## Entities

No entity changes are required. The summary reads existing tenant-scoped
`Transaction` and `Split` rows and derives no new persisted domain state.

## Data

No `DbContext`, entity configuration, migration, index, constraint, value
conversion, or `IDataProvider` capability is added.

Refactor the existing split aggregation in
[`ReportsFeature.cs`](../../../src/Application/Features/ReportsFeature.cs) into a
private `GetSplitAmountsAsync(int year)` helper. It must retain all existing
behavior:

1. Validate the requested year between 1 and 9999.
2. Filter parent transactions by `ITenantProvider.CurrentTenant.Id` and by the
   inclusive calendar-year boundaries.
3. Select all transaction splits with category, transaction month, and amount.
4. Group by exact category and month in EF Core.
5. Execute once with `ToListNoTrackingAsync`.

`GetReportAsync` continues to call this helper for one report. `GetSummaryAsync`
calls it once and passes the resulting collection to each of four report builders.
This prevents both client-side database evaluation and four repeated queries.

## Data Integration Tests

No Data integration tests are required because no schema or EF model changes are
introduced. The tenant-scoped aggregation contract is tested at the Application
integration layer.

## Application Features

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

Add [`app/pages/reports/summary.vue`](../../../src/FrontEnd.Nuxt/app/pages/reports/summary.vue)
with JSDoc summary: "Displays the selected workspace's annual financial
summary." Set page metadata title `Financial Summary`, authenticated workspace
behavior, and a menu order immediately before the existing Reports page.

The page:

1. Requires an authenticated user and active workspace using the same guards and
   empty-workspace state as [`reports.vue`](../../../src/FrontEnd.Nuxt/app/pages/reports.vue).
2. Loads `ReportsClient.getAvailableYears(tenantKey)` on workspace changes.
3. Resolves and persists the selected year through the existing workspace-wide
   `userPreferences:tenant:{tenantKey}:reports:settings` key. Summary and regular
   reports therefore share a year.
4. Renders a labeled Year select, loading state, `ErrorDisplay`, and Retry. A
   valid year with no matching data still returns and displays six zero-value
   sections.
5. Calls `ReportsClient.getSummary(year, tenantKey)`. Clear stale summary
   content while loading.
6. Uses the existing latest-request-wins version guard so year, workspace, and
   unmount changes ignore stale successes and failures.
7. On year or preference failure, use `Load Failed` or `Persistence Failed` with
   the existing report-page messages and retry behavior.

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
/reports?report={detailReportId}&year={summary.Year}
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

Update [`reports.vue`](../../../src/FrontEnd.Nuxt/app/pages/reports.vue) to
consume optional `report` and `year` query parameters before saved preferences.
A requested report must exist in the current catalog; otherwise use the existing
saved/default selection. A requested year must exist in the availability list;
otherwise use the saved/default year. Once a valid detail view starts loading,
remove these query parameters with `replace` navigation so later selector
changes are not overwritten on reload. The normal `/reports` behavior is
otherwise unchanged.

### Test IDs

| data-test-id | Element | Purpose |
| --- | --- | --- |
| `report-summary` | Summary collection | Locates the complete loaded summary. |
| `report-summary-year-selector` | Year select | Selects and restores the summary year. |
| `report-summary-left-column` | Left layout column | Scopes Income, Taxes, and Net Income sections. |
| `report-summary-right-column` | Right layout column | Scopes Expenses, Savings, and Net Savings sections. |
| `report-summary-section` | One section container | Scopes one named table. Repeated siblings may share the value. |
| `report-summary-section-heading` | Section heading | Locates the visible section name. |
| `report-summary-details` | Details link | Opens the section's corresponding detail report. |
| `report-summary-loading` | Loading status | Verifies summary loading state. |
| `report-table` | Existing report table | Reuses the table contract within each section. |
| `report-grand-total` | Existing footer total amount | Locates the section's total; scoped through its section. |

## Component Tests

Extend
[`reports.test.ts`](../../../src/FrontEnd.Nuxt/tests/reports.test.ts):

| Test name | Required behavior |
| --- | --- |
| `renders report footer percentages from response metadata` | A calculated footer percentage is shown exactly from `ReportTotalsDto.Percentage`; zero denominator renders an em dash. |
| `renders calculated tables without transaction drill-down links` | `drilldownEnabled=false` preserves all values, custom labels, and removes every drill-down anchor. |
| `uses the Expenses category heading` | Existing and summary Expenses reports show `Expenses` as the first column header. |
| `handles detail query parameters before saved report preferences` | Valid `report` and `year` values select the requested detail view, then query parameters are cleared with replace navigation. |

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

## Functional Tests

Add the following scenarios to
[`Reports.feature`](../../../tests/Functional/Features/Reports.feature), in
priority order. New step phrases are marked `# NEW`.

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
  And I select summary report year 2025 # NEW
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
  And I select summary report year 2025 # NEW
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
  And I select summary report year 2025 # NEW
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
  And I select summary report year 2025 # NEW
  Then the Net Income summary percentage should be unavailable # NEW
  And the Net Savings summary percentage should be unavailable # NEW
```

Implement step scoping through `report-summary-section-heading` followed by the
section's `report-table`; do not rely on table position or duplicate Details
button order. The Details scenario must verify the generated detail link by
navigating through the browser. Follow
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
