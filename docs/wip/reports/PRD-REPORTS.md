---
status: Approved
target_release: V3.0
ado: Feature 2207
---

# Product Requirements Document: Reports

## Problem Statement

The primary user purpose of a financial tracking app is to get insight and big-picture understanding of their financial picture. Reports are the
mechanism to deliver this insight and understanding

---

## Goals & Non-Goals

### Goals

- [ ] Enable users to understand their spending patterns through category-based income/expense reports
- [ ] Provide flexible report views (monthly detail vs. annual summary, configurable category depth)
- [ ] Support data verification through drill-down from report values to underlying transactions
- [ ] Deliver fast report generation (<500ms for single year, <2s for multi-year aggregation)
- [ ] Present data visually through charts for better comprehension
- [ ] Show hierarchical category roll-ups (e.g., "Home:Utilities" rolls up to "Home")

### Non-Goals

- Custom report creation by users (deferred to future - Story 8)
- Budget variance reporting (deferred pending Budget PRD - Story 5)
- Multi-currency support (out of scope for V3)
- Report scheduling or automated email delivery
- Export reports to PDF or Excel (separate feature)
- Retrieve report data for API (separate feature)
- Machine learning or predictive analytics

---

## User Stories

### Story 2248: User - Views a built-in income/expense report [DONE]

**Detailed Design:** [DESIGN-REPORTS-STORY-2248.md](DESIGN-REPORTS-STORY-2248.md)

**As a** user
**I want** to review a summary of my income and/or expenses over a period of time
**So that** I can understand where my money is going, and what changes I might want to make in my financial life

**Acceptance Criteria**:

- [X] User can select from a set of pre-defined income and/or expense reports
- [X] User's choice of report filters which categories are included or excluded
- [X] A grand total is shown at the end of each row if there are month columns
- [X] A percentage is shown at the far end of each row, after the grand total, giving the percentage of that row out of the whole report grand total
- [X] A grand total is shown at the bottom of each column, including all included categories
- [X] Subtotals are shown at each category level, e.g. there would be a subtotal for "Home:Utilities", and also one for "Home".
- [X] Report definition includes a choice of whether uncategorized transactions are included. If the report includes them, they are included as a top-level report item "Uncategorized".

**Acceptance Criteria for Scenario 2367:** Reports are shown in whole numbers only (no decimals)

- [X] All report figures are shown to the nearest whole number (no decimals)

#### Category

Reports expect certain category conventions. The following top-level case-insensitive categories (e.g "Income") category and all subcategories (e.g., "Income:Salary") are treated as described below.

- Income: All sources of income
- Taxes: Tax withheld or paid, typically income tax, but any tax payments are expected here.
- Savings: Explicit transfers to savings accounts, which are not expenses
- Transfer: Moving money around, which is not expected to show up in any category

All other categories are expenses. No special handling for unexpected signs (negative income is shown as negative).

#### Reports

Following are the standard income/expense reports

| Name | Categories | Default Level | Shows months by default
| --- | --- | --- | --- |
| Income | Income:* | 1 | No |
| Taxes | Taxes:* | 1 | No |
| Expenses | (All others):* | 1 | No |
| Savings | Savings:* | 1 | No |
| Transfers | Transfer:* | 1 | No |
| Income Detail | Income:* | 2 | Yes |
| Taxes Detail | Taxes:* | 2 | Yes |
| Expenses Detail | (All others):* | 2 | Yes |
| Savings Detail | Savings:* | 2 | No |
| All | * | 1 | No |
| All Detail | * | 2 | Yes |

**Notes:**

- **Default Report**: Expenses is the first report in the backend catalog and is
  selected when the workspace has no valid saved report selection. A valid saved
  selection takes precedence.
