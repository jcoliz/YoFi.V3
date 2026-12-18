---
status: Approved
target_release: V3.0
prd_document: PRD-REPORTS.md
parent: Story 2248
ado: https://dev.azure.com/jcoliz/YoFiV3/_workitems/edit/2367
---

# Technical Design: Display Report Figures as Whole Numbers (Scenario 2367)

## Scope

This design covers Scenario 2367 under Story 2248, "User - Views a built-in
income/expense report," from [PRD-REPORTS.md](PRD-REPORTS.md):

- all monetary figures returned in regular report responses are rounded to the
  nearest whole number after report aggregation;
- all monetary figures returned in the financial summary are rounded the same
  way;
- regular report and summary tables display currency amounts and percentages
  without decimal places.

The change applies to monthly row amounts, annual row totals, monthly grand
totals, annual grand totals, and calculated summary amounts. The change does
not alter report filtering, tenant isolation, hierarchy roll-ups, exact
aggregation, sibling ordering, drill-down identity, or the calendar years and
depths represented by the report.

The other scenarios and stories in the Reports PRD are unchanged. No acceptance
criterion in scope is intentionally omitted.

## Architectural Considerations

This change follows the existing Clean Architecture/BFF pattern. The
Application report feature remains the owner of report arithmetic and converts
its exact aggregate model into a display-ready response. The controller remains
thin, and the shared report-table component remains responsible for presenting
the BFF values.

No new dependency, cross-cutting component, persistence capability, cache, or
ADR is required. Rounding is a bounded in-memory mapping of the already
materialized report result and does not change the database query or expected
report performance.

## Design Decisions

| Decision | Alternatives considered | Rationale |
| --- | --- | --- |
| Aggregate exact `decimal` amounts first, then round response amounts | Round every split before grouping; round values in the Data query; round only in Vue | Exact aggregation before rounding preserves the report's financial arithmetic and means `100.49 + 20.49` produces `121`, not `120`. Applying the rule in Application gives every report client one authoritative display-ready BFF response. |
| Round halfway values away from zero | Banker's rounding (`ToEven`); truncate fractional values | `MidpointRounding.AwayFromZero` gives symmetric, familiar nearest-whole-number behavior for both positive and negative amounts, including `0.5 -> 1` and `-0.5 -> -1`. Truncation does not satisfy “nearest.” |
| Preserve exact values while sorting and calculating percentages | Sort and calculate percentages from rounded display values | Rounding is presentation behavior. It must not change the ordering rules or percentage denominator semantics established by Story 2248. |
| Keep percentages as ratios in the API and format them with zero fractional digits in Vue | Return whole percentage numbers such as `25`; round the ratio to `0` or `1` | Existing DTO percentages are ratios (`0.25` means 25%). Changing that contract would be a breaking semantic change and rounding the ratio itself would destroy useful values. The presentation formatter will render the existing ratio as a whole-number percentage. |
| Use one rounding mapper for both regular reports and summary reports | Add separate rounding logic to each endpoint or each DTO construction site | A single display projection prevents regular and summary reports from drifting and covers calculated Net Income and Net Savings sections. |
| Format currency and percentages defensively in the shared table | Rely exclusively on integer-valued backend JSON | The backend guarantees the monetary data contract, while the shared Vue table guarantees that no decimal suffix is shown even for a stale or alternate client payload. |

## Entities

No entity changes are required. The reports continue to read existing
tenant-scoped `Transaction` and `Split` rows; rounded display values are not
persisted.

## Data

No Data-layer, `DbContext`, migration, index, constraint, value conversion, or
`IDataProvider` capability is required. The provider continues to return exact
grouped split amounts, and rounding occurs in Application after the query has
materialized.

## Data Integration Tests

No Data integration tests are required because this change adds no schema or
data-provider contract. Existing Data and Application integration tests
continue to cover tenant/year filtering and EF Core aggregation.

## Application Features

Update [`ReportsFeature.cs`](../../../src/Application/Features/ReportsFeature.cs).
No public method signature or report route changes.

### Display rounding

Add an internal display-mapping step after exact report construction:

```csharp
private static ReportResultDto RoundReportAmountsForDisplay(
    ReportResultDto report)
```

