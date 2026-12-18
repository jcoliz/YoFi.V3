---
status: Draft
target_release: Alpha 1
prd_document: PRD-TRANSACTION-RECORD.md
parent: "Story 2234: User - Manage transactions"
ado: "Scenario 2365: Allow zero-amount transactions"
---

# Technical Design Document: Allow Zero-Amount Transactions

## Scope

This design covers **Scenario 2365, Allow zero-amount transactions**, added to
Story 2234, **User - Manage transactions**, in
[`PRD-TRANSACTION-RECORD.md`](PRD-TRANSACTION-RECORD.md).

The change removes the transaction-level prohibition on an amount of exactly
zero. It applies to every transaction creation and replacement path:

- native YoFi and original YoFi workbook imports;
- OFX/QFX bank import review and acceptance;
- interactive creation;
- full transaction editing; and
- the Test Control API used to arrange functional-test data.

The following criteria are implied by the PRD's requirement that zero amounts be
"universally allowed" and are included in this design:

| Additional acceptance criterion | Coverage |
| --- | --- |
| A zero-amount OFX/QFX transaction can be uploaded, reviewed, and accepted. | Application validation and Controller Integration tests |
| A newly created zero-amount transaction is persisted with a balancing single split whose amount is also zero. | Application, controller, and component tests |
| A zero-amount transaction can have multiple offsetting non-zero splits and remains balanced when their exact sum is zero. | Existing split rules; validator and split-operation regression tests |
| Existing transaction read, search, filter, display, reporting, and export paths preserve zero rather than treating it as missing. | Existing behavior; focused regression coverage only where the value is transformed |
| Blank or malformed amount input remains invalid. Zero is valid only as a successfully bound decimal amount. | Controller and existing validation behavior |

This design does not change the split upload rule that zero-valued rows in a
split-only XLSX workbook are ignored. It also does not change split add, edit,
delete, balancing, or upload rules. An explicitly entered split amount of zero
remains permitted by the existing `SplitEditDtoValidator`; workbook upload is
the existing exception because its PRD defines zero rows as non-importable.
Sample-data scenario definitions also continue to require meaningful non-zero
annual amounts; that is a scenario-authoring constraint, not a rejection of a
valid transaction DTO or a user import.

## Architectural Considerations

This is a validation-policy amendment within the existing Clean Architecture
and BFF flow described in [`docs/ARCHITECTURE.md`](../../ARCHITECTURE.md).
`TransactionEditDtoValidator` remains the common validation policy for
interactive create/update and workbook imports. Controllers remain thin, and no
schema, data-provider, dependency, caching, concurrency, or ADR change is
required.

## Design Decisions

| Decision | Alternatives considered | Rationale |
| --- | --- | --- |
| Allow zero for `Transaction.Amount`, but retain all other transaction validation. | Remove all amount validation, including decimal binding concerns. | The requirement changes only the non-zero business rule. Model binding still rejects malformed values, and existing date, payee, and length rules remain authoritative. |
| Represent an interactive or simple imported zero-amount transaction with one zero-amount `Split`. | Create no split for zero transactions; create an empty or synthetic split with another value. | `ImportModelFactory.Transaction` already guarantees one split whose amount equals the parent. This preserves the existing one-or-more-splits invariant and exact balance without a special case. |
| Permit split graphs for a zero total when their signed sum is exactly zero. | Require every split to be zero; require a single split. | Administrative transfers and corrections can consist of equal-and-opposite allocations. Existing split validators and exact-decimal balance logic already support this representation. |
| Apply the policy in the common `TransactionEditDtoValidator`. | Add exceptions to native, original, and interactive paths independently. | The common validator is already reused by interactive API validation and both YoFi workbook handlers, preventing import/API policy drift. |
| Keep sample-data generation's non-zero scenario constraint unchanged. | Allow generated patterns to round to zero. | Sample scenario annual amounts and deterministic generated records are content-generation inputs. Zero remains valid if supplied through a transaction/import workflow, but silently generating a zero-valued recurring sample would obscure a scenario authoring error. |
| Make no DTO, OpenAPI, route, or frontend shape change. | Add a compatibility flag or special response field. | The amount is already a `decimal` and the generated client is already a number. Only the validator and associated documentation/tests need to change. |

## Entities

No entity changes are required. The existing
[`Transaction`](../../../src/Entities/Models/Transaction.cs) persists any decimal
amount, and [`Split`](../../../src/Entities/Models/Split.cs) has no non-zero
constraint. Newly created and full-transaction-edited graphs continue to be
balanced by the Application layer; the permitted total itself may now be zero.
The existing ability to persist an advisory unbalanced split graph through
separate import workflows is unchanged.

