---
status: Implemented
target_release: Beta 2
ado: User Story 2345
parent: Feature 2207 Reports
prd: PRD-REPORTS.md
---

# Technical Design Document: Report Multi-Year History

## Scope

This design covers Story 2345, “User - Views complete history of income/expenses
over multiple years (report-years),” from [PRD-REPORTS.md](PRD-REPORTS.md).

In scope:

- Add a `Multi-year` choice to the existing report period/display selector.
- Add continuous calendar-year columns, in ascending order, to built-in reports.
- Let the user choose inclusive start and end years. Before a saved range exists,
  default to the earliest and latest years represented by committed workspace
  transactions.
- Preserve report selection, category depth, hierarchy, row ordering, percentages,
  totals, reset behavior, and transaction drill-down for the selected range.
- Persist the multi-year range per report and per tenant/workspace.
- Keep existing annual and monthly report requests and responses working.

Excluded:

- The financial Summary remains annual-only and continues to use the workspace's
  selected year.
- Stories 2343 (charts), 2280 (custom reports), and Story 5 (budget reports) are
  not implemented. This story exposes no chart mode for a multi-year report.
- Story 2346's transaction filter model is not redesigned. Multi-year cells use
  the existing drill-down URL contract, extended only to represent an inclusive
  date range.

No Story 2345 acceptance criterion is intentionally omitted.

## Architectural Considerations

This extends the existing BFF report pipeline:
[`ReportsController`](../../../src/Controllers/ReportsController.cs) remains thin,
[`ReportsFeature`](../../../src/Application/Features/ReportsFeature.cs) owns
validation and aggregation, and the Nuxt report components render the BFF result.
No new dependency, cross-cutting component, cache, background work, ADR, or entity
is required.

The multi-year query remains tenant-scoped and grouped in PostgreSQL by category,
year, and month. It materializes one small amount group per category/year/month,
not transaction or split entities. The category hierarchy is then assembled in
Application as it is today. This preserves the PRD's existing direct category
aggregation while meeting the `<2s` multi-year target without speculative
denormalization. If profiling a representative large workspace misses that target,
measure and optimize the SQL/EF plan before adding schema or caching.

## Design Decisions

| Decision | Alternatives considered | Rationale |
| --- | --- | --- |
| Represent period mode as a `ReportPeriodMode` enum in C# while retaining the nullable `showMonths` request parameter | Use an unvalidated string parameter; replace `showMonths` immediately | The enum removes invalid Application states and publishes a finite OpenAPI contract. The legacy boolean remains optional for the currently deployed frontend. |
| Add nullable `YearlyAmounts`, `YearColumns`, `StartYear`, and `EndYear` response fields rather than changing `MonthlyAmounts` or `AnnualTotal` | Replace the matrix shape with a generic period array; return a separate endpoint/DTO | Additive fields keep existing annual/monthly consumers valid. `AnnualTotal` retains its serialized name for compatibility but represents the total of the effective selected period. |
| Store multi-year ranges in the existing per-report/per-tenant display settings; leave the workspace-wide `year` unchanged | Store the range beside the workspace year; derive it from the annual selector | Multi-year is a display mode belonging to one report. Returning to annual/monthly restores the previously saved workspace year without changing it. |
| Default the range from committed transaction years and include every year between the endpoints | Use the year-discovery list, including the synthetic current year; display only years with transactions | “All known time” means the inclusive transaction timeframe. Gap years are real report columns with zero values, while an empty workspace uses the backend's current-year default. |
| Offer every year between the earliest and latest discovered year as a range endpoint | Offer only years represented in the sparse `ReportYearsDto.Years` list | Users must be able to narrow a range to a gap year without manufacturing an out-of-band year entry. |
| Sort categories by their signed total across the selected range | Sort by the end year or by absolute total | Existing report ordering uses its effective report-period total. Applying that rule to the range preserves the meaning of the report's sort direction. |
| Keep chart controls unavailable in multi-year mode | Add a multi-year chart implementation | The PRD explicitly forbids charts for this report mode, and no compatible chart contract is part of this story. |
| Extend existing drill-down links with year/range dates | Disable links in multi-year mode; parse displayed headings | A year cell drills to that year, and a row/period total drills to the complete selected range. This preserves existing report behavior without duplicating category rules. |

## Entities

No entity changes are required. The feature reads existing tenant-scoped
`Transaction` and `Split` rows and uses the transaction `Date` as the year/month
source.

## Data

No `DbContext`, migration, entity configuration, index, constraint, value
conversion, or `IDataProvider` interface change is required.