- **Category Filtering**: "Expenses" and "Expenses Detail" include all categories EXCEPT Income, Taxes, Savings, and Transfer. They also include uncategorized splits.
- **Category Depth Levels**: "Default Level: N" means show N category levels below the report filter root. The report root is represented by the grand-total footer, not a separate category row. At each displayed category level, show its subtotal before its indented descendants. For example:
  - Income report at Level 1 shows categories like `Income:Salary`, `Income:Bonus`; the bottom grand total is the total for `Income:*`
  - Income report at Level 2 shows subtotal rows like `Income:Salary`, followed by indented categories like `Income:Salary:Primary`; the bottom grand total is the total for `Income:*`
  - Expenses report at Level 1 shows top-level expense category rows like `Home`, `Transportation`
  - Expenses report at Level 2 shows each top-level category subtotal, such as `Home`, followed by indented categories like `Home:Utilities`
- **Hierarchy Formatting**: In a two-level report, all first-level rows are bold,
  even when they have no displayed children; second-level rows are normal weight
  and indented. One-level reports use normal-weight category rows. Formatting is
  independent of subtotal status and month-column visibility.
- **Row Ordering**: The backend sorts categories within each parent by signed
  annual total, including all descendant amounts. Top-level categories are sorted
  amongst themselves, and each parent's children are sorted independently while
  remaining immediately below their parent. Report definitions select ascending
  order except Income and Income Detail, which use descending order. Equal totals
  are ordered by category name case-insensitively, then ordinally for stability.
- **Future Depth Formatting**: Original YoFi supports up to four displayed levels.
  In a four-level report, level four is unformatted, level three is bold, level
  two is highlighted, and level one is highlighted more strongly. Deeper levels
  are not planned because the visual hierarchy stops making sense.

### Story 2249: User - Configures report display (report-config) [DONE]

**As a** user
**I want** customize how the report is shown to me
**So that** I can drill into a certain area to understand more **or** zoom out to view the data at a higher conceptual level

**Acceptance Criteria**:

- [X] User can choose whether to show independent month values with a row total, or show whole year only. The default is an aspect of report definition.
- [X] User can choose how many levels deep of categories to show. The default level is an aspect of the report definition.
- [X] Settings auto-save whenever changed
- [X] Display settings are persisted per-report, per-tenant in browser localStorage
- [X] User can click "Reset" to clear display settings for that specific report and restore definition defaults, without changing the workspace's selected year

#### Scenario 2228: User can select report year [DONE]

**Detailed Design:** [DESIGN-REPORT-YEAR.md](DESIGN-REPORT-YEAR.md)

**Acceptance Criteria**:

- [X] The selected year applies to all reports within the selected workspace; switching reports does not change it
- [X] The selected year auto-saves per-tenant in browser localStorage and is restored after reload or returning to that workspace; workspaces remember independent years
- [X] When no valid saved year is available, use the backend-provided current-year default
- [X] User can choose which year to display. Except as otherwise described later, reports are always in the context of a single calendar year

### Story 2343: User - Views a report in chart form (report-charts)

**As a** user
**I want** to visualize the report
**So that** I can process the information better as a visual learner

**Acceptance Criteria**:

- [ ] For any report I an shown the data in an easy-to-understand chart form as well as tabular form.
- [ ] Month-by-month reports and multi-year reports display as line charts showing top-level categories only. The chart is positioned above the report.
- [ ] Annual-only reports reports display as donut charts. The chart is positioned to the left of the report on sufficiently large screens, else above the report on smaller screens.
- [ ] Charts are not interactive (no drill-down from charts)
- [ ] No accessibility requirements for charts

**Technical Approach**:

1. In Original YoFi, we used Charts.js, and had the server send down a JSON object which Charts.Js could consume directly. This approach worked well. I am open to alternatives, but we would need a clear case to move away from this.
2. Original YoFi has a color palette for charts, which we should support here: #540D6E, #EE4266, #FFD23F, #875D5A, #FFD3DA, #8EE3EF for the top 6 values, then all the others are collected together into "others" with color #7A918D .

### Story 2344: User - Views a report summarizing their financial situation (report-summary) [DONE]

**As a** user
**I want** to view a top-level summary of my entire income/expense picture
**So that** I can get a high-level sense of where we are

This is an "income statement" made easier to use for lay users. The sections are as follows. Unless otherwise noted these are the reports described in Story 1

**Left column**:

- Income
- Taxes
- Calculated Section: "Net Income". Rows: "Income", "Taxes" (both taken from grand total of above), "Total". Columns: Category, "$ Total", "% of Income"

