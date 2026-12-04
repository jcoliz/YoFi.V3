---
status: Approved
target_release: Beta 2
ado: https://dev.azure.com/jcoliz/YoFiV3/_workitems/edit/2346
parent: Feature 2207 Reports
prd: PRD-REPORTS.md
---

# Technical Design: Investigate Report Transactions

## Scope

This design covers Story 2346, “User - Investigates transactions comprising a row,
column, or cell in a report,” from [PRD-REPORTS.md](PRD-REPORTS.md).

In scope:

- Open the Transactions page in a new browser tab from report category rows,
  monthly cells, column headers/totals, row totals, percentages, and the grand
  total.
- Translate the selected report position into inclusive transaction date,
  category, and uncategorized filters.
- Support report-wide category filters, including the `Expenses` moniker.
- Add hierarchy-aware category filtering indicated by a leading `^`.
- Expose the generated filters in the Transactions page so they remain visible
  and editable.
- Preserve the filter values through refresh and URL sharing within the existing
  tenant/workspace context.

Stories 2248 and 2249 remain the source of the report's rows, totals, year, depth,
and month visibility. Story 2345 multi-year reports, charts, custom report
definitions, split-level display on the Transactions page, and export are out of
scope. No PRD acceptance criterion in Story 2346 is intentionally omitted.

The design must leave room for multi-year columns by representing drilldown dates
in the response-independent link builder rather than assuming the year is always
the only period dimension. Multi-year report UI and report filters remain out of
scope for Story 2346.

## Architectural Considerations

This feature follows the existing Clean Architecture and BFF flow. Report
aggregation remains authoritative in `ReportsFeature`; transaction matching
remains in `TransactionFilterHelper`; the controller only exposes the existing
report and transaction contracts; and the frontend translates a clicked report
position into a transaction-list deep link.

No new entity, persistence, dependency, background work, cache, or ADR is needed.
The new URL is a BFF presentation contract: the server continues to validate and
apply every filter, and the browser does not attempt to reproduce transaction
matching.

Hierarchy matching and `Expenses` are applied in the database query before
counting and pagination. The Application layer will not materialize all splits
and filter with LINQ-to-Objects. Both modes use existing tenant-scoped
`Transaction` and `Split` data and retain the current “transaction containing a
matching split” semantics of the transaction list.

## Design Decisions

| Decision | Alternatives considered | Rationale |
| -------- | ----------------------- | --------- |
| Use URL query parameters to open and initialize the transaction view | Copy filters to Pinia/localStorage; use a special API token | A URL is independent of the source tab, naturally survives refresh, is shareable, and exposes the applied criteria to the user. |
| Use ordinary links with `target="_blank"` and `rel="noopener"` for drilldown | Handle every report click with `window.open`; make the row itself non-semantic clickable UI | Links preserve browser behavior such as copy-link, keyboard activation, and opening in a tab while protecting the source page. |
| Add a report-result `TransactionCategoryFilter` value for report-wide scopes | Derive the filter from report IDs in Vue; send an internal filter enum | The report BFF already owns category inclusion rules. Returning the exact transaction-filter token avoids duplicating those rules in the frontend and supports later report definitions. |
| Use `^` for hierarchical category matching and retain ordinary substring matching | Replace all category matching with hierarchy matching; add a separate `categoryMatchMode` API parameter | The PRD explicitly specifies the `^` marker. Retaining existing behavior keeps current transaction-filter URLs backward compatible and avoids an API shape change. |
| Reserve the exact, case-insensitive input `Expenses` as the report moniker | Reserve every top-level expense category; infer Expenses only from report metadata | The reserved moniker is explicitly required by the PRD. A real category named Expenses remains selectable as hierarchical `^Expenses`. |
| Synchronize edited filters back to the URL with `replace` navigation | Initialize from the URL only | Without synchronization, refreshing after an edit would restore stale report criteria. `replace` avoids filling browser history with every blur/selection change. |
| Keep a matching transaction as the displayed unit even when it contains a split in another category | Return split rows or only the matching split amount | The existing Transactions page is transaction-oriented. This story drills to underlying transactions, not a new split-level ledger. |
| Treat zero values as clickable but do not link null/placeholder percentages | Hide all zero-value links; link every rendered placeholder | A zero report value can be the result of offsetting transactions and still has useful underlying rows. An em dash represents a null percentage and has no independently meaningful transaction query. |
| Represent uncategorized rows with `uncategorizedOnly=true` rather than a literal category | Introduce a synthetic `^Uncategorized` category or alter category storage | Transaction storage uses the empty string for uncategorized splits. Reusing the existing checkbox accurately represents the data and remains editable in the filter panel. |