The existing query is changed from one calendar-year interval to an inclusive
start/end-year interval:

- filter on the current `TenantId`;
- filter from January 1 of the effective start year through December 31 of the
  effective end year;
- project split category, transaction year, transaction month, and amount;
- group by category/year/month and sum amounts in PostgreSQL.

No provider method is added because the existing `ToListNoTrackingAsync` operation
already materializes the grouped query result.

## Data Integration Tests

No Data integration tests are required because there are no schema, migration, EF
model, index, or provider-interface changes. Translation of the changed report
query is covered by Application integration tests.

## Application Features

### Year availability contract

Update `ReportYearsDto` in
[`ReportsDto.cs`](../../../src/Application/Dto/ReportsDto.cs):

```csharp
public sealed record ReportYearsDto(
    [property: Required] IReadOnlyList<int> Years,
    [property: Required] int DefaultYear,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? FirstTransactionYear,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? LastTransactionYear);
```

Summary: available report years plus the committed-transaction range. `Years`
retains its existing unique descending list of transaction years plus the current
UTC year. `FirstTransactionYear` and `LastTransactionYear` are the ascending
inclusive transaction-only bounds and are omitted for an empty workspace.
`DefaultYear` retains its existing current-UTC-year meaning.

Update
[`ReportsFeature.GetAvailableYearsAsync`](../../../src/Application/Features/ReportsFeature.cs):

- execute the existing tenant-scoped distinct-year query once;
- capture `Min` and `Max` before adding the current year;
- return the transaction bounds together with the existing availability list;
- for an empty workspace return null transaction bounds and only the current year.

### Report request and result contract

Add this public enum to
[`ReportsDto.cs`](../../../src/Application/Dto/ReportsDto.cs):

```csharp
[JsonConverter(typeof(JsonStringEnumConverter<ReportPeriodMode>))]
public enum ReportPeriodMode
{
    [JsonStringEnumMemberName("annual")]
    Annual,

    [JsonStringEnumMemberName("months")]
    Months,

    [JsonStringEnumMemberName("multiYear")]
    MultiYear
}
```

Summary: selects an annual total, twelve monthly columns, or an inclusive
multi-year matrix. The enum is serialized as the documented string values rather
than numeric JSON values. ASP.NET Core binds query values to the enum
case-insensitively, so `periodMode=multiYear` reaches the Feature as
`ReportPeriodMode.MultiYear`.

Change the public report method to:

```csharp
Task<ReportResultDto> GetReportAsync(
    string reportId,
    int? year = null,
    int? displayDepth = null,
    bool? showMonths = null,
    ReportPeriodMode? periodMode = null,
    int? startYear = null,
    int? endYear = null);
```

Summary: gets a tenant's built-in report for one calendar year, for twelve months,
or for an inclusive multi-year range. Parameters `reportId` and `displayDepth`
retain their existing meanings. `year` applies only to annual/monthly modes.
`periodMode` is the enum-defined annual, monthly, or multi-year mode. Unknown
query values are rejected by MVC model binding before the Feature executes.
`startYear` and `endYear` apply only to multi-year mode.

Resolution rules:

1. When `periodMode` is omitted, a supplied `showMonths` selects `months` or
   `annual`; when both are omitted, preserve the report definition's existing
   month default. This is the legacy frontend path.
2. When `periodMode=multiYear`, derive omitted range endpoints from the tenant's
   first/last committed transaction year. If both are absent, use `DefaultYear`.
   The workspace `year` parameter is ignored in this mode.
3. Build `YearColumns` as every integer from `StartYear` through `EndYear`,
   ascending, including years with no transactions.
4. When `periodMode=annual` or `months`, reject `startYear` or `endYear` values.
5. Validate a supplied `showMonths` only for consistency with `periodMode`;
   `annual` conflicts with `true`, and `months` conflicts with `false`.

Exceptions:

- `KeyNotFoundException`: `reportId` is not in the built-in catalog.
- `ValidationException("startYear" | "endYear", "Year must be between 1 and 9999.")`:
  a range endpoint is outside the calendar range.
- `ValidationException("endYear", "End year must be greater than or equal to start year.")`:
  the range is inverted.
- `ValidationException("displayDepth", "Display depth must be at least 1.")`:
  depth is below one.
- `ValidationException("showMonths", "showMonths conflicts with periodMode.")`:
  legacy and explicit modes disagree.

Extend `ReportResultDto` with additive trailing properties:

