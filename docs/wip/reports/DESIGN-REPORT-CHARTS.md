---
status: Approved
target_release: Beta 2
ado: https://dev.azure.com/jcoliz/YoFiV3/_workitems/edit/2343
parent: Feature 2207 Reports
prd: PRD-REPORTS.md
---

# Technical Design Document: Report Charts

## Scope

This design covers Story 2343, "User - Views a report in chart form
(report-charts)," from [PRD-REPORTS.md](PRD-REPORTS.md).

In scope:

- Add a chart to every dedicated built-in annual, monthly, and multi-year report.
- Select a line, donut, or signed bar chart from the effective report period and
  signs of the displayed top-level values.
- Chart top-level rows only, regardless of the configured table depth.
- Preserve report ordering and assign the PRD's colors by displayed rank.
- Limit charts to six named entries and aggregate remaining non-zero rows as
  `Others`.
- Render annual charts beside the table at Bootstrap's `lg` breakpoint and
  stack them above the table below that breakpoint.
- Provide legends and hover tooltips without click actions or drill-down.
- Omit the chart when the report has no chartable values.
- Add the frontend dependencies, chart transformation logic, components, and
  component/functional coverage.

Excluded:

- The Financial Summary report remains table-only.
- Budget report charts, including Actual/Budget paired bars, belong to the
  budget-report design.
- Custom report definitions are not implemented.
- Backend changes, a chart-specific API, server-side chart rendering, and
  generated chart images are not included.
- Accessibility beyond the existing browser and chart-library behavior is
  deferred; the report table remains the complete textual data presentation.

No Story 2343 acceptance criterion is intentionally omitted.

## Architectural Considerations

This extends the existing Nuxt report presentation layer. The BFF continues to
return the period-aware
[`ReportResultDto`](../../../src/Application/Dto/ReportsDto.cs); the browser
transforms that generic DTO for presentation. No chart-library configuration is
added to the Application or Controller layers.

Chart.js 4 and vue-chartjs 5 are new frontend dependencies. Charts are rendered
client-side because Chart.js uses `canvas`; the chart renderer is mounted under
`ClientOnly`. The renderer registers only the line, bar, and doughnut
controllers, their elements, the category/linear scales, legend, and tooltip so
unused Chart.js features can be tree-shaken.

The chart data is small: at most seven rendered series or entries, with no more
than twelve monthly values or the selected multi-year range. The only frontend
transformation is filtering and point-wise aggregation of existing DTO rows.
No cache, worker, backend pre-aggregation, ADR, or performance target change is
required.

This design follows ADR 0002 for Vue and ADR 0010's BFF boundary, but it does
not send a Chart.js-specific response from the server. The BFF owns financial
aggregation; chart shape and rendering remain frontend concerns.

## Design Decisions