XMLdoc summary: “Rounds all emitted report amount fields to the nearest whole
number without changing report metadata or percentage ratios.”

The mapper must create equivalent `ReportResultDto`, `ReportRowDto`, and
`ReportTotalsDto` values with:

- each non-null `ReportRowDto.MonthlyAmounts` element rounded;
- `ReportRowDto.AnnualTotal` rounded;
- each non-null `ReportTotalsDto.MonthlyAmounts` element rounded;
- `ReportTotalsDto.AnnualTotal` rounded;
- category metadata, depth, subtotal flags, row ordering, and report identity
  preserved;
- `ReportRowDto.Percentage` and `ReportTotalsDto.Percentage` copied unchanged
  so they continue to represent exact shares.

Add a private scalar helper:

```csharp
private static decimal RoundReportAmountForDisplay(decimal amount)
```

The scalar helper returns:

```csharp
decimal.Round(amount, 0, MidpointRounding.AwayFromZero)
```

`GetReportAsync` must build the exact report as it does today and return
`RoundReportAmountsForDisplay(exactReport)`.

`GetSummaryAsync` must preserve exact values through all of its calculations:

1. build the four report-backed sections and the two calculated sections from
   exact amounts;
2. calculate Net Income and Net Savings from those exact totals;
3. calculate row and footer percentage ratios from exact denominators;
4. only when all summary arithmetic is complete, apply
   `RoundReportAmountsForDisplay` to every section's `Report`.

This ordering matters. For example, if income is `100.40`, taxes are `-20.60`,
and expenses are `-10.20`, Net Income is calculated as `79.80` and displayed as
`80`; Net Savings is calculated as `69.60` and displayed as `70`. A calculation
using already-rounded section values would not produce the specified result.

### Existing DTO contract

Keep the existing record shapes in
[`ReportsDto.cs`](../../../src/Application/Dto/ReportsDto.cs). Their `decimal`
and `decimal[]` types remain suitable for JSON numbers and avoid an
unnecessary generated-client/API-schema change. Update the field XMLdoc to state
that emitted monetary values are rounded to whole currency units:

- `ReportRowDto.MonthlyAmounts`;
- `ReportRowDto.AnnualTotal`;
- `ReportTotalsDto.MonthlyAmounts`;
- `ReportTotalsDto.AnnualTotal`.

Percentage XMLdoc remains explicit that these values are exact signed ratios and
may be null when the denominator is zero.

The changed public behavior is additive to the JSON shape but intentional:
existing routes continue to return the same property names and numeric JSON
types, but all emitted monetary values become whole numbers.

The following focused unit tests in
[`ReportsFeatureTests.cs`](../../../tests/Unit/Tests/Reports/ReportsFeatureTests.cs)
are required:

1. `GetReportAsync_RoundsDisplayedAmountsAfterExactCategoryAggregation` —
   “Rounds emitted monthly, annual row, and grand-total amounts only after
   exact grouped aggregation.” Seed two same-category transactions in different
   months with `100.49` and `20.49`; assert monthly values `100` and `20`,
   annual row and grand total `121`, and report percentages unchanged.
2. `GetReportAsync_RoundsPositiveAndNegativeMidpointsAwayFromZero` —
   “Rounds positive and negative half values symmetrically away from zero.”
   Assert emitted row values `2` and `-2` from exact `1.50` and `-1.50`.
3. `GetReportAsync_RoundsRowsWithoutChangingExactOrdering` — “Orders sibling
   rows by exact totals before display rounding.” Use exact totals whose rounded
   values tie but whose unrounded values differ; assert the report's configured
   ascending or descending order is retained.
4. `GetReportAsync_OmitsHiddenMonthlyAmountsWhileRoundingAnnualValues` —
   “Keeps hidden month vectors omitted and rounds annual-only result values.”
5. `GetSummaryAsync_RoundsAfterCalculatingSignedSectionsFromExactTotals` —
   “Calculates Net Income and Net Savings from exact report totals before
   rounding all emitted summary amounts.” Use values whose rounded component
   sums differ from the rounded exact calculation; assert the six section
   totals and preserve exact percentage-ratio assertions.