## Entities

No entity changes are required. The feature reads existing tenant-scoped
`Transaction` and `Split` rows. `Split.Category` remains the category hierarchy
source, with the empty string representing an uncategorized split.

## Data

No `DbContext`, migration, entity configuration, index, constraint, conversion,
or new `IDataProvider` capability is required.

The existing transaction-list query already performs tenant and date filtering
and uses an `Any` predicate over splits. Hierarchical and reserved-root checks are
added as translatable `Where` expressions over that same query. Do not introduce
client-side evaluation or a second in-memory pass. If a production query-plan
review later identifies category matching as a measurable bottleneck, a separate
performance-focused ADR/design must justify any expression or trigram index; none
is introduced speculatively here.

## Data Integration Tests

No Data integration tests are required because there are no schema, migration, or
EF model changes. Provider translation of the new predicates belongs to the
Application integration fixture because this design changes an Application query
contract rather than the database schema.

## Application Features

### Report result metadata

Update [`ReportsDto.cs`](../../../src/Application/Dto/ReportsDto.cs) by adding this
final nullable property to `ReportResultDto`:

```csharp
string? TransactionCategoryFilter
```

XMLdoc: “Category token to apply when drilling from a report-wide total; null
when every category is included.”

Adding a nullable response property is backward compatible with the currently
deployed frontend. Existing constructor argument order changes only inside the
backend and is not serialized as positional data.

`ReportsFeature` derives the value from the selected internal report definition:

| Report definition | `TransactionCategoryFilter` |
| --- | --- |
| Income / Income Detail | `^Income` |
| Taxes / Taxes Detail | `^Taxes` |
| Savings / Savings Detail | `^Savings` |
| Transfers | `^Transfer` |
| Expenses / Expenses Detail | `Expenses` |
| All / All Detail | `null` |

No filter token is derived from a display label in the frontend. Keep this value
correct for `IReadOnlyList<ReportDefinition>` and future custom reports by making
it part of report construction.

### Transaction category filters

Update the public documentation for
[`TransactionsFeature.GetTransactionsAsync`](../../../src/Application/Features/TransactionsFeature.cs)
and the existing `category` parameter on
[`TransactionsController`](../../../src/Controllers/TransactionsController.cs).
The signature remains:

```csharp
Task<PaginatedResultDto<TransactionResultDto>> GetTransactionsAsync(
    int? pageNumber = null,
    DateOnly? fromDate = null,
    DateOnly? toDate = null,
    string? search = null,
    string? payee = null,
    string? category = null,
    string? memo = null,
    string? amount = null,
    bool uncategorizedOnly = false);
```

The category parameter supports these modes, evaluated case-insensitively:

1. Blank or whitespace: no category restriction.
2. Exact `Expenses` after trimming: a split is included when its top-level
   category is not `Income`, `Taxes`, `Savings`, or `Transfer`; an empty category
   is included as part of Expenses.
3. Leading `^`: remove the marker, sanitize the remainder with
   `CategoryHelper`, and match either the exact category or categories beginning
   with that path followed by `:`. `^Some:Thing` therefore matches
   `Some:Thing` and `Some:Thing:Else`, but not `Many:Some:Things` or
   `Some:Things`.