**Right column**:

- Expenses
- Savings
- Calculated Section: "Net Savings". Rows: "Net Income" (taken from previous calculated section), "Expenses", "Total". Columns: "Category", "$ Total", "% of Net Income"
  - **Note**: Total = Net Income - Expenses, representing actual savings rate (explicit savings in "Savings" section + implicit savings remaining in bank account)

**Acceptance Criteria**:

- [X] Summary report includes a collection of high-level report sections
- [X] From each section which is backed by an underlying report, there is an affordance for me to drill into that and directly view a dedicated report at a lower level of detail.

**Technical Approach**:

- Each section should use existing ReportsTable control
- Each section has a category column, a $ total column, and a % total column, just like current annual only report
- Currently on reports table, the column header for the category column shows the category root for the report, EXCEPT for "Expenses". We should change that so "Expenses" report also shows "Expenses" there.
- Two columns on "large" breakpoint and above
- This may need some new data-test-id mechanism, because we will need a way to locate each individual table
- Links from summary report go to the corresponding "Detail" report, e.g. "Income" report is shown in the summary, and then the "Details" button should bring up the "Income Detail" report.

### Story 5: User - Views budget reports

**As a** user
**I want** to see how I'm doing against my budget plan
**So that** I can adjust my spending to stay on target

**NOTE**: This story depends on budget line items being implemented. See [`PRD-BUDGETS.md`](../budgets/PRD-BUDGETS.md) for budget line item CRUD and business rules.

**Acceptance Criteria**:

**Report Selection:**

- [ ] User can select from pre-defined budget reports comparing actual spending against budgeted spending

**Report Column Definitions:**

- [ ] Budget column shows cumulative budget available from budget line item StartDate to report date (sum of all elapsed periods based on frequency)
- [ ] Actual column shows cumulative spending from Jan 1 to report date (always full year regardless of budget StartDate)
- [ ] %Spent column shows percentage of budget consumed (Actual / Budget × 100%)
- [ ] Example: Budget $50, Actual $30, %Spent 60%
- [ ] Mid-year budget example: Budget starting 7/1 with $2000 yearly shows $2000 budget on 12/31, but Actual shows all spending from 1/1 (may exceed 100%)

**Report Header Information:**

- [ ] Budget reports show % complete of the year so far in header
- [ ] Users can compare spent% versus year% to assess pacing (e.g., 60% through year with 60% spent = on track)

**Pre-defined Budget Reports:**

- [ ] **"Full Budget"**: Shows hierarchy of categories with any budget applied within them, with rollup totals. Shows 2 columns: Category (with hierarchy), and Budget (total annual budget for entire year). No actuals comparison.
- [ ] **"All vs Budget"**: Shows all categories (Income, Expenses, Taxes, Savings, etc.) which have a budget, and rollup totals. Columns: Budget (cumulative to date), Actual, %Spent. Budget column cannot have zero values (categories without budgets are excluded).
- [ ] **"Expenses Budget"**: Like "Full Budget" but only shows expense categories (all categories except Income, Taxes, Savings, Transfer). Shows only budget column, no actuals comparison.
- [ ] **"Expenses vs Budget"**: Like "All vs Budget", but only Expenses. Includes both table view and chart view. Chart is double bar chart: X axis shows top-level expense categories in descending total budget amount, Y axis is $ amount. Each X-axis category shows pair of bars for "Actual" and "Budget". Mixed-level budgets are additive (e.g., $10k Transportation + $3k Transportation:Repairs:Jeep = $13k total rolled up to Transportation bar).

**Hierarchy and Rollup Behavior:**

- [ ] Budget column rolls up all budget line items in category tree (additive model per [`PRD-BUDGETS.md`](../budgets/PRD-BUDGETS.md) Story 3)
- [ ] Actual column rolls up ALL transactions in category tree (includes unbudgeted subcategories)
- [ ] Parent categories without direct budgets automatically show rolled-up values from children
- [ ] Users can adjust report hierarchy depth to drill into subcategories (follows existing report depth control from Story 2)