## Application Integration Tests

No new Application integration tests are required. This behavior depends on
in-memory report transformation, not EF Core translation, tracking,
tenant-scoped SQL, or PostgreSQL behavior. The existing Application integration
fixture continues to verify that exact provider amounts reach the feature.

## Controllers

No controller source change is required. The existing endpoint continues to
delegate to the updated Application feature, and its existing
`[LoggerMessage]` partial methods remain unchanged. Do not add raw amounts to
logs.

The affected API contracts are:

| Method | Route | Tenant role | Request body | Success response | Error responses |
| --- | --- | --- | --- | --- | --- |
| GET | `/api/tenant/{tenantKey:guid}/reports/{reportId}?year={year?}&displayDepth={int?}&showMonths={bool?}` | Viewer or above | None | `200 ReportResultDto` with whole-number monetary fields | Existing `400`, `401`, `403`, `404`, and `500` behavior. All errors use `ProblemDetails`. |
| GET | `/api/tenant/{tenantKey:guid}/reports/summary?year={year?}` | Viewer or above | None | `200 ReportSummaryResultDto` whose embedded report amounts are whole numbers | Existing `400`, `401`, `403`, and `500` behavior. All errors use `ProblemDetails`. |

The controller API documentation for these endpoints should state that monetary
amounts are display-rounded to whole currency units. No generated TypeScript
client regeneration is required because the record shape and OpenAPI types do
not change.

There are no breaking changes to routes, fields, status codes, or numeric JSON
types. A previously deployed frontend may continue to append `.00` through its
existing currency formatter, but it receives whole-valued monetary data. The
updated frontend removes those suffixes to satisfy the user-visible acceptance
criterion.

## Controller Integration tests

Extend [`ReportsControllerTests.cs`](../../../tests/Integration.Controller/ReportsControllerTests.cs):

1. `GetReport_AsViewer_ReturnsWholeNumberAmountsAfterAggregation`
   — “Returns display-rounded row and total amounts for a fractional report
   aggregation.”
   - Authenticate a Viewer with access to a dedicated tenant.
   - Seed two `Income:Controller Rounding` splits in the selected year totaling
     `120.98`.
   - Request
     `GET /api/tenant/{tenantKey:guid}/reports/income-detail?year={year}`.
   - Assert `200`, the matching row's monthly and annual values, the grand
     totals, and that each emitted monetary value has `decimal.Truncate(value)
     == value`.
2. Extend `GetSummary_AsViewer_ReturnsOrderedAnnualSections` or add
   `GetSummary_AsViewer_ReturnsWholeNumberCalculatedTotals` — “Returns
   whole-number regular and calculated summary totals without changing section
   order.”
   - Authenticate a Viewer and seed fractional Income, Taxes, Expenses, and
     Savings values whose exact Net Income and Net Savings calculations differ
     from sums of independently rounded components.
   - Request
     `GET /api/tenant/{tenantKey:guid}/reports/summary?year={year}`.
   - Assert `200`, exact expected rounded section totals, and integral values
     for every row and footer amount.

Existing authentication, authorization, validation, and not-found tests remain
unchanged because this design changes response values rather than endpoint
behavior.

## Front End