| Decision | Alternatives considered | Rationale |
| --- | --- | --- |
| Use Chart.js 4 with vue-chartjs 5 | Apache ECharts; ApexCharts; D3/custom SVG; custom CSS charts | The required line, doughnut, and bar charts are conventional, the data is small, and Chart.js is proven in Original YoFi. vue-chartjs provides a maintained Vue 3 lifecycle adapter. ECharts and ApexCharts add broader feature sets and configuration/bundle cost that this scope does not need; D3/custom SVG would recreate interaction, responsive sizing, tooltips, and legends. |
| Transform the generic `ReportResultDto` in the frontend | Return a Chart.js-ready JSON object from the backend; add chart-specific DTO fields | The existing DTO contains all required ordering, signed totals, month arrays, and year arrays. Keeping transformation in the frontend avoids coupling .NET to a browser library and preserves the BFF's reusable data contract. |
| Use a pure `ReportChartModel` as the boundary between aggregation and rendering | Pass `ReportResultDto` directly to Chart.js components; construct Chart.js options throughout the page | A library-neutral model isolates category selection, zero filtering, signed values, and `Others` aggregation for focused unit tests. The renderer is then replaceable without changing report rules. |
| Render Chart.js client-side through `ClientOnly` | SSR/prerender charts; use a server rendering package | This SPA currently relies on browser data and Chart.js requires `canvas`. Client-only rendering avoids server lifecycle issues, while the table remains available independently. |
| Select chart type from `PeriodMode` and signs of depth-one values | Add a chart-type control; always use a bar chart for annual reports; use absolute values in donuts | Period mode determines line versus annual presentation. A donut accurately conveys shares only when values share one sign; mixed signs require signed bars. Users did not request another control. |
| Derive chart sign inversion from `SortDescending` | Infer the sign from current values; add a separate chart-inversion property; hard-code report IDs in the frontend | Chart inversion is the presentation opposite of report sort direction: `InvertChartValues = !SortDescending`. This reuses existing report semantics, including ascending Savings and Transfers, and avoids a second redundant definition flag. |
| Use the `lg` Bootstrap breakpoint | `md`, `xl`, a JavaScript `ResizeObserver`, container queries | Bootstrap `lg` starts at 992 CSS pixels. It includes the 1133-pixel landscape example and excludes the 744-pixel portrait example without introducing JavaScript layout logic. |
| Preserve signed model values and apply `Math.abs` only for donut rendering | Convert all values to absolute during transformation; omit negative categories | Keeping signs in the model allows line/bar geometry and all tooltips to remain truthful. Donut geometry receives only magnitudes, matching the intended share representation. |
| Group chart rows only after filtering all-zero complete series | Aggregate zero rows into `Others`; choose exactly six rows before filtering | Zero rows communicate no value and can create empty slices or lines. Filtering first ensures the six named entries are the first meaningful table rows and colors remain visually contiguous. |
| Aggregate `Others` independently per line-chart point and as a signed period total for annual charts | Aggregate once over annual totals for line charts; omit categories after the sixth | Point-wise aggregation preserves monthly and yearly variation without losing offsetting values. For annual donut/bar charts, one value per selected period is sufficient. |
| Use the table as the textual equivalent for the chart | Add an offscreen chart-data table; generate aria labels listing all values | The report table is immediately adjacent, contains the same signed values, and is already the authoritative full data view. The deferred accessibility scope does not justify duplicate hidden data. |
| Keep chart click handling absent | Enable chart drill-down; hide tooltips to guarantee non-interactivity | Hover tooltips are useful but do not navigate or mutate state. Omitting `onClick` preserves the explicit no-drill-down requirement. |

## Entities

No entity changes are required. Charts consume the existing report read model
and create no persisted domain state.

## Data

No `DbContext`, migration, entity configuration, index, constraint, value
conversion, or `IDataProvider` capability is changed. Chart data is derived
from rows already aggregated by
[`ReportsFeature.cs`](../../../src/Application/Features/ReportsFeature.cs).

## Data Integration Tests

No Data integration tests are required because no schema, EF model, or provider
behavior changes.

## Application Features

Add chart-presentation metadata to the existing report definition and result
DTOs:

- `ReportDefinitionDto.InvertChartValues` is a defaulted boolean derived as
  `!SortDescending`.
- `ReportResultDto.InvertChartValues` is a defaulted boolean.
- Every ascending-sort built-in report returns `true`; descending-sort Income
  and All reports return `false`.

`GetReportAsync` copies this metadata into every annual, monthly, or multi-year
result. It does not alter financial aggregation or signed source values. The
existing `GetReportAsync` response is otherwise sufficient:

- `Rows` supplies chart order, category names, top-level depth, signed annual
  totals, monthly vectors, and multi-year vectors.
- `DisplayDepth` remains a table concern and does not change the chart's
  depth-one selection.
- `PeriodMode`, `YearColumns`, `StartYear`, and `EndYear` identify chart axes.
- `Totals` remains table-only; chart construction does not sum overlapping
  parent and child rows.

No new application or Application integration test is required.

## Application Integration Tests

No Application integration test is added. This story neither changes an
`IDataProvider` contract nor introduces behavior whose correctness depends on EF
Core or PostgreSQL translation. Existing report aggregation coverage remains
the source of truth for DTO values.

## Controllers

No endpoint changes are required. The frontend continues to call the existing
`ReportsClient.getReport(...)` contract. No route, authorization, response,
error mapping, or logging behavior changes.

The dependency and renderer can be deployed with the frontend after the
backend endpoint is already available. There is no backend/frontend version
compatibility risk and no breaking change.

## Controller Integration tests

No Controller integration test is added. The existing report Controller
integration tests already verify the unchanged request and response contract,
including annual, monthly, and multi-year period metadata.

## Front End