### Story 2345: User - Views complete history of income/expenses over multiple years (report-years) [DONE]

**Detailed Design:** [DESIGN-REPORT-YEARS.md](DESIGN-REPORT-YEARS.md)

**As a** user
**I want** to see how my income/expenses compare over all known time
**So that** I can detect larger-scale patterns, and plan for future spending

**Acceptance Criteria**:

- [X] This feature expands the "show months" selector to include a "multi-year" option
- [X] In this mode, columns are individual years
- [X] Same report configuration is otherwise available
- [X] User can choose year range (start, end). Defaults to timeframe covered by all known transactions

### Story 2346: User - Investigates transactions comprising a row, column, or cell in a report (report-drilldown) [DONE]

**As a** User
**I want** discover which transactions exactly comprise one of the numbers shown on a report
**So that** I can understand what underlying actions caused the result I'm seeing

**Acceptance Criteria**:

- [X] User can select any number on a report and drill in, opening the Transactions page in a new browser tab
- [X] Clicking a monthly cell (e.g., "Home:Utilities" for March) applies category AND month filters
- [X] Clicking anywhere on a row OTHER than a monthly cell (e.g. row header or row total) applies category filter for the entire year
- [X] Clicking a column header or column total will filter to that month for all categories included in the report (e.g., Income report shows 'Income' and all 'Income:*' categories)
- [X] Clicking subtotal rows (e.g., "Home") filters to all subcategories using special category matching mode described below.
- [X] Filters are visible and editable on the transactions page

#### Interaction with Transaction Filtering

The requirements we will have on filtering:

- [X] Reports can specify a date range
- [X] Reports can (and almost always will) specify *both* a date range and a category.
- [X] Reports can use special "Expenses" moniker to mean "all transactions not in Income, Taxes, Savings, or Transfer" top level categories
  - This moniker will not be used in conjunction with sub categories, e.g. we would not ask for "Expenses:Home". We would just send "Home"

- [X] Reports can specify a special matching model for categories
  - "Some:Thing" should not match "Many:Some:Things", which it would today if we didn't change anything.
  - "Some:Thing" should match "Some:Thing:Else" and (of course) "Some:Thing" directly, but not "Some:Things"
  - This matching mode will be indicated with a special character on the search, e.g. "^Some:Thing"

### Story 2280: User - Defines a custom report (custom-report)

**As a** user
**I want** define my own report
**So that** I can examine some aspect of my financial picture in a specific way I'm interested in

**Acceptance Criteria**:

- [ ] Custom reports are scoped to the workspace
- [ ] User with "Editor" workspace permission can create a custom report
- [ ] User with "Reader" workspace permission can view custom reports
- [ ] User can customize any of the existing built-in report parameters
- [ ] User has complete CRUD control of report definitions
- [ ] Custom report definitions are included in tenant data export
- [ ] Custom report definitions can be imported using tenant data import

**Technical Approach (UX Flow)**:

1. User chooses "Custom..." from the reports picker.
2. This exposes a custom report pane, which contains inputs for all the report definition items.
3. User can choose "Preview" to see the report live.
4. Sometimes this is enough, we just want to SEE the custom report, we don't need to save it.
5. User can choose "Save" to save the report. User must provide a name, whose default is "{Category Root} Custom Report".
6. Once saved, user can choose the new report from the report picker
7. When a custom report is selected from the report picker, its contents are shown. User can choose "Edit" to re-open the custom report pane and make update.
8. When editing, user can "Save" to commit the changes, including renaming the report, "Revert" to return to the original definition, "Preview" to see the changes without saving, or "Delete" to delete the whole report (with confirmation).

**Technical Approach (UX Flow)**:

This will add an tenant-scoped entity for custom reports. As noted in "Acceptance Criteria", above, this entity
fully participates in tenant data administration: Data deletion, export, and native import. (There are no
corresponding Original YoFi custom reports.)

---

## Technical Approach

**Layers Affected**:

- [x] Frontend (Vue/Nuxt): reports display page(s)
- [x] Controllers (API endpoints): Give API access to report generation logic for front end
- [x] Application (Features/Business logic): Generate reports
- [ ] Entities (Domain models)
- [x] Database (Schema changes): May need composite indexes on (TenantKey, Category, Year) for optimal split-based query performance (see Constraints section)