```csharp
public record ReportResultDto(
    string Id,
    string Name,
    string? CategoryRoot,
    string CategoryHeader,
    int Year,
    int DisplayDepth,
    bool HasMonthColumns,
    IReadOnlyList<ReportRowDto> Rows,
    ReportTotalsDto Totals,
    string? TransactionCategoryFilter,
    ReportPeriodMode PeriodMode,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? StartYear = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? EndYear = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<int>? YearColumns = null);
```

Summary: period-aware report rows, columns, and explicit totals. `Year` remains the
selected year for annual/monthly modes and equals `EndYear` in multi-year mode for
backward-compatible consumers. `PeriodMode` is always emitted. `StartYear`,
`EndYear`, and `YearColumns` are emitted only for multi-year mode.

Extend row and total DTOs:

```csharp
public record ReportRowDto(
    string CategoryPath,
    string CategoryName,
    int Depth,
    bool IsSubtotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    decimal[]? MonthlyAmounts,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    decimal[]? YearlyAmounts,
    decimal AnnualTotal,
    decimal? Percentage);

public record ReportTotalsDto(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    decimal[]? MonthlyAmounts,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    decimal[]? YearlyAmounts,
    decimal AnnualTotal,
    decimal? Percentage);
```

`YearlyAmounts` follows `YearColumns` by index and is present only in multi-year
mode. The serialized `AnnualTotal` property is the row/whole-report total for the
effective selected period and therefore represents the range total in multi-year
mode. Percentages continue to divide that effective row total by the effective
report total. Amounts retain the existing nearest-whole-number display rule.

Internally, change `ReportSplitAmount` to include `Year`:

```csharp
internal sealed record ReportSplitAmount(
    string Category,
    int Year,
    int Month,
    decimal Amount);
```

`BuildReport` receives the resolved period metadata and uses the same category
tree. Each node accumulates direct/descendant amounts into either twelve monthly
slots or one slot per `YearColumns` value. Row sorting uses the node's signed
total over that complete effective period. Grand totals are calculated from exact
categories before overlap-safe roll-ups, so footer totals never sum visible
parent and child rows.

The Summary feature continues to call the annual-only path and therefore returns
`periodMode: annual`, no year columns, and no yearly amounts.

## Application Integration Tests

Extend
[`tests/Integration.Application/Tests/Reports/ReportsFeatureTests.cs`](../../../tests/Integration.Application/Tests/Reports/ReportsFeatureTests.cs).
The fixture already provides PostgreSQL-backed transaction and split data.

| Test | Summary XMLdoc / data contract |
| --- | --- |
| `GetReportAsync_MultiYearGroupsTenantScopedInclusiveRangeAndEveryYear` | “Aggregates only the requested tenant's split amounts across inclusive multi-year boundaries and returns zero-filled gap years.” Seed January 1/end-date boundary transactions, an out-of-range transaction immediately before and after the range, all years from 2035 through 2038, and a matching transaction in another tenant. Verify category/year/month grouping executes in PostgreSQL, returns every requested year, includes all splits, and excludes the boundaries outside the range. |
| `GetReportAsync_MultiYearUsesRangeTotalForHierarchyOrderingAndRollups` | “Uses the full selected range to order and roll up category amounts, including hidden descendants.” Seed parent/child totals whose ordering changes by year and request depth one. Verify translated range aggregation feeds the same Application tree and that hidden descendants contribute to the parent without double counting. |
| `GetAvailableYearsAsync_ReturnsTransactionBoundsSeparateFromCurrentYearDefault` | “Returns the committed transaction range without replacing the current UTC default year.” Seed gaps and future years in the current tenant and another tenant. Verify tenant isolation, min/max bounds, and the existing descending availability list with the current year included. |

Validation combinations, report filtering, zero denominators, exact rounding, and
DTO construction remain unit tests because they do not depend on PostgreSQL
translation.

## Controllers

Update the existing GET endpoint:

| Method | Route | Tenant role | Request body | Success response | Error responses |
| --- | --- | --- | --- | --- | --- |
| GET | `/api/tenant/{tenantKey:guid}/reports/{reportId}` | Viewer | None; query parameters `year`, `displayDepth`, `showMonths`, `periodMode`, `startYear`, and `endYear` | 200 `ReportResultDto` | 400 invalid mode, year/range, depth, or parameter conflict; 404 unknown report; 401/403/500 through existing middleware |
| GET | `/api/tenant/{tenantKey:guid}/reports/years` | Viewer | None | 200 `ReportYearsDto` | 401/403/500 through existing middleware |