4. Any other nonblank input: retain the current sanitized literal substring
   behavior for backward compatibility.

A leading `^` with no category after sanitization throws a `ValidationException`
for field `category` with message “A category hierarchy filter requires a
category.” A token of `^Expenses` selects the literal Expenses hierarchy;
`Expenses` selects the reserved report moniker. Matching is case-insensitive and
uses segment boundaries. The reserved Expense exclusions use the same boundary
rule, so `IncomeTax` is an expense category while `Income:Refund` is not.

Implement the parsing and query predicates inside or directly beside
[`TransactionFilterHelper`](../../../src/Application/Helpers/TransactionFilterHelper.cs).
Do not add category match state to `TransactionsFeature` DTOs. The existing
public `category` string carries the complete mode.

`uncategorizedOnly` remains an additional AND constraint. A report-generated
uncategorized drill uses only this checkbox and leaves `category` blank. If a user
adds a category to an uncategorized-only filter, the intersection of the two
criteria is applied and may correctly return no rows.

Date range continues to be inclusive. Report links set both bounds, and do not
rely on local time conversion.

Tenant scoping continues to come from the feature's current tenant before every
filter and count. A drilldown never accepts a tenant identifier in an Application
method or trusts a tenant value from the browser query.

## Application Integration Tests

Extend
[`TransactionFilterFeatureTests.cs`](../../../tests/Integration.Application/Tests/Transactions/TransactionFilterFeatureTests.cs)
for the data contracts below. These tests use the existing fixture and execute
against PostgreSQL-backed EF Core.

| Test | Summary / contract |
| --- | --- |
| `GetTransactionsAsync_HierarchicalCategoryMatchesExactPathAndDescendantsAtSegmentBoundary` | “Filters a transaction by an exact category hierarchy and all descendants without substring false positives.” Seed direct `Some:Thing`, descendant `Some:Thing:Else`, `Some:Things`, and `Many:Some:Things` transactions, then verify only the first two are returned from `^Some:Thing`. This proves `ToLower`, equality, `StartsWith`, and the colon boundary translate and execute in PostgreSQL. |
| `GetTransactionsAsync_ExpensesFilterIncludesOnlyNonReservedRootsAndUncategorized` | “Applies the report Expenses moniker with tenant scoping.” Seed Income, Taxes, Savings, Transfer, uncategorized, `Home`, and `IncomeTax` splits; verify Home, uncategorized, and IncomeTax transactions are returned. This proves all exclusion branches and empty-category behavior translate without client evaluation. |
| `GetTransactionsAsync_ReportDrilldownFiltersDateAndCategoryBeforePagination` | “Applies inclusive report dates and hierarchical category matching before count and pagination.” Seed boundary dates inside the selected range, adjacent out-of-range dates, and matching/nonmatching categories; verify metadata and results are both scoped. This covers the composed report-to-transaction contract. |

Extend unit coverage for parser edge cases, including whitespace/casing, `^`
without a path, literal substring compatibility, and direct `^Expenses` behavior;
those cases do not require additional database integration tests.

## Controllers

No new route is added. Update the following existing contracts only:

| Method | Route | Tenant role | Request body | Success response | Error responses |
| --- | --- | --- | --- | --- | --- |
| GET | `/api/tenant/{tenantKey:guid}/reports/{reportId}` | Viewer | None; existing `year`, `displayDepth`, and `showMonths` query parameters | 200 `ReportResultDto`, now including nullable `TransactionCategoryFilter` | 400 invalid year/depth; 404 unknown report; 401/403/500 through existing middleware |
| GET | `/api/tenant/{tenantKey:guid}/transactions` | Viewer | None; existing filters including `category` | 200 `PaginatedResultDto<TransactionResultDto>` | 400 invalid date range, amount, or hierarchy filter; 401/403/500 through existing middleware |