**Key Business Rules**:

1. **Split-Based Aggregation** - Reports aggregate split amounts by category, not transaction amounts. Each split contributes independently to its category total.

2. **Hierarchical Category Roll-ups** - Categories use `:` delimiter for hierarchy (e.g., "Home:Utilities:Electric"). Reports show both detail rows for each level and rollup subtotals for parent categories.

3. **Uncategorized Split Handling** - Whether uncategorized splits (empty string category) are included is defined per report. When included, they appear as top-level "Uncategorized" row. Each split in a multi-split transaction is counted independently.

4. **Drill-Down Navigation** - Clicking any report cell/row opens transactions page in new browser tab with appropriate filters applied. Clicking subtotal rows (e.g., "Home") filters to all subcategories ("Home:*"). Filters are visible and editable on transactions page.

5. **Year-over-Year Report** - Separate report type showing columns for each year where any data exists. Shows only years with data (no zero columns for missing years). No month-by-month view available for this report type.

6. **Report Configuration** - Report definitions are hard-coded in application (not database-stored). Category filtering is defined at report-definition level. Users select from pre-defined reports only (custom report creation is future).

7. **Performance Targets** - Single year reports must complete in <500ms. Multi-year aggregation (e.g., 15 years) must complete in <2s. Expected volume: 1,500 transactions per year per tenant (30,000 transactions over 20 years).

**Code Patterns to Follow**:

- Entity pattern: [`BaseTenantModel`](../../../src/Entities/Models/BaseTenantModel.cs) or [`BaseModel`](../../../src/Entities/Models/BaseModel.cs)
- CRUD operations: [`TransactionsController.cs`](../../../src/Controllers/TransactionsController.cs) and [`TransactionsFeature.cs`](../../../src/Application/Features/TransactionsFeature.cs)
- Tenant-scoped authorization: Existing pattern with `[RequireTenantRole]`
- Testing: NUnit with Gherkin comments (Given/When/Then)

### Depth Formatting

The formatting applied to a row in a report relates to it's depth versus the depth of the report overall. Imagine a 3-level report. The lowest, 3rd, level uses normal formatting. The same that we would see for the top level in a 1-level report. The top level in this report shows a "Level 3" format. Only 4 levels of formatting are shown. In the case of a five-level report, the lowest two levels would both use normal formatting.

This is currently implemented very roughly in `src\FrontEnd.Nuxt\app\components\reports\Table.vue` with the following:

```html
  :class="{ 'fw-bold': displayDepth === 2 && row.depth === 1 }"
```

We should improve this by applying a scoped style of `row-format-normal` for the bottom-most level, `row-format-level-1`, for one level up, and on up to `row-format-level-4` at the highest for the deepest reports.

---

## Known Parity Gap: Direct Amounts in Parent Categories

Original YoFi adds a synthetic child row only when a category has children
and also has transactions categorized directly to the parent. The synthetic
child's display name is an em dash (`—`), and its amount represents only those
direct transactions, separately from the other children.

For example, in a report displaying two or more levels, `Personal` could have
both `Personal:Clothing` expenses and expenses categorized simply as `Personal`.
Original YoFi shows the `Personal` roll-up, its `Clothing` child, and an additional
indented `—` child for the expenses categorized directly as `Personal`.

**Decision: Record only; do not implement at this time.** V3 currently includes
direct parent amounts in the parent's roll-up but does not add a synthetic child
to display them separately. Consequently, displayed children may not sum to the
parent total. It is not yet clear whether this difference is problematic. Try the
current behavior and revisit this parity gap only if experience warrants it.

## Open Questions

**All questions have been resolved and integrated into the appropriate sections above.**

### Blocking design decisions for Story 2343 (report-charts)

1. **Does “any report” include the Summary report?**
   - The `chart story` says any report, but the annual Summary contains multiple calculated tables rather than one ordinary report.
   - Should each Summary section receive its own donut, or should charts appear only on dedicated reports? The latter appears intended.