### Dependencies

Update [`package.json`](../../../src/FrontEnd.Nuxt/package.json) and regenerate
[`pnpm-lock.yaml`](../../../src/FrontEnd.Nuxt/pnpm-lock.yaml) with `pnpm`:

- `chart.js` version 4;
- `vue-chartjs` version 5.

Do not import `chart.js/auto`. Register only the following in
`Chart.vue`:

- `BarController`, `DoughnutController`, and `LineController`;
- `ArcElement`, `BarElement`, `LineElement`, and `PointElement`;
- `CategoryScale` and `LinearScale`;
- `Legend` and `Tooltip`.

### Chart model and transformation

Add
[`app/utils/reportChart.ts`](../../../src/FrontEnd.Nuxt/app/utils/reportChart.ts)
with JSDoc summary: “Transforms period-aware report rows into a small,
library-neutral chart model.”

Public types:

```ts
export type ReportChartType = 'line' | 'bar' | 'doughnut'

export interface ReportChartEntry {
  label: string
  color: string
  values: number[]
}

export interface ReportChartModel {
  type: ReportChartType
  labels: string[]
  entries: ReportChartEntry[]
  invertValues: boolean
}

export const REPORT_CHART_COLORS = [
  '#540D6E',
  '#EE4266',
  '#FFD23F',
  '#875D5A',
  '#FFD3DA',
  '#8EE3EF',
] as const

export const REPORT_CHART_OTHERS_COLOR = '#7A918D'

export function buildReportChartModel(
  report: ReportResultDto,
): ReportChartModel | undefined
```

Transformation rules, in order:

1. Select only rows with `depth === 1`.
2. Resolve each row's series by `PeriodMode`:
   - `Months`: a copy of the row's `monthlyAmounts` in January-through-December
     order;
   - `MultiYear`: a copy of `yearlyAmounts`, aligned with `yearColumns`;
   - `Annual`: a one-element array containing `annualTotal`.
3. Omit a row when every value in its complete series equals zero.
4. Use the rows in existing backend table order; do not re-sort in the frontend.
5. Take the first six rows as named entries and aggregate all remaining series
   point-wise as one `Others` entry.
6. Omit `Others` if every aggregated value is zero.
7. Assign the six palette colors by entry position and `#7A918D` to `Others`.
8. Copy `report.invertChartValues` into the model. Renderer geometry multiplies
   values by -1 when it is true, while tooltips retain the original signed
   values.
9. Select `line` for monthly and multi-year models. Select `bar` for an annual
   model containing at least one positive and at least one negative value;
   otherwise select `doughnut`.
10. For monthly labels use short English month names from January through
   December. For multi-year use `YearColumns` converted to strings. For annual
   use the named entry labels.
11. Return `undefined` when no entry remains, causing the presentation component
    to omit the chart.

The function does not round values; it preserves whole-number signed DTO
amounts. Malformed period vectors are rejected by throwing an `Error` describing
the report and expected vector length rather than generating a partially
aligned chart.

### Chart renderer

Add
[`app/components/reports/Chart.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/Chart.vue),
auto-imported as `ReportsChart`. JSDoc summary: “Renders one report chart with
responsive dimensions, legends, and non-navigating tooltips.”

Props:

| Prop | Type | Meaning |
| --- | --- | --- |
| `model` | `ReportChartModel` | Valid, non-empty chart presentation model. |

The component has no emits.

Rendering:

- `line`: one vue-chartjs `Line` dataset per entry, with the entry color for
  border and point fill.
- `bar`: one dataset per entry, populated only at that entry's x-axis index;
  the category labels are the entry labels. This gives each bar its own color
  and legend entry.
- `doughnut`: one dataset with absolute entry values, while the original signed
  values are retained in a local array for tooltip formatting.

Common options:

- responsive sizing with `maintainAspectRatio: false`;
- legend visible and positioned at the bottom;
- tooltip interaction enabled;
- tooltip labels include the entry name and signed currency value, with no
  decimal places;
- line/bar currency y-axes automatically scaled and explicitly include the zero
  baseline;
- no title and no `onClick` callback;
- animation may use the chart-library defaults.

Give the dedicated chart container a stable height and `min-width: 0`; annual
charts use a compact square-friendly region, while line charts receive a wider,
shorter region. Use scoped CSS only for chart sizing and containment, not chart
colors or financial logic.

The root exposes `data-test-id="report-chart"` and
`data-chart-type="<line|bar|doughnut>"`. The canvas has `role="img"` and an
`aria-label` naming the chart type; the adjacent table supplies the data values.

### Report visualization layout

Add
[`app/components/reports/Visualization.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/Visualization.vue),
auto-imported as `ReportsVisualization`. JSDoc summary: “Places a built-in
report chart beside or above its existing table.”