The report action summary becomes: “Gets the selected built-in report for an
annual, monthly, or inclusive multi-year period with optional display
overrides.” Its `periodMode` parameter uses `ReportPeriodMode?`; the API/OpenAPI
contract therefore publishes the allowed string values rather than accepting an
arbitrary string. An unknown enum value is a model-binding 400 with the
`periodMode` field in `ProblemDetails`; it does not enter `ReportsFeature`.
XMLdoc for each new parameter describes the accepted value and mode. The years
action summary adds that it includes the committed transaction range.

Do not add logging events. The controller's existing `[LoggerMessage]` partial
methods log request start and safe counts only; do not log ranges, report category
names, or tenant data.

### Breaking changes

None. Existing `GET .../{reportId}?year=...&showMonths=...` requests keep their
meaning. The old `ReportResultDto` fields remain present with the same types.
All new request parameters and response properties are additive. Older deployed
frontends ignore the added `periodMode`, range metadata, transaction bounds, and
yearly amount arrays.

Regenerate
[`apiclient.ts`](../../../src/FrontEnd.Nuxt/app/utils/apiclient.ts) with
[`scripts/Generate-ApiClient.ps1`](../../../scripts/Generate-ApiClient.ps1); do not
edit the generated file manually.

## Controller Integration Tests

Extend
[`tests/Integration.Controller/ReportsControllerTests.cs`](../../../tests/Integration.Controller/ReportsControllerTests.cs):

| Test | Summary XMLdoc and contract |
| --- | --- |
| `GetReport_AsViewer_ReturnsMultiYearColumnsAndRangeTotals` | “Returns additive multi-year response metadata and year-aligned amount arrays.” Seed 2034/2036 splits in a Viewer-accessible tenant and call `GET /api/tenant/{tenantKey:guid}/reports/all-detail?periodMode=multiYear&startYear=2034&endYear=2036&displayDepth=2`. Expect 200 JSON, `periodMode=multiYear`, ascending `[2034,2035,2036]` columns, aligned row/totals arrays with a zero middle year, `hasMonthColumns=false`, null monthly arrays, and a whole-report range total. |
| `GetReport_WithoutRangeDefaultsToTenantTransactionBounds` | “Defaults a multi-year report to the committed transaction timeframe.” Seed 2032 and 2035 transactions and call the route with only `periodMode=multiYear`. Expect 2032/2035 bounds and columns 2032 through 2035. |
| `GetReport_InvalidMultiYearRange_Returns400ProblemDetails` | “Rejects invalid multi-year request combinations as structured validation errors.” Parameterize inverted endpoints, years outside 1–9999, a `months` request with a range, and a conflicting `showMonths`/mode pair. Expect 400 `ProblemDetails` with the documented field error. |
| `GetReport_UnsupportedPeriodMode_Returns400ProblemDetails` | “Rejects an unsupported report period mode during enum model binding.” Call `GET ...?periodMode=quarterly`. Expect 400 `ProblemDetails` with a `periodMode` model-state entry; verify the Feature is not reached. |
| `GetAvailableYears_WithTransactions_ReturnsRangeSeparateFromDefaultYear` | “Returns transaction-only range metadata alongside the existing year list.” Seed transactions outside the current year. Expect 200 with `years`, `defaultYear`, `firstTransactionYear`, and `lastTransactionYear`; verify the transaction range does not gain the synthetic current year. |
| `GetReport_LegacyShowMonthsRequest_RemainsCompatible` | “Preserves the existing showMonths request contract.” Call `GET ...?year=2034&displayDepth=2&showMonths=true` and expect 200 with the existing twelve monthly values, no yearly values, and `periodMode=months`. Existing Viewer/Editor/Owner, unauthenticated, forbidden, unknown-report, and binding tests continue to cover the unchanged endpoint. |

## Front End

### Period selection and persistence

Update
[`app/utils/reportDisplay.ts`](../../../src/FrontEnd.Nuxt/app/utils/reportDisplay.ts).
JSDoc summary: “Defines report display-depth and period-mode choices and validates
stored values.” Export:

```ts
export type ReportPeriodMode = 'annual' | 'months' | 'multiYear'
export const REPORT_PERIOD_MODES = ['annual', 'months', 'multiYear'] as const
export function isReportPeriodMode(value: unknown): value is ReportPeriodMode
export function buildReportRangeYearOptions(years: readonly number[]): number[]
```

`buildReportRangeYearOptions` returns every integer between the minimum and
maximum discovered years, newest first. It contains the current year when the
backend's existing discovery list does; it never fills beyond the discovery
horizon.