> No, the summary report is not included.

2. **Should multi-year reports have charts?**
   - The PRD requires a line chart for multi-year reports.
   - The implemented multi-year design explicitly excludes charts in `DESIGN-REPORT-YEARS.md`.
   - Confirm whether Story 2343 supersedes that exclusion.

> Yes, multi-year reports should (now) have charts. That's an update since multi-year charts were designed.

3. **How should donut charts represent negative or mixed-sign totals?**
   - Donuts cannot meaningfully display negative slices. This especially affects the **All** report, which combines income, expenses, taxes, savings, and transfers.
   - Options include excluding negative categories, charting absolute values, omitting the chart for mixed-sign reports, or defining different handling per report type.

> Aha, I see that in Original YoFi, when a donut chart would have mixed signs at the top level, we shift to a bar chart instead.

4. **What exactly constitutes “Others”?**
   - The screenshots and palette imply six leading top-level categories plus one aggregated **Others** series/slice.
   - Confirm that selection is based on signed report total across the complete displayed period, with ties following existing table ordering.
   - Also confirm whether zero-total categories are excluded.

> Others was only shown in the examples for Donut charts, but we should add them to line charts now too. "Others" is the sum of all categories not explicitly shown as a series.
>
> Sure, let's exclude categories whose entire series would be zero.

1. **How should “Others” be calculated?**
   - For donut charts: sum the remaining category totals.
   - For line charts: presumably sum the remaining top-level categories independently for each month/year.
   - Confirm that child rows are never separately plotted, even when the table depth is greater than one.

> For donut charts, that's right. For line charts, sum ENTIRELY for the whole chart. The idea overall is that the first color is reserved for the TOP category on the chart. So categories 7 through the remainder are summed together as "other"

2. **How should line-chart colors be assigned?**
   - Is the palette assigned by rank for each rendered report, so the top category is always purple?
   - Or should a category retain its color across reports and period changes? The six-color requirement is simpler if rank determines color, as the screenshots suggest.

> Right, the palette order should match the tabular report. So the FIRST item in the tabular report is always purple. Second is red, etc.

### Important UX clarifications

7. **What breakpoint means “sufficiently large”?**
   - The screenshots use side-by-side chart and table for annual reports, while monthly charts are above the table.
   - Confirm whether the annual layout switches from side-by-side to stacked at Bootstrap `lg`, or another defined breakpoint.

> Consider iPad Mini 6th generation with viewport 744x1133. Landscape is sufficiently large, portrait is not.

8. **What should appear when there is no chartable data?**
   - Recommended behavior: retain the table, hide the chart, and show a concise “No chart data” state within the chart region.
   - Confirm whether all-zero, fully negative, or entirely “Others” results are handled identically.

> Simply omit the chart as if we never implemented this feature.

9. **Are hover tooltips considered interactive?**
   - “Charts are not interactive (no drill-down from charts)” permits two interpretations:
     - no clicks, but tooltips remain enabled;
     - completely static rendering.
   - The screenshots likely originated from default Chart.js tooltip behavior.

> It looks like when we hover over a data point (or slice), we get a tool tip showing the series name, the value, and the color.

10. **Should chart titles be included?**
    - The screenshots show the report title and period above the chart, while the V3 page already displays a report heading.
    - Confirm that the chart should not duplicate the report title unless useful for identifying a saved/exported visualization.

> Charts should not duplicate title.

11. **Is the explicit “no accessibility requirements” intentional?**
    - Confirm that this means the existing table is accepted as the accessible equivalent, rather than requiring an accessible name, legend, or text description for the chart itself.

> I didn't want to spend extra time meeting accessibility requirements at this time, because everything may change. I'd rather come back later and clean up for

### Additional observations from the screenshots

- Donut view: six named slices plus a gray **Others** slice; legend below.
- Line view: top-level categories only, with a zero baseline and negative values visible.
- The line chart uses a full-width responsive layout above the wide monthly table.
- Currency axes are automatically scaled and amounts are whole numbers.
- Chart content should be derived from non-overlapping depth-one rows; summing displayed descendants would double-count rollups.

> Looks good.