Props:

| Prop | Type | Meaning |
| --- | --- | --- |
| `report` | `ReportResultDto` | Effective annual, monthly, or multi-year report. |

The component has no emits.

It computes one `ReportChartModel`. When the model is absent, it renders only
the existing `ReportsTable` in its existing card. When the model is present:

- annual (`bar` or `doughnut`): render a Bootstrap row; chart first in
  `col-12 col-lg-5`, then the table card in `col-12 col-lg-7`; Bootstrap stacks
  them below `lg`;
- monthly or multi-year (`line`): render the chart above the table at
  full width, separated from the table card by margin.

The chart is wrapped with `ClientOnly`. `ReportsVisualization` does not load
data, persist preferences, issue API calls, or know report-definition identity.

### Dedicated report page

Update
[`app/pages/reports/[key].vue`](../../../src/FrontEnd.Nuxt/app/pages/reports/[key].vue).
Its JSDoc summary remains “Loads and displays one built-in report using
report-specific period, range, and depth settings.”

Replace the table card in the loaded result with:

```vue
<ReportsVisualization :report="report" />
```

The page continues to own loading, request errors, Retry, report preferences,
and stale-response protection. It makes no new generated-client call. Chart
construction occurs only after a successful report response and therefore does
not alter API error behavior.

The Financial Summary page is not changed, because it composes
`ReportsSummarySection` directly and never mounts `ReportsVisualization`.

### Test IDs

| Locator hierarchy | Element | Purpose |
| --- | --- | --- |
| `reports-page` | Reports page `<section>` | Scope report workflow locators. |
| `report-result` | Loaded result `<section>` | Scope one dedicated report. |
| ├─ `report-visualization` | Visualization root | Scope chart/table presentation. |
| │  ├─ `report-chart` | Chart container | Verify a chart is present. |
| │  │  └─ `data-chart-type="line \| bar \| doughnut"` | Chart type attribute | Verify the effective chart mode. |
| │  ├─ `report-table` | Report `<table>` | Verify the unchanged table remains present. |
| │  └─ `report-row` | Report category `<tr>` | Verify the table still exposes report values. |
| └─ `#report-heading` | Result `<h2>` | Read the report name and effective period. |

No chart point, slice, bar, legend, or tooltip receives a click test ID because
charts have no user action contract.

## Component Tests

Add
[`src/FrontEnd.Nuxt/tests/report-chart.test.ts`](../../../src/FrontEnd.Nuxt/tests/report-chart.test.ts):

- `builds a doughnut model for same-sign annual rows and preserves signed values`;
- `selects a bar model for mixed-sign annual rows`;
- `selects only depth-one rows even when detail rows have larger totals`;
- `groups rows after the sixth into a point-wise monthly Others series`;
- `groups rows after the sixth into a point-wise multi-year Others series`;
- `uses the report table's supplied category order and palette order`;
- `omits all-zero complete series before assigning names and colors`;
- `returns undefined when every top-level series is zero`;
- `rejects missing or misaligned monthly and yearly vectors`;
- `renders a line, bar, or doughnut configuration with tooltips and no click handler`;

Add
[`src/FrontEnd.Nuxt/tests/report-visualization.test.ts`](../../../src/FrontEnd.Nuxt/tests/report-visualization.test.ts):

- `places an annual chart and table in one responsive visualization`;
- `places a line chart before the table`;
- `renders only the table when the chart model is empty`;
- `passes the unchanged ReportResultDto to ReportsTable`.

Update
[`src/FrontEnd.Nuxt/tests/report-summary.test.ts`](../../../src/FrontEnd.Nuxt/tests/report-summary.test.ts):

- `does not mount ReportsVisualization or ReportsChart for financial summary sections`.