## Data

No database, migration, `DbContext`, `IDataProvider`, constraint, precision,
index, or delete-behavior changes are required. Existing decimal currency
precision stores `0m` exactly. No database check should be added because the
old restriction was an Application validation rule, not a schema rule.

## Data Integration Tests

No Data Integration tests are required. The schema and EF mapping already
persist signed decimal zero, and this change introduces no data contract or
schema behavior.

## Application Features

### Transaction validation

Update
[`TransactionEditDtoValidator`](../../../src/Application/Validation/TransactionEditDtoValidator.cs):

- remove the `RuleFor(x => x.Amount).NotEqual(0)` rule and its
  `"Transaction amount cannot be zero"` message;
- remove "non-zero amount" from the validator's XMLdoc; and
- retain all date, payee, memo, source, external-ID, and category rules in
  their current order.

The validator continues to accept positive, negative, and zero `decimal`
amounts. Malformed values fail JSON/model binding before the validator runs.

Update the XMLdoc in
[`TransactionEditDto`](../../../src/Application/Dto/TransactionEditDto.cs) to
state that `Amount` accepts positive, negative, or zero values. The record
signature does not change.

No public `TransactionsFeature` method signature, exception, or authorization
behavior changes. Its existing implementations already preserve zero:

- [`TransactionsFeature.AddTransactionAsync`](../../../src/Application/Features/TransactionsFeature.cs)
  delegates graph construction to `ImportModelFactory`;
- `AddTransactionsAsync` does the same for OFX review completion and batch
  creation;
- `UpdateTransactionAsync` updates the amount and adjusts the first split so
  the exact sum still equals the new amount;
- `AddSplitAsync`, `UpdateSplitAsync`, `DeleteSplitAsync`, and
  `UploadSplitsAsync` continue to use exact decimal arithmetic. Their
  balancing split may become zero.

Update the
[`ImportModelFactory.Transaction`](../../../src/Application/Helpers/ImportModelFactory.cs)
documentation only to state that a newly created zero-amount transaction has
one zero-amount balancing split. Its implementation is unchanged.

### Native and original YoFi imports

No handler behavior changes are required. Both
[`NativeYoFiTransactionWorksheetHandler`](../../../src/Application/Services/NativeYoFiTransactionWorksheetHandler.cs)
and
[`OriginalYoFiTransactionWorksheetHandler`](../../../src/Application/Services/OriginalYoFiTransactionWorksheetHandler.cs)
already validate transaction rows through `TransactionEditDtoValidator`.
Removing the common non-zero rule makes a zero row valid at preview and import.

For a native transaction with `Category = SPLIT`, the existing split graph
must still contain at least one matching split and the exact split sum must be
zero when the transaction amount is zero. For an original transaction without a
separate split graph, the existing fallback creates one split equal to the
transaction amount, including `0m`.

`DataImportService.CreateOriginalTransactionsAsync` and
`UpsertNativeTransactionsAsync` require no new validation branch. Both persist
the existing validated graph unchanged.

### OFX/QFX import

[`OfxParsingHelper`](../../../src/Application/Helpers/OfxParsingHelper.cs) must
continue to map a parsed amount of `0m` without filtering it. The
[`ImportReviewFeature`](../../../src/Application/Features/ImportReviewFeature.cs)
stages the value unchanged, shows it during review, and passes it to
`TransactionsFeature.AddTransactionsAsync` when the review is completed.
`ImportModelFactory` therefore creates a single zero split for an accepted OFX
transaction with no separate split graph.

No implementation change is expected in these classes; regression tests make the
zero path an explicit contract.

### Test-control validation

Remove both transaction-total zero checks from
[`TransactionSplitsSeedRequestValidator`](../../../src/Controllers/TestControlController.cs):

- the sum-of-splits check when `Amount` is omitted; and
- the explicit `Amount` check when it is supplied.

The request still requires a nonempty split collection and validates every
supplied split with `SplitEditDtoValidator`. This allows functional tests to
seed balanced zero totals represented by offsetting splits or an explicit zero
total.

### Documentation consistency

Update the active validation description in
[`docs/VALIDATION-POLICY.md`](../../VALIDATION-POLICY.md) from "non-zero
amount" to "signed decimal amount, including zero." Comments and test names that
still describe zero as invalid must be replaced in the touched files. The new
scenario takes precedence over obsolete statements in earlier technical
designs.