The `budget-report story` defines a separate bar-chart contract. I would explicitly exclude that from Story 2343 unless the product owner wants this story to establish a shared chart framework.

> Yes, budget reports will introduce a whole new kind of chart. We'll handle that as part of budget reports.

---

## Success Metrics

**Feature Adoption**:

- **Report Usage Rate**: 70%+ of active users view at least one report per month (indicates reports deliver value worth returning to)
- **Drill-Down Usage**: 40%+ of report viewers use drill-down to transactions at least once (validates the new capability addresses a real need)

**User Engagement**:

- **Report View Depth**: Average of 2+ different report types viewed per session (indicates users explore multiple perspectives on their data)
- **Configuration Persistence**: 50%+ of users modify default report settings (depth level, month display) and those settings persist across sessions (indicates customization provides value)

**Performance**:

- **Query Performance**: 95%+ of single-year reports complete in <500ms, 95%+ of multi-year reports complete in <2s (meets user experience targets)
- **Error Rate**: <1% of report requests result in errors or timeouts (indicates stable, reliable functionality)

---

## Dependencies & Constraints

**Dependencies**:

- Requires PRD-TRANSACTION-SPLITS to be complete, so Category field is available. We are actually summarizing the **SPLITS** in the system
- Requires PRD-TRANSACTION-FILTERING to be complete, so we can show the drill-down. There may be changes required to that design to accommodate needs of report-driven filters

**Constraints**:

- Database technology choice may need revisiting if performance targets aren't met with SQLite.
- May need composite indexes on (TenantKey, Category, Year) for optimal split-based query performance

---

## Notes & Context

**Background**: This feature represents a core value proposition of the YoFi financial tracking application. While transaction entry and categorization are necessary data collection activities, reports transform that raw data into actionable insights that drive user decision-making about their financial lives.

**Design Philosophy**:

- **Progressive Disclosure**: Reports start at high-level summaries (Summary Report, Level 1 reports) and allow users to drill down progressively to more detail (Level 2+ reports, individual transactions). This prevents information overload while maintaining access to full detail when needed.
- **Split-Centric Model**: Reports aggregate transaction splits rather than transactions themselves. This correctly handles multi-category transactions (e.g., a single grocery receipt split between "Food" and "Home" categories) and aligns with how users conceptualize their spending.
- **Performance First**: Performance targets (<500ms single-year, <2s multi-year) define acceptable user experience. Implementation approach (real-time queries, pre-aggregation, indexes, caching) is flexible and should be chosen based on what achieves these targets most effectively.

**Evolution from V1**: This PRD captures proven patterns from YoFi V1 that worked well for users:

- The Income/Taxes/Expenses/Savings/All report structure maps to how users naturally think about their finances
- Chart.js provided reliable visualization without excessive complexity
- Category hierarchy with `:` delimiter proved intuitive and flexible

**New in V3**: Drill-down to transactions (Story 7) is a new capability designed to address a gap from V1. When users saw unexpected values in reports, they had to manually search transactions to understand what drove those numbers. Direct drill-down eliminates this friction.

**Related Documents**:

- [`PRD-TRANSACTION-SPLITS.md`](../transactions/PRD-TRANSACTION-SPLITS.md) - Defines split data model that reports aggregate
- [`PRD-TRANSACTION-FILTERING.md`](../transactions/PRD-TRANSACTION-FILTERING.md) - Defines filtering UX that drill-down navigation depends on
- [`PRD-GUIDANCE.md`](../PRD-GUIDANCE.md) - General guidance on PRD scope and structure

---

## Handoff Checklist (for AI implementation)

**Review Result**: ✅ **APPROVED** - Ready for implementation

- ✅ All user stories have clear acceptance criteria (Stories 1-4, 6-7 complete; 5, 8 appropriately marked as future)
- ✅ Open questions resolved and integrated into Technical Approach section
- ✅ Technical approach clearly indicates affected layers (Frontend, Controllers, Application, Entities, Database)
- ✅ Code patterns referenced with file links (all paths verified and corrected)
- ✅ All related document links verified and corrected
- ✅ Database layer properly marked with index requirements