Update
[`app/stores/userPreferences.ts`](../../../src/FrontEnd.Nuxt/app/stores/userPreferences.ts).
JSDoc summary: “Persists validated workspace report settings and per-report
display settings.” Replace `ReportDisplaySettings.showMonths` with recognized
fields:

```ts
interface ReportDisplaySettings {
  displayDepth?: number
  periodMode?: ReportPeriodMode
  startYear?: number
  endYear?: number
}
```

Read migration remains backward compatible: a stored `showMonths` boolean is
translated to `periodMode: 'months'` or `'annual'` when `periodMode` is absent.
The next write stores only recognized fields, so the legacy field is retired
without a storage cleanup task. Reject malformed ranges, including
`startYear > endYear`, at the settings boundary and recover through the existing
preference-store diagnostic/error pattern. Storage write failures remain visible
through the page `ErrorDisplay`; do not present the range as saved.

### Shared report context

Update
[`app/composables/useReportContext.ts`](../../../src/FrontEnd.Nuxt/app/composables/useReportContext.ts).
JSDoc summary: “Provides report catalog, workspace annual selection, route state,
and whether the active report uses multi-year columns.”

Add an `isMultiYear: Ref<boolean>` field. The detail report page sets it while the
effective period mode is multi-year and clears it on report change/unmount. The
Summary route always leaves it false. This state is presentation-only and is not
persisted separately.

Update
[`app/components/reports/SelectionControls.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/SelectionControls.vue),
auto-imported as `ReportsSelectionControls`.
JSDoc summary: “Selects Summary or a built-in report and, when applicable, the
workspace annual year.”

Add prop:

- `showYearSelector?: boolean`, default `true`.

Retain the existing props `definitions: ReportDefinitionDto[]`,
`years: number[]`, `selectedReportId: string`, `selectedYear: number | undefined`,
and `disabled?: boolean`. Retain emits
`update:selectedReportId: [string]` and `update:selectedYear: [number]`.

When false, hide the annual Year control and allow the Report selector to occupy
the full row. The surrounding Reports page passes
`:show-year-selector="!reportContext.isMultiYear"`.

### Multi-year controls and page behavior

Update
[`app/components/reports/DisplayControls.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/DisplayControls.vue),
auto-imported as `ReportsDisplayControls`.
JSDoc summary: “Edits report-specific depth, period mode, and multi-year range
settings.”

Props:

| Prop | Type | Purpose |
| --- | --- | --- |
| `displayDepth` | `number` | Current category depth. |
| `periodMode` | `ReportPeriodMode` | Current annual/monthly/multi-year mode. |
| `years` | `number[]` | Sparse backend availability list. The component expands it to continuous endpoint options. |
| `startYear` | `number` | Effective inclusive start year. |
| `endYear` | `number` | Effective inclusive end year. |
| `disabled` | `boolean?` | Disables controls during a request. |

Emits:

```ts
'update:displayDepth': [number]
'update:periodMode': [ReportPeriodMode]
'update:startYear': [number]
'update:endYear': [number]
reset: []
```

The period selector options are “Annual only,” “Months and total,” and
“Multi-year.” Start/end controls render only for `multiYear`. Changing the start
to after the end advances the end to the new start; changing the end before the
start moves the start to the new end. Emit the already-valid range and rely on
backend validation as a second boundary. Reset clears only this report's display
settings and restores its annual/month definition default; the workspace's shared
annual year and selected report remain unchanged.

Update
[`app/pages/reports/[key].vue`](<../../../src/FrontEnd.Nuxt/app/pages/reports/[key].vue>).
JSDoc summary: “Loads and displays one built-in report using report-specific
period, range, and depth settings.”

On load:

1. Resolve `periodMode` from the report's saved display settings, migrating legacy
   `showMonths` as described above, otherwise use the definition default.
2. In multi-year mode, resolve the range from saved valid values. If absent,
   use `firstTransactionYear`/`lastTransactionYear`, falling back to
   `defaultYear` when the workspace is empty.
3. Persist the effective settings before issuing the request.
4. Call the generated
   `ReportsClient.getReport(id, year, displayDepth, showMonths, periodMode,
   startYear, endYear, tenantKey)`. Pass `showMonths` only for legacy-compatible
   annual/month modes; for multi-year mode pass the explicit mode and range.
5. Clear prior result state, retain latest-request-wins protection, and use the
   existing `handleApiError`/`ErrorDisplay` and retry behavior.