The report action remains summary: “Gets the selected built-in report for a
calendar year with optional display overrides.” The transactions action remains
summary: “Retrieves paginated transactions for the tenant, optionally filtered
by search, dates, and advanced criteria.” Update the `category` XMLdoc to describe
substring, `^` hierarchy, and `Expenses` semantics.

No logging event is added. Existing `[LoggerMessage]` boundary events continue to
be used by both controllers, and no filter value or sensitive transaction data is
logged. No new exception mapping is required because `ValidationException` and
`ProblemDetails` handling already exist.

Regenerate the frontend API client with
[`Generate-ApiClient.ps1`](../../../scripts/Generate-ApiClient.ps1). The frontend
continues to call `ReportsClient.getReport(...)` and
`TransactionsClient.getTransactions(...)`; only the generated report result type
gains the nullable property.

### Breaking changes

None. The additional response property is optional, the transaction endpoint
signature is unchanged, and ordinary category substring filters retain their
current behavior. Older frontends ignore `TransactionCategoryFilter`.

## Controller Integration tests

Extend the existing fixtures below. These tests prove HTTP binding, JSON response
shape, validation mapping, authorization, and tenant boundaries; provider-specific
matching remains covered by the Application integration tests.

| Test | Summary XMLdoc | Endpoint and contract |
| --- | --- | --- |
| `GetReport_AsViewer_ReturnsTransactionCategoryFilterContract` | “Verifies that every built-in report returns the transaction category token used for report-wide drilldown.” | `GET /api/tenant/{tenantKey:guid}/reports/{reportId}?year=2034`. Parameterize all eleven report IDs with expected `transactionCategoryFilter`: `^Income`, `^Taxes`, `^Savings`, `^Transfer`, `Expenses`, or JSON `null`. Authenticate as a Viewer with access to a seeded tenant. Expect 200 `application/json` and a `ReportResultDto` containing the exact token, including the property with a null value for All reports. Extend [`ReportsControllerTests.cs`](../../../tests/Integration.Controller/ReportsControllerTests.cs); existing unauthenticated, forbidden-role, unknown-report, and invalid-year tests already cover the same endpoint and need no duplication. |
| `GetTransactions_HierarchicalCategoryQuery_BindsEncodedTokenAndReturnsMatchingTransactions` | “Binds a report-generated hierarchy token and returns only exact or descendant split categories.” | `GET /api/tenant/{tenantKey:guid}/transactions?fromDate=2025-03-01&toDate=2025-03-31&category=%5ESome%3AThing`. Authenticate as a Viewer. Seed an exact `Some:Thing` transaction, a `Some:Thing:Else` descendant, `Some:Things`, an embedded path, and matching categories outside March. Expect 200 and `PaginatedResultDto<TransactionResultDto>` containing only the two exact/descendant March transactions, with `metadata.totalCount` equal to 2. Extend [`TransactionSearchControllerTests.cs`](../../../tests/Integration.Controller/TransactionSearchControllerTests.cs). |
| `GetTransactions_ExpensesCategoryQuery_BindsReportMoniker` | “Binds the reserved Expenses moniker and returns the report's expense transaction scope.” | `GET /api/tenant/{tenantKey:guid}/transactions?category=Expenses`. Authenticate as a Viewer. Seed `Home`, uncategorized, `IncomeTax`, `Income`, `Taxes`, `Savings`, and `Transfer` splits in the requested tenant. Expect 200 and only the `Home`, uncategorized, and `IncomeTax` transactions, with `metadata.totalCount` equal to 3. Extend [`TransactionSearchControllerTests.cs`](../../../tests/Integration.Controller/TransactionSearchControllerTests.cs). |
| `GetTransactions_EmptyHierarchyCategory_Returns400ProblemDetails` | “Rejects a hierarchy marker without a usable category path as structured validation failure.” | `GET /api/tenant/{tenantKey:guid}/transactions?category=%5E` as a Viewer. Expect 400 `application/problem+json`, `ProblemDetails.status` 400, and a validation error keyed by `category` with message “A category hierarchy filter requires a category.” Extend [`TransactionSearchControllerTests.cs`](../../../tests/Integration.Controller/TransactionSearchControllerTests.cs). |
| `GetTransactions_HierarchyFilterWithAccessToBothTenants_ReturnsOnlyRequestedTenantData` | “Keeps hierarchy-filtered transactions isolated to the tenant named by the route.” | `GET /api/tenant/{tenantKey:guid}/transactions?category=%5EHome`. Use a multi-tenant client whose user is a Viewer of two tenants, with a matching `Home:Utilities` transaction in each. Expect 200 and only the transaction from the route tenant. Extend [`TransactionSearchControllerTests.cs`](../../../tests/Integration.Controller/TransactionSearchControllerTests.cs). |