### Validation unit tests

Update
[`TransactionEditDtoValidatorTests`](../../../tests/Unit/Tests/Validation/TransactionEditDtoValidatorTests.cs):

- **`Validate_ZeroAmount_Passes`** — summary: `Verifies that an otherwise valid
  transaction accepts an exact zero amount.` Assert there are no errors and no
  `Amount` failure.
- Update `Validate_MultipleFieldsInvalid_ReturnsAllErrors` so `Amount: 0m` is
  retained in the invalid combination and the assertions prove that date,
  payee, and memo still fail while amount does not.

### Workbook unit tests

Extend
[`NativeYoFiTransactionWorksheetHandlerTests`](../../../tests/Unit/Tests/TenantDataAdmin/NativeYoFiTransactionWorksheetHandlerTests.cs):

- replace `Preview_MixedValidAndZeroAmountRowsAllowsValidSubset` with
  **`Preview_ZeroAmountRowIsValidAlongsideNonzeroRow`** — summary: `Verifies
  native YoFi preview accepts zero transaction amounts.` Both rows are valid,
  and no `Amount` issue is returned.
- Update the multi-field validation test so zero no longer supplies an
  `Amount` error; the other five field errors remain.
- Add **`Preview_ZeroAmountSplitTransactionRequiresZeroSplitTotal`** — summary:
  `Verifies native split imports preserve an exact zero transaction total.`
  Use one `10m` and one `-10m` split and assert that preview succeeds; assert
  a mismatched total still produces `split_sum_mismatch`.

Extend
[`OriginalYoFiTransactionWorksheetHandlerTests`](../../../tests/Unit/Tests/TenantDataAdmin/OriginalYoFiTransactionWorksheetHandlerTests.cs):

- **`Preview_ZeroAmountWithoutSplitWorksheetIsValid`** — summary: `Verifies
  original YoFi transactions accept a zero amount with the fallback split.`
- **`Import_ZeroAmountCreatesZeroBalancingSplit`** — summary: `Verifies original
  YoFi import persists a zero transaction and its zero balancing split.`
- Update `Preview_InvalidRequiredValuesAndValidationReportErrors` so row 4 uses
  a genuinely invalid amount or another field; zero is no longer included among
  expected validation failures.

Extend the existing
[`ImportReviewFeatureTests`](../../../tests/Unit/Tests/Import/ImportReviewFeatureTests.cs)
unit fixture:

- **`CompleteReviewAsync_ZeroAmountTransactionCreatesBalancedGraph`** —
  summary: `Verifies accepted zero-amount OFX review rows create a zero
  transaction with one zero split.` Use the existing mocked transactions
  feature/data provider seam and inspect the staged entities passed to
  `AddRange`; do not duplicate duplicate-detection coverage.

Update
[`workspace-import-data-pane.test.ts`](../../../src/FrontEnd.Nuxt/tests/workspace-import-data-pane.test.ts)
fixtures to use a still-valid preview failure, such as
`Amount must be decimal.`, where the test intentionally demonstrates failed
worksheet rows. A test double must not claim that the server currently rejects
zero.

## Application Integration Tests

No new Application Integration data contract is introduced. The amount policy
is validation and DTO behavior, while persistence is already proven by the
existing create/batch/import provider operations. The Controller Integration
tests below exercise the real provider and database for the externally visible
regression paths.

No representative Application Integration test is added solely because a
method calls `IDataProvider`: this change introduces no query translation,
tracking, constraint, transaction, or navigation-loading contract.

## Controllers

No route, request shape, response shape, role, authorization rule, exception
mapping, or logging event changes. The affected existing endpoints are:

| Method | Route | Tenant role | Request body | Success behavior for zero amount | Existing error responses |
| --- | --- | --- | --- | --- | --- |
| POST | `/api/tenant/{tenantKey:guid}/transactions` | Editor | `TransactionEditDto` | `201 TransactionDetailDto`; `Amount` and `SplitsTotal` are zero; the single persisted split amount is zero; `IsBalanced` is true. | `400` remaining validation failures; `401` unauthenticated; `403` access denied; `500` infrastructure failure |
| PUT | `/api/tenant/{tenantKey:guid}/transactions/{key:guid}` | Editor | `TransactionEditDto` | `200 TransactionDetailDto`; the first split is adjusted so the split sum is exactly zero. | `400` remaining validation/category errors; `401`; `403`; `404` transaction not found; `409` conflict; `500` |
| POST | `/api/tenant/{tenantKey:guid}/admin/import/preview` | Owner | Multipart XLSX | `200 TenantDataImportPreviewDto`; valid zero-amount native/original transaction rows are counted as valid. | Existing file/workbook `400`; `401`; `403`; `404`; `500` |
| POST | `/api/tenant/{tenantKey:guid}/admin/import` | Owner | Multipart XLSX plus expected digest | `200 TenantDataImportResultDto`; zero graphs are committed. | Existing digest/workbook `400`; `401`; `403`; `404`; `500` |
| POST | `/api/tenant/{tenantKey:guid}/import/upload` | Editor | Multipart OFX/QFX | `200 ImportReviewUploadDto`; a parsed zero row is staged and counted. | Existing file/parsing `400`; `401`; `403`; `500` |
| POST | `/api/tenant/{tenantKey:guid}/import/review/complete` | Editor | None | `200 ImportReviewCompleteDto`; selected zero rows become transactions and balanced zero splits. | `401`; `403`; `500` |

The summaries on
[`TransactionsController`](../../../src/Controllers/TransactionsController.cs),
[`ImportController`](../../../src/Controllers/ImportController.cs), and
[`TenantDataAdminController`](../../../src/Controllers/TenantDataAdminController.cs)
remain accurate and do not need XMLdoc changes.
No new `[LoggerMessage]` event is added because controller control flow and log
outcomes do not change.

The API change is backward compatible. Deployed frontends send the same JSON
number field; clients that previously surfaced a `400 Amount` error will now
receive the existing success response. No API-client regeneration is required.

## Controller Integration tests

Update
[`TransactionsControllerTests`](../../../tests/Integration.Controller/TransactionsControllerTests.cs):

- Replace `CreateTransaction_ZeroAmount_Returns400BadRequest` with
  **`CreateTransaction_ZeroAmount_ReturnsCreatedAndBalancedGraph`** — summary:
  `Verifies the transaction API accepts and persists an exact zero amount.`
  Use an Editor and POST a valid `TransactionEditDto` with `Amount = 0m`.
  Assert `201 Created`, a `Location` header, response `Amount == 0m`,
  `SplitsTotal == 0m`, `IsBalanced == true`, and an empty public
  `Splits` collection, which is the established detail shape for a
  single-split transaction. Follow with a tenant-scoped GET and assert the same
  values, and use the test database fixture to assert one persisted split with
  amount `0m`.
- Add **`UpdateTransaction_ToZeroAmount_ReturnsOKAndRebalances`** — summary:
  `Verifies a full edit can change an existing transaction amount to zero.`
  Create a two-split transaction, PUT `Amount = 0m`, and assert `200`,
  `SplitsTotal == 0m`, exact balance, and the first split adjusted by the
  existing rule while the other split remains unchanged.

Extend
[`ImportControllerTests`](../../../tests/Integration.Controller/ImportControllerTests.cs):

- Add **`UploadAndCompleteReview_ZeroAmountOFXTransaction_PersistsBalancedTransaction`**
  — summary: `Verifies a zero-amount OFX transaction remains valid from upload
  through review acceptance.` Upload a minimal valid OFX body containing one
  `0.00` transaction as an Editor. Assert upload `200`, review GET contains
  amount zero, complete review `200` with accepted count one, and a subsequent
  transaction GET returns `Amount == 0m`, `SplitsTotal == 0m`, an empty public
  split collection, and `IsBalanced == true`; use the database fixture to
  verify the one persisted zero split.

No additional
[`TenantDataAdminControllerTests`](../../../tests/Integration.Controller/TenantDataAdminControllerTests.cs)
cases are required. The workbook endpoints are unchanged pass-throughs, while
the native and original preview and persistence branches are covered directly
by the worksheet handler unit fixtures listed above.

## Front End

No `.vue`, route, composable, store, generated API client, or locator changes
are required. The existing number inputs in
[`TransactionCreateModal`](../../../src/FrontEnd.Nuxt/app/components/transaction/CreateModal.vue)
and
[`TransactionEditPane`](../../../src/FrontEnd.Nuxt/app/components/transaction/EditPane.vue)
already initialize, submit, and render numeric zero. No truthiness check rejects
or replaces the amount in either form. The detail and list pages already format
numeric zero as currency and use server-derived balance fields.

The create form's zero value is intentional: opening the form may start at
`0.00`, and submitting it with all other required fields populated is valid.
Clearing the control must still let browser/model binding fail or surface the
existing required/request error; the frontend must not coerce a blank input to
an implicit zero as a side effect of this change.