The page heading is `Report Name — YYYY` for annual/monthly mode and
`Report Name — YYYY–YYYY` for multi-year mode. There are no separate charts or
chart controls. A valid empty range shows the existing report table with no data
rows and the text “No data for this report and year range.”

### Table and drill-down

Update
[`app/components/reports/Table.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/Table.vue),
auto-imported as `ReportsTable`.
JSDoc summary: “Displays annual, monthly, or multi-year whole-number report
figures with hierarchy, totals, and optional drill-down.”

For `periodMode=multiYear`:

- use `YearColumns` as ordered headings;
- render each row's `YearlyAmounts` by matching index;
- preserve the final Total and percentage columns;
- use `StartYear` through `EndYear` in the caption;
- keep the hierarchy and percentage behavior identical to other modes;
- render zero values as links and null values as em dashes, as today.

Props remain `report: ReportResultDto`,
`percentageLabel?: string = '% Total'`, `totalLabel?: string = 'Grand total'`,
and `drilldownEnabled?: boolean = true`. The component has no new emits.

Update
[`app/utils/reportDrilldown.ts`](../../../src/FrontEnd.Nuxt/app/utils/reportDrilldown.ts).
JSDoc summary: “Builds transaction URLs for report cells, year columns, and
inclusive report ranges.”

Add `year?: number` to `ReportDrilldownScope`. Resolve dates in this order:

1. `scope.year`: January 1 through December 31 of that exact year;
2. `scope.month`: the existing month within `report.year`;
3. no scope period: `report.startYear/report.endYear` in multi-year mode,
   otherwise January 1 through December 31 of `report.year`.

Year-column headings/totals therefore open one-year links. Row headers, row
totals, percentages, and the report grand total open the complete inclusive
range. Category and uncategorized matching remains unchanged.

### Test IDs

| Locator hierarchy | Element | Purpose |
| --- | --- | --- |
| `report-selection-controls` | Control row | Scope report-level selection controls. |
| ├─ `report-selector` | Report `<select>` | Select Summary or a built-in report. |
| └─ `report-year-selector` | Year `<select>` | Select the shared annual year; hidden in multi-year mode. |
| `report-display-controls` | Control row | Scope report display configuration. |
| ├─ `report-period-selector` | Period `<select>` | Select Annual only, Months and total, or Multi-year. |
| ├─ `report-year-range-controls` | Range control group | Scope the multi-year endpoints. |
| │  ├─ `report-start-year-selector` | Start-year `<select>` | Select the first displayed year. |
| │  └─ `report-end-year-selector` | End-year `<select>` | Select the last displayed year. |
| ├─ `report-depth-selector` | Depth `<select>` | Select category depth. |
| └─ `report-reset` | Reset `<button>` | Restore this report's definition defaults. |
| `report-result` | Result `<section>` | Scope the loaded report. |
| ├─ `#report-heading` | Result `<h2>` | Read the report name and period. |
| └─ `report-table` | Report `<table>` | Scope the data matrix. |
|    ├─ `report-year-heading-drilldown` | Year-column heading `<a>` | Open all report-category transactions for one year. |
|    ├─ `report-row` | Category `<tr>` | Scope one hierarchy row. |
|    │  └─ `report-year-drilldown` | Year amount `<a>` | Open category transactions for that year. |
|    ├─ `report-year-total-drilldown` | Footer year `<a>` | Open all report-category transactions for that year. |
|    ├─ `report-grand-total` | Footer range total | Read the full selected-range total. |
|    └─ `report-grand-total-drilldown` | Footer range total `<a>` | Open transactions for the complete selected range. |

## Component Tests

Update
[`src/FrontEnd.Nuxt/tests/reports.test.ts`](../../../src/FrontEnd.Nuxt/tests/reports.test.ts):

- `renders continuous year columns and a range total`: mounts `ReportsTable` with
  a multi-year result and verifies aligned headings, row values, zero gap year,
  and the explicit range footer without inferring it from overlapping rows.
- `offers every year in the sparse availability horizon as a range endpoint`.
- `uses the range caption and leaves missing yearly values as em dashes`.
- `does not render monthly columns in multi-year mode`.
- `does not expose chart display behavior`.

Add `src/FrontEnd.Nuxt/tests/report-display-controls.test.ts`:

- `emits a valid multi-year range when an endpoint crosses the other endpoint`;
- `shows range endpoint controls only in multi-year mode`;
- `emits period, depth, and reset changes through the component contract`.

Add `src/FrontEnd.Nuxt/tests/report-preferences.test.ts`:

- `migrates a stored showMonths value to a period mode`;
- `round-trips a valid per-report multi-year range`;
- `rejects an inverted or partial stored range`;
- `merges multi-year settings without changing the workspace annual year`;
- `surfaces localStorage write failures`.

Extend
[`src/FrontEnd.Nuxt/tests/report-drilldown.test.ts`](../../../src/FrontEnd.Nuxt/tests/report-drilldown.test.ts):

- `builds a one-year date filter for a multi-year column`;
- `builds the full inclusive range for row and report totals`;
- `rejects a column year outside the response range`.

## Functional Tests

Use the existing phrases in the generated
[`YoFi.V3.Tests.Functional.StepCatalog.md`](../../../tests/Functional/bin/Debug/net10.0/YoFi.V3.Tests.Functional.StepCatalog.md)
and follow the arrange/action/assertion patterns in
[`tests/Functional/Features/Reports.feature`](../../../tests/Functional/Features/Reports.feature).
In the scenarios below, catalog phrases are reused for navigation, precise
transaction seeding, report selection, annual-year selection, depth, reload,
configuration restoration, category checks, period visibility, and report
totals. The generic existing step `the report should show {Periods} amounts`
accepts `multi-year` after the Step definition's allowed-period assertion is
extended. Only phrases absent from the catalog are marked `# NEW`.

Add these scenarios in priority order to the Reports feature under a
`@category:story-2345` rule:

### Update Existing Functional Test Support

Update and verify the existing report functional-test support before adding any
multi-year scenarios. The existing period selector currently serializes a
boolean (`"true"` for months and `"false"` for annual-only), while the new UI
serializes `annual`, `months`, or `multiYear`. Keeping the old page-object
calling convention would make all existing annual/monthly scenarios fail before
they exercise the intended assertion.

Update
[`tests/Functional/Pages/ReportsPage.cs`](../../../tests/Functional/Pages/ReportsPage.cs):

- Keep the existing `ReportPeriodSelector` locator on
  `report-period-selector`; do not change the locator contract for the existing
  tests.
- Replace `SelectReportPeriod(bool monthly)` with
  `SelectReportPeriodAsync(string periodMode)`. It selects the exact values
  `annual`, `months`, or `multiYear` and validates that the requested mode was
  applied before returning.
- Preserve `SelectReportDepthAsync`, `SelectYearAsync`, `ReloadAsync`, category
  lookup, and grand-total methods. Their public behavior does not change.
- Split the current `ExpectMonthlyAmountsAsync(bool)` into a period-state
  assertion (or make it delegate to one) so annual mode verifies that January
  and December are absent, monthly mode verifies both are present, and
  multi-year mode verifies year headings while monthly headings remain absent.
- Update `ExpectDisplayedReportAsync` so its heading matcher accepts either
  the existing `Report — YYYY` format or `Report — YYYY–YYYY`; existing
  annual/monthly scenarios continue to use the single-year form.
- Add locators for `report-start-year-selector`,
  `report-end-year-selector`, `report-reset`, and the multi-year heading links
  only for the new methods described below. Do not require the annual
  `report-year-selector` in multi-year navigation or reload waits, because that
  control is hidden in this mode.

Update
[`tests/Functional/Steps/ReportSteps.cs`](../../../tests/Functional/Steps/ReportSteps.cs)
without changing the existing Gherkin phrases:

- `I select annual-only report display` calls
  `SelectReportPeriodAsync("annual")` and continues to store `annual` in the
  object store.
- `I select monthly report display` calls
  `SelectReportPeriodAsync("months")` and continues to store the existing
  `monthly` semantic value used by assertions. This wording remains compatible
  with the step catalog and current `Reports.feature` scenarios.
- `the report should show {Periods} amounts` keeps `annual` and `monthly`
  support and adds `multi-year`; it must not silently treat every non-monthly
  value as annual.
- `the report configuration should match what I set earlier` retains the
  existing annual-year, depth, and monthly/annual checks for today's scenarios.
  Add range-aware branches only when a multi-year value is present in the
  object store.

Run the existing report scenarios before adding the new Gherkin:

| Existing scenario | Compatibility to verify |
| --- | --- |
| Representative report / `Income`, `Expenses Detail`, `Savings Detail` | Annual and monthly modes still select and render correctly through the new enum-valued control. |
| Select a historical report year | The annual Year selector and explicit workspace year continue to work. |
| Keep workspace year when switching reports and reloading | Multi-valued period storage does not change the workspace-wide year preference. |
| Configure period display and retain workspace year | Existing step wording selects `annual`, not boolean `"false"`. |
| Configure category depth and preserve hidden roll-ups | Depth controls and report reload remain unaffected by period migration. |
| Restore report-specific display settings after reload | Legacy annual/monthly stored values migrate and the existing configuration assertion still passes. |

Do not modify the existing scenarios merely to accommodate the new option.
Their current Gherkin remains the regression baseline; page-object and step
implementation changes must preserve it. Once those scenarios pass, add the
following story scenarios.

### New Multi-Year Scenarios

```gherkin
Scenario: Multi-year report defaults to the known transaction timeframe
  Given I have a workspace with the following transactions:
    | Date       | Payee        | Amount | Category      |
    | 2022-01-01 | Old salary   | 100.00 | Income:Salary |
    | 2024-12-31 | New salary   | 200.00 | Income:Salary |
  When user visits the "Reports" page
  And I select the "Income" report
  And I select multi-year report display # NEW
  Then the report year range should be 2022 through 2024 # NEW
  And the report should show multi-year amounts
  And the report should show year columns: # NEW
    | Year |
    | 2022 |
    | 2023 |
    | 2024 |
  And the report grand total should be 300
```

```gherkin
Scenario: User chooses a narrower year range
  Given I have a workspace with the following transactions:
    | Date       | Payee         | Amount | Category       |
    | 2022-06-15 | Old groceries | -20.00 | Food:Groceries |
    | 2023-06-15 | Groceries     | -30.00 | Food:Groceries |
    | 2024-06-15 | New groceries | -40.00 | Food:Groceries |
  When user visits the "Reports" page
  And I select the "Expenses" report
  And I select multi-year report display # NEW
  And I select report year range 2023 through 2024 # NEW
  Then the report year range should be 2023 through 2024 # NEW
  And the report should show multi-year amounts
  And the report should show year columns: # NEW
    | Year |
    | 2023 |
    | 2024 |
  And the report grand total should be -70
```

```gherkin
Scenario: Multi-year range and category depth are report-specific
  Given I have a workspace with the following transactions:
    | Date       | Payee   | Amount | Category             |
    | 2023-03-15 | Utility | -30.00 | Home:Utilities:Power |
    | 2024-03-15 | Utility | -40.00 | Home:Utilities:Power |
  When user visits the "Reports" page
  And I select the "Expenses Detail" report
  And I select multi-year report display # NEW
  And I select report year range 2023 through 2024 # NEW
  And I select report depth 3
  And I select the "Income" report
  And I select the "Expenses Detail" report
  And I reload the reports page
  Then the report configuration should match what I set earlier
  And the report year range should be 2023 through 2024 # NEW
  And the report should show multi-year amounts
  And the report should include the category Power
```

```gherkin
Scenario: Reset restores report definition defaults without changing the workspace year
  Given I have a workspace with the following transactions:
    | Date       | Payee   | Amount | Category      |
    | 2023-03-15 | Salary  | 100.00 | Income:Salary |
    | 2024-03-15 | Salary  | 125.00 | Income:Salary |
  When user visits the "Reports" page
  And I select report year 2024
  And I select the "Income Detail" report
  And I select multi-year report display # NEW
  And I select report year range 2023 through 2024 # NEW
  And I reset the report display settings # NEW
  Then the report year should be 2024
  And the report should show monthly amounts
```

```gherkin
Scenario: Multi-year report does not offer a chart view
  When user visits the "Reports" page
  And I select the "Expenses" report
  And I select multi-year report display # NEW
  Then the report should not offer a chart view # NEW
```

## Open Questions

No open questions block this design. The requested range is inclusive, gap years
are zero-valued columns, the default uses transaction-only bounds, and chart
presentation is unavailable in this mode.

## Completion Checklist

- [ ] Every Story 2345 acceptance criterion is traceable to the application,
      controller, frontend, and functional-test sections above.
- [ ] Every template section is present; untouched layers state so explicitly.
- [ ] The report endpoint lists its role, parameters, response types, and error
      statuses.
- [ ] No new exception or status mapping is required.
- [ ] No index, constraint, conversion, or new provider capability is introduced.
- [ ] Backward compatibility with the previous frontend is stated and breaking
      changes are explicitly absent.
- [ ] Every `data-test-id` used by the multi-year Gherkin contract appears in the
      locator table or is referenced by an existing stable step.
- [ ] All Gherkin scenarios keep `When` actions before `Then` assertions and mark
      new phrases with `# NEW`.
- [ ] No "TBD", "to be finalized", or "work remaining" text appears.
- [ ] Open Questions contains no blocking item.
- [ ] All relative links resolve to existing files.