No new authorization test is required solely for the additional report JSON
property: `GetReport_WithoutAuthentication_ReturnsUnauthorized` and
`GetReport_WithoutTenantAccess_ReturnsForbidden` in `ReportsControllerTests`
already exercise the unchanged route authorization. Likewise,
`GetTransactions_SearchWithoutAuthentication_Returns401WithProblemDetails` and
`GetTransactions_SearchWithoutTenantAccess_Returns403WithProblemDetails` already
prove the transaction action's Viewer gate. The new hierarchy-specific isolation
test above verifies that the new query branch cannot broaden the current tenant.

## Front End

### Report drilldown URL utility

Add
[`app/utils/reportDrilldown.ts`](../../../src/FrontEnd.Nuxt/app/utils/reportDrilldown.ts).
JSDoc summary: “Builds transaction-page URLs that preserve the tenant, date, and
category scope represented by a report position.”

Expose these signatures using generated report DTO types:

```ts
export interface ReportDrilldownScope {
  categoryPath?: string
  uncategorized?: boolean
  month?: number
}

export function buildReportDrilldownHref(
  report: ReportResultDto,
  scope: ReportDrilldownScope = {},
): string
```

The source URL always points to `/transactions`. It sets:

| Report position | `fromDate` / `toDate` | Category criteria |
| --- | --- | --- |
| Category monthly cell | First/last calendar day of that month in `report.year` | Row category as `^<CategoryPath>`, or `uncategorizedOnly=true` |
| Row header, row annual total, or row percentage | January 1/December 31 of `report.year` | Same as the monthly row |
| Month header or footer monthly total | First/last day of that month | `report.transactionCategoryFilter`, if present |
| Grand-total label, annual total, or grand-total percentage | January 1/December 31 | `report.transactionCategoryFilter`, if present |

Omit blank parameters. Encode `^` with standard URL encoding. The utility returns
an `HTMLAnchorElement`-compatible relative URL, never `javascript:` or an
external URL. `month` is 1-based and the builder throws on values outside 1–12.

### Report table

Update [`app/components/reports/Table.vue`](../../../src/FrontEnd.Nuxt/app/components/reports/Table.vue).
Its Nuxt auto-import name remains `ReportsTable`. The existing prop is unchanged:

```ts
{ report: ReportResultDto }
```

There are no component emits. The component turns each transaction-backed value
into an anchor created by the utility and uses `target="_blank"`
`rel="noopener"`. Links inherit table text color and retain an underline or
comparable focus/hover affordance. Each linked area also has an accessible label
that identifies the category/month or report/month scope.

Apply links as follows:

- Monthly column headings: month drilldown for all categories in the report.
- Category row header: annual row drilldown.
- Every monthly body amount: month and row drilldown.
- Row annual total and signed percentage: annual row drilldown.
- Every footer monthly total: month and report-wide drilldown.
- Grand total label, annual grand total, and 100% footer percentage: annual and
  report-wide drilldown.