### Test IDs

No locator contract is added or changed. The functional scenario relies on the
existing hierarchy:

| Locator hierarchy | Element | Purpose |
| --- | --- | --- |
| `create-transaction-modal` | Create dialog | Scope the creation workflow. |
| ├─ `create-transaction-payee` | Payee input | Enter the transaction payee. |
| ├─ `create-transaction-amount` | Amount input | Submit exact `0.00`. |
| ├─ `create-submit-button` | Create button | Submit the zero amount. |
| `row-{key}` | Transaction list row | Navigate to the created transaction. |
| `transaction-amount` | Detail amount value | Verify displayed `$0.00`. |
| `transaction-edit-card` | Detail edit pane | Scope the edit workflow. |
| ├─ `edit-amount` | Amount input | Edit to and from zero. |

## Component Tests

Add focused component coverage under
[`src/FrontEnd.Nuxt/tests`](../../../src/FrontEnd.Nuxt/tests):

- In a new `transaction-create-modal.test.ts`, `submits zero as a valid numeric
  amount` — mount `TransactionCreateModal`, set the required fields, submit with
  amount `0`, and assert the generated `TransactionEditDto.amount` passed to
  `createTransaction` is numeric zero and the modal emits `created`.
- In
  [`transaction-edit-pane.test.ts`](../../../src/FrontEnd.Nuxt/tests/transaction-edit-pane.test.ts),
  `submits zero as a valid edited amount` — initialize a non-zero transaction,
  enter `0`, submit, and assert the update client receives numeric zero and the
  `updated` event uses the successful response.
- In the same edit-pane fixture, `preserves a zero amount when transaction props
  initialize the pane` — assert the amount control displays `0`; the existing
  `amount || 0` expression remains semantically correct but this behavior is
  protected against a future missing-value regression.

The import-data pane's tests continue to verify partial worksheet failures, but
their mocked `Amount` error must describe a value that is still invalid.

## Functional Tests

Add one priority scenario to
[`TransactionRecord.feature`](../../../tests/Functional/Features/TransactionRecord.feature),
tagged `@category:scenario-2365`. The scenario uses the existing create and
detail-page infrastructure and marks only new wording.

```gherkin
Scenario: Zero amount transaction can be created and edited
    Given I am on the transactions page
    When I click the "Add Transaction" button
    And I fill in the following transaction fields:
        | Field  | Value              |
        | Date   | 2026-06-15         |
        | Payee  | Administrative fix |
        | Amount | 0.00               |
    And I click "Save"
    And I click on the transaction row
    And I click the "Edit" button
    And I change Amount to 10.00 # NEW
    And I click "Save"
    And I click the "Edit" button
    And I change Amount to 0.00 # NEW
    And I click "Save"
    Then the transaction amount should be "$0.00" # NEW
    And the transaction should be balanced # NEW
```

All `When` actions occur before assertions. Existing navigation, modal, and
field-table steps are reused. The two new amount-edit steps assert user-visible
behavior through
[`TransactionDetailsPage`](../../../tests/Functional/Pages/TransactionDetailsPage.cs);
they must not call the API directly. The final balance assertion may use the
existing displayed balance state or absence of the unbalanced alert; it must
not seed unbalanced state.

Native and original workbook imports and OFX completion are covered by the
focused unit/Controller Integration tests rather than additional browser
scenarios because their user-visible file-upload controls and partial-result
behavior are unchanged.

## Open Questions

None. A zero transaction total is valid in all transaction input paths. A
zero-valued split uploaded through the split-only workbook flow remains governed
by the separate split-upload requirement and is ignored as it is today.

## Completion Checklist

- [ ] Every PRD acceptance criterion in scope is traceable to a section of this design.
- [ ] Every section is present; untouched layers say so explicitly.
- [ ] Every affected endpoint lists its tenant role, request/response behavior, and errors.
- [ ] Every new exception has a status-code mapping; none are introduced.
- [ ] Every index, constraint, conversion, and new data-provider capability is covered; none are changed.
- [ ] Backward compatibility with the previous frontend is stated; no breaking changes are introduced.
- [ ] Every `data-test-id` used in Gherkin appears in the Test IDs table.
- [ ] Gherkin scenarios have all `When` steps before `Then` steps and reuse catalog wording where possible.
- [ ] No "TBD", "to be finalized", or "work remaining" text appears anywhere.
- [ ] Open Questions is empty.
- [ ] All relative links resolve to existing files.
- [ ] The author instruction block from the template has not been copied.