Update
[`src/FrontEnd.Nuxt/tests/reports.test.ts`](../../../src/FrontEnd.Nuxt/tests/reports.test.ts)
only if a shared test fixture type must include the required `periodMode`,
`yearColumns`, or `yearlyAmounts` fields. Existing table behavior assertions
remain unchanged.

Mock `vue-chartjs` in chart component tests; do not assert canvas pixels or
exact generated DOM. Assert the chart library props, options, and model passed
to the renderer.

## Functional Tests

Add the following scenarios under a `@category:story-2343` rule in
[`tests/Functional/Features/Reports.feature`](../../../tests/Functional/Features/Reports.feature).
They are ordered by acceptance risk. Chart internals and aggregation are covered
by component tests; functional tests verify real browser loading, chart type,
and coexistence with the table.

Phrases absent from the current Report step catalog are marked `# NEW`.

```gherkin
@pri:1
Scenario: View an annual same-sign report as a donut chart
  Given I have a workspace with the following transactions:
    | Date       | Payee      | Amount  | Category         |
    | 2025-01-10 | Supermarket | -40.00 | Food:Groceries   |
    | 2025-02-10 | Utility     | -60.00 | Home:Utilities   |
  When user visits the "Reports" page
  And I select report year 2025
  And I select the "Expenses" report
  Then the report should display a "doughnut" chart # NEW
  And the report grand total should be -100
  And the report table should remain visible # NEW
```

```gherkin
@pri:1
Scenario: View a mixed-sign annual report as a bar chart
  Given I have a workspace with the following transactions:
    | Date       | Payee        | Amount  | Category          |
    | 2025-01-10 | Employer     | 1000.00 | Income:Salary     |
    | 2025-02-10 | Supermarket  | -40.00  | Food:Groceries    |
  When user visits the "Reports" page
  And I select report year 2025
  And I select the "All" report
  Then the report should display a "bar" chart # NEW
  And the report table should remain visible # NEW
```

```gherkin
@pri:2
Scenario: View a monthly report as a line chart
  Given I have a workspace with the following transactions:
    | Date       | Payee       | Amount | Category        |
    | 2024-01-10 | Supermarket | -40.00 | Food:Groceries |
    | 2025-01-10 | Supermarket | -50.00 | Food:Groceries |
  When user visits the "Reports" page
  And I select the "Expenses Detail" report
  And I select report year 2025
  And I select monthly report display
  Then the report should display a "line" chart # NEW
  And the report table should remain visible # NEW
```

```gherkin
@pri:2
Scenario: View a multi-year report as a line chart
  Given I have a workspace with the following transactions:
    | Date       | Payee       | Amount | Category        |
    | 2024-01-10 | Supermarket | -40.00 | Food:Groceries |
    | 2025-01-10 | Supermarket | -50.00 | Food:Groceries |
  When user visits the "Reports" page
  And I select the "Expenses" report
  And I select multi-year report display
  And I select report year range 2024 through 2025
  Then the report should display a "line" chart # NEW
  And the report table should remain visible # NEW
```

```gherkin
@pri:2
Scenario: Omit the chart when the report has no chartable values
  When user visits the "Reports" page
  And I select the "Taxes" report
  Then the report should not display a chart # NEW
  And the report table should remain visible # NEW
```

The Summary route's chart exclusion is covered at the Summary component
boundary because the Summary page does not mount `ReportsVisualization`.

## Open Questions

None. Story 2343's product questions are resolved in the PRD, including mixed
signs, `Others`, responsive placement, tooltips, and summary/budget exclusions.
The choice of Chart.js over the considered alternatives is resolved above.

## Completion Checklist

- [x] Every PRD acceptance criterion in scope is traceable to this design.
- [x] Every section is present; untouched layers say so explicitly.
- [x] Existing endpoints remain unchanged, including roles, responses, and errors.
- [x] No new exception or status-code mapping is introduced.
- [x] No index, constraint, conversion, or data-provider capability is introduced.
- [x] Backward compatibility is stated; no breaking change is introduced.
- [x] Every `data-test-id` used in Gherkin appears in the Test IDs table.
- [x] Gherkin scenarios keep all `When` steps before each `Then` phase.
- [x] No "TBD", "to be finalized", or "work remaining" text appears.
- [x] Open Questions is empty.
- [x] All relative links resolve to existing files or named implementation files.
- [x] The author instruction block was not copied into this document.