The Category and Total headers are not links. A no-data row has no drill links.
A null monthly amount/percentage remains an em dash rather than a link. Numeric
zero values, including percentages, remain links when they are not null.

The page has no new loading or error operation because URL construction is local.
An incomplete generated DTO at runtime must fail validation in the existing
report-load path rather than generate a misleading broad filter; specifically,
require an integral `year` and valid row/month values before rendering links.

### Transaction filter URL synchronization

Add
[`app/utils/transactionFilterQuery.ts`](../../../src/FrontEnd.Nuxt/app/utils/transactionFilterQuery.ts).
JSDoc summary: “Parses and serializes transaction advanced-filter query values for
transaction-list deep links.”

Public signatures:

```ts
export function parseTransactionFilterQuery(
  query: LocationQuery,
): TransactionAdvancedFilters | null

export function transactionFilterQuery(
  filters: TransactionAdvancedFilters,
): Record<string, string>
```

The parser recognizes `fromDate`, `toDate`, `category`, and
`uncategorizedOnly`; arrays, invalid dates, inverted date ranges, and invalid
boolean values return `null` so malformed external URLs do not silently broaden a
query. `transactionFilterQuery` emits `uncategorizedOnly=true` only when enabled
and omits blank values. Date strings are ISO `DateOnly` values and timezone-free.

Update
[`app/pages/transactions/index.vue`](../../../src/FrontEnd.Nuxt/app/pages/transactions/index.vue).
Its JSDoc continues to describe transaction listing and adds that it initializes
and synchronizes advanced filters from route query parameters.

After authentication and preference initialization, but before the first
transaction request:

1. Read the route query once for deep-link criteria.
2. When criteria are present and valid, replace the in-memory transaction search
   store query: clear quick search, set the complete advanced filters, set page 1,
   and expand the filter panel. This prevents retained criteria from a prior
   page session from changing the report scope.
3. When the query is absent, preserve the existing in-session store behavior.
4. When the query is present but invalid, do not load a transaction request with
   partial criteria. Show the normal page error presentation with a 400-style
   message: “The transaction filter link is invalid.” A Retry action should clear
   the invalid recognized query parameters and load the default retained query.

After every successful filter commit or Clear All, replace the route query while
preserving unrelated query parameters. The page must not react to its own URL
update as a fresh deep-link initialization. Changing pagination does not need a
new filter parameter and keeps the same route. Changing workspaces on a
filter-link page retains the visible filters, because the route represents the
investigation criteria and the existing controller applies them to the newly
selected tenant; this does not weaken tenant authorization or isolation.

The filter panel needs no new fields. It remains the visible/editable source of
truth. Update the category field's help text to explain that `^Home:Utilities`
means that category and descendants, `Expenses` means report expenses, and a
normal value retains substring matching. Keep `input-test-id="category-filter"`.

If a drill link is copied or refreshed while the user's available workspace list
no longer contains the source workspace, existing workspace-selection behavior
applies. The link itself never grants access and no browser-supplied tenant ID
bypasses `RequireTenantRole`.

### Store behavior

Update [`app/stores/transactionSearch.ts`](../../../src/FrontEnd.Nuxt/app/stores/transactionSearch.ts)
only if needed to atomically replace quick search and filters during initialization.
Add `replaceQuery(search: string, filters: TransactionAdvancedFilters): void` with
JSDoc: “Replaces the complete in-memory transaction query and returns to page
one.” Existing consumers and normal in-session retention are unchanged. The store
remains browser-memory only; no localStorage key is added for transaction
criteria.

### Test IDs