Update the existing shared report table at
[`Table.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/Table.vue).
Its Nuxt auto-imported component name remains `ReportsTable`.

Keep the props and emits unchanged. Update its existing JSDoc summary to
“Displays whole-number annual or monthly report figures with category
hierarchy and totals.”

Define the currency formatter with zero fractional digits:

```ts
const currency = new Intl.NumberFormat('en-US', {
  style: 'currency',
  currency: 'USD',
  minimumFractionDigits: 0,
  maximumFractionDigits: 0,
})
```

Define the percentage formatter with zero fractional digits:

```ts
const percent = new Intl.NumberFormat('en-US', {
  style: 'percent',
  minimumFractionDigits: 0,
  maximumFractionDigits: 0,
})
```

`formatAmount` and `formatPercentage` continue to display an em dash for null or
undefined values. All regular-report and summary amounts therefore use the
same whole-number display behavior because both surfaces use `ReportsTable`.

Do not move rounding or arithmetic into the Vue component. The formatter is a
presentation guarantee only; the backend remains the authority for aggregated
monetary values. No generated API client, page, store, composable, route, or
localStorage key changes are required.

User-visible states are unchanged: loading, empty, error, and drill-down
behavior follow the existing page and table designs. Only successful currency
and percentage text loses decimal digits.

### Test IDs

No test IDs are added. The existing locator hierarchy is sufficient:

| Locator hierarchy | Element | Purpose |
| --- | --- | --- |
| `report-table` | Shared report `<table>` | Scope all displayed figures for whole-number verification. |
| ├─ `report-row` | Each category row | Scope row figures and category names. |
| ├─ `report-grand-total` | Footer amount cell | Verify the rounded annual grand total. |
| └─ `report-grand-percentage` | Footer percentage cell | Verify whole-number percentage text or the existing em dash. |

## Component Tests

Extend
[`reports.test.ts`](../../../src/FrontEnd.Nuxt/tests/reports.test.ts) in the
Frontend Vitest suite:

1. `it('renders fractional currency payloads as whole-number report figures')`
   — mount `ReportsTable` with fractional row monthly amounts, row annual
   total, footer monthly amounts, and footer annual total; assert the visible
   amount text has no decimal separator and follows the expected nearest-value
   formatting. This verifies the frontend fallback even if a non-report or
   stale client supplies fractional data.
2. `it('renders report percentages as whole percentages without decimals')` —
   supply values such as `0.7833` and assert `78%`; preserve the existing null
   em-dash assertion.
3. Update the existing “renders report footer percentages from response
   metadata” assertion from decimal percentage output to whole-number output.

Do not add page-level component tests. The functional scenario below verifies
the actual report route.

## Functional Tests

Add one priority-one scenario to the Story 2248 rule in
[`Reports.feature`](../../../tests/Functional/Features/Reports.feature):

```gherkin
@pri:1
@category:scenario-2367
Scenario: Round report figures after aggregation and display whole numbers
  Given I have a workspace with the following transactions:
    | Date       | Payee         | Amount | Category      |
    | 2024-01-15 | January work  | 100.49 | Income:Salary |
    | 2024-02-15 | February work | 20.49  | Income:Salary |
  When user visits the "Reports" page
  And I select report year 2024
  And I select the "Income Detail" report
  Then the selected report should be "Income Detail"
  And the report grand total should be 121
  And all displayed report figures should be whole numbers # NEW
```

The new step inspects the rendered `report-table` row and footer amount and
percentage cells using the existing `data-test-id` contract. It asserts that
displayed currency and percentage strings contain no decimal separator. It does
not parse and reformat the values in the test, which would hide a UI regression.

The aggregate `100.49 + 20.49 = 120.98` produces `121`, proving that rounding
occurs after aggregation rather than per transaction or per split.

Existing report functional scenarios and step data in
[`Reports.feature`](../../../tests/Functional/Features/Reports.feature) must be
updated with the simple expectation change from decimal-formatted whole values
such as `1050.00` to whole-number values such as `1050`. This applies to detail
report totals and financial summary totals and percentages that currently assert
the `.00` representation. Their underlying workflows and category coverage do
not change.

## Open Questions

None.

## Completion Checklist

- [ ] Every PRD acceptance criterion in scope is traceable to a section of this design.
- [ ] Every section is present; untouched layers say so explicitly.
- [ ] Every endpoint lists its tenant role, request/response types, and error statuses.
- [ ] Every new exception has a status-code mapping.
- [ ] Every index, constraint, conversion, and new data-provider capability in Data has a Data Integration Test.
- [ ] Backward compatibility with the previous frontend is stated; breaking changes are itemized.
- [ ] Every `data-test-id` used in Gherkin appears in the Test IDs table.
- [ ] Gherkin scenarios have all `When` steps before `Then` steps and reuse catalog steps where possible.
- [ ] No "TBD", "to be finalized", or "work remaining" text appears anywhere.
- [ ] Open Questions is empty, or every entry has a proposed answer.
- [ ] All relative links resolve to existing files.
- [ ] The author instruction block at the top has been deleted.