| data-test-id | Element | Purpose |
| ------------ | ------- | ------- |
| `report-row-drilldown` | Category row header anchor | Annual category/hierarchy drilldown |
| `report-month-drilldown` | Monthly body amount anchor | Category and month drilldown |
| `report-row-total-drilldown` | Annual row total anchor | Annual category drilldown |
| `report-row-percentage-drilldown` | Row percentage anchor | Annual category drilldown |
| `report-month-heading-drilldown` | Monthly column heading anchor | Report-wide month drilldown |
| `report-month-total-drilldown` | Footer monthly amount anchor | Report-wide month drilldown |
| `report-grand-total-label-drilldown` | Grand-total label anchor | Report-wide annual drilldown |
| `report-grand-total-drilldown` | Annual grand total anchor | Report-wide annual drilldown |
| `report-grand-percentage-drilldown` | Footer percentage anchor | Report-wide annual drilldown |
| Existing `filters-toggle-button` | Transactions page Filters control | Used to reveal and inspect report-applied criteria |
| Existing `from-date-filter` | From date field | Verify drilldown start date |
| Existing `to-date-filter` | To date field | Verify drilldown end date |
| Existing `category-filter` | Category input | Verify and edit `^`/`Expenses` tokens |
| Existing `uncategorized-filter` | Uncategorized checkbox | Verify uncategorized drilldown |

Test IDs are constant where appropriate and unique among siblings. Functional
selectors must first scope to the report row or column before choosing a repeated
ID.

## Component Tests

Add focused pure-logic and component-contract coverage in
[`src/FrontEnd.Nuxt/tests`](../../../src/FrontEnd.Nuxt/tests):

| File | Tests (`it`) |
| --- | --- |
| `report-drilldown.test.ts` | “builds inclusive annual category links”; “builds monthly links with calendar boundaries”; “uses the report-wide filter for totals”; “uses uncategorized-only for synthetic rows”; “rejects a month outside 1–12.” |
| `transaction-filter-query.test.ts` | “round-trips report filter parameters”; “rejects partial, inverted, and duplicate date values”; “omits inactive filters”; “preserves a leading caret and URL-encodes category text.” |
| Update `reports-table.test.ts` (create if absent) | “renders target-blank links for row, monthly, and total scopes”; “leaves null report values as non-links”; “keeps zero-valued amounts drillable”; “does not render drill links in the no-data state.” |

Do not mount the Transactions page in frontend unit tests. Route initialization
and browser-tab behavior are functional-test contracts as required by the
frontend test guide.

## Functional Tests

The drilldown workflows reuse the existing transaction seeding, report selection,
filter editing, and transaction-list assertion steps. The report-specific steps
cover opening each supported drilldown position in a new tab and transferring the
opened Transactions page to the primary test page for subsequent assertions.

```gherkin
Scenario: Investigating a subtotal row opens its annual transactions
  Given I have a workspace with the following transactions:
    | Date       | Payee            | Amount  | Category       |
    | 2025-02-10 | Home rent        | -900.00 | Home           |
    | 2025-06-15 | Home utility     | -100.00 | Home:Utilities |
    | 2025-03-01 | Restaurant visit | -40.00  | Food:Dining    |
  When user visits the "Reports" page
  And I select report year 2025
  And I select the "Expenses Detail" report
  And I open the Home row drilldown in a new Transactions tab
  Then the transaction filters should be:
    | Filter    | Value      |
    | From Date | 2025-01-01 |
    | To Date   | 2025-12-31 |
    | Category  | ^Home      |
  And the following transactions should be shown:
    | Payee        |
    | Home rent    |
    | Home utility |
```

```gherkin
Scenario: Investigating a monthly cell includes the category and month
  Given I have a workspace with the following transactions:
    | Date       | Payee           | Amount | Category       |
    | 2025-03-10 | March utility   | -75.00 | Home:Utilities |
    | 2025-04-10 | April utility   | -80.00 | Home:Utilities |
    | 2025-03-20 | March groceries | -60.00 | Food:Groceries |
  When user visits the "Reports" page
  And I select report year 2025
  And I select the "Expenses Detail" report
  And I open the March amount for Utilities in a new Transactions tab
  Then the transaction filters should be:
    | Filter    | Value           |
    | From Date | 2025-03-01      |
    | To Date   | 2025-03-31      |
    | Category  | ^Home:Utilities |
  And the following transactions should be shown:
    | Payee         |
    | March utility |
```

```gherkin
Scenario: Investigating a month column uses the report category scope
  Given I have a workspace with the following transactions:
    | Date       | Payee        | Amount  | Category       |
    | 2025-05-15 | May salary   | 1200.00 | Income:Salary  |
    | 2025-05-20 | May utility  | -100.00 | Home:Utilities |
    | 2025-04-15 | April salary | 1100.00 | Income:Salary  |
  When user visits the "Reports" page
  And I select report year 2025
  And I select the "Income Detail" report
  And I open the May column total in a new Transactions tab
  Then the transaction filters should be:
    | Filter    | Value      |
    | From Date | 2025-05-01 |
    | To Date   | 2025-05-31 |
    | Category  | ^Income    |
  And the following transactions should be shown:
    | Payee      |
    | May salary |
```

```gherkin
Scenario: Expenses moniker and hierarchy filters remain visible and editable
  Given I have a workspace with the following transactions:
    | Date       | Payee           | Amount  | Category       |
    | 2025-01-15 | Salary          | 1000.00 | Income:Salary  |
    | 2025-02-15 | Home payment    | -900.00 | Home           |
    | 2025-03-15 | Home utility    | -100.00 | Home:Utilities |
    | 2025-04-15 | Income tax prep | -50.00  | IncomeTax      |
  When user visits the "Reports" page
  And I select report year 2025
  And I select the "Expenses" report
  And I open the annual report total in a new Transactions tab
  And I change the Category filter from Expenses to ^Home
  Then the transaction filters should be:
    | Filter    | Value      |
    | From Date | 2025-01-01 |
    | To Date   | 2025-12-31 |
    | Category  | ^Home      |
  And the following transactions should be shown:
    | Payee        |
    | Home payment |
    | Home utility |
```

```gherkin
Scenario: Investigating an uncategorized report row uses the uncategorized filter
  Given I have a workspace with the following transactions:
    | Date       | Payee             | Amount | Category       |
    | 2025-07-15 | Uncategorized buy | -25.00 |                |
    | 2025-07-16 | Categorized buy   | -30.00 | Home:Utilities |
  When user visits the "Reports" page
  And I select report year 2025
  And I select the "Expenses" report
  And I open the Uncategorized row drilldown in a new Transactions tab
  Then the transaction filters should be:
    | Filter             | Value      |
    | From Date          | 2025-01-01 |
    | To Date            | 2025-12-31 |
    | Category           |            |
    | Uncategorized Only | true       |
  And the following transactions should be shown:
    | Payee             |
    | Uncategorized buy |
```

All five workflows verify the URL scope through the visible filter controls and
transaction list; none inspect implementation-only state. Functional tests seed
precise transactions through the Test Control APIs and wait for the new tab and
list hydration to finish.

## Open Questions

None. All Story 2346 decisions required by the PRD are resolved above.

## Completion Checklist

- [x] Every Story 2346 PRD acceptance criterion is traceable to this design.
- [x] Every section is present; untouched layers are explicitly identified.
- [x] Existing endpoints list tenant roles, responses, and error statuses.
- [x] No new exception or status mapping is introduced.
- [x] No schema, index, constraint, conversion, or new data-provider capability is introduced.
- [x] Application integration tests cover provider-specific hierarchy and Expenses translation contracts.
- [x] Controller integration tests cover the changed HTTP response, encoded query binding, validation, and tenant isolation.
- [x] Frontend component behavior, URL logic, and end-to-end workflows are identified.
- [x] All filter handling remains tenant-scoped and server-validated.
- [x] No level-of-effort estimates are included.
- [x] Existing files referenced by the design were verified in the repository.
