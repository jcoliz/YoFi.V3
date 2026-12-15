---
status: Draft
target_release: V3.0
prd_document: PRD-TENANT-DATA-ADMIN.md
parent: Story 2224
ado: Scenario 2366
---

# Technical Design Document: Import Valid Rows and Ignore Invalid Rows

## Scope

This design covers Scenario 2366 under Story 2224: a user can confirm a workbook
import when it contains both valid rows and row-level validation failures. The
valid rows are imported, and the offending rows are reported but not persisted.

The change applies to the existing automatic data-import formats described by
[Import Data with Automatic Detection](DESIGN-DATA-IMPORT.md):

- Original YoFi `Payee`, `Transaction`, and `Split` worksheets.
- Native YoFi.V3 `PayeeMatchingRules`, `Transactions`, and `Splits` worksheets.

In scope:

- Distinguishing row-level failures from intentional skips and blocking worksheet
  errors.
- Continuing an import with the valid subset of source rows.
- Reporting valid, skipped, and failed row counts in preview, confirmation, and
  success UI.
- Preserving transaction/split integrity when a failed row affects a dependent
  graph.
- Returning the existing HTTP success response when at least one record is
  imported, including the failed-row counts in the result.

Out of scope:

- Changing the supported workbook formats, schemas, or upsert semantics.
- Ignoring missing or duplicate required headers, ambiguous formats, unreadable
  XLSX files, digest mismatches, missing dependency worksheets, or persistence
  failures. These remain blocking errors.
- Changing the existing per-worksheet persistence boundary or making a complete
  multi-worksheet import one database transaction.
- Adding original-value data to the downloadable CSV report, changing upload
  limits, or adding malware scanning.
- Bank OFX/QFX import and review behavior in
  [`ImportController`](../../../src/Controllers/ImportController.cs).

The design satisfies the proposed Scenario 2366 behavior for a representative
zero-amount transaction and for the same row-level failure class in the other
supported worksheets.

## Architectural Considerations

This change extends the existing format-detector, worksheet-handler, and
[`TenantDataImportFeature`](../../../src/Application/Features/TenantDataImportFeature.cs)
pipeline. It does not add an architectural layer or third-party dependency.

Worksheet handlers remain responsible for format-specific parsing and
validation. They will classify each omitted row as either an intentional skip or
a failed row and retain only valid records for persistence. The feature continues
to aggregate previews, enforce handler dependencies, compare the SHA-256 digest,
and re-analyze the workbook during import.

The import result remains partial-success oriented: row failures are returned as
counts and issue details rather than converted into an HTTP error. Request,
worksheet-structure, dependency, digest, and persistence failures continue to
use explicit error responses.

No entity, schema, or data-provider change is required. Tenant scoping remains at
the existing persistence boundary.

## Design Decisions

| Decision | Alternatives considered | Rationale |
| -------- | ----------------------- | --------- |
| Row-level validation failures do not block other valid rows. | Continue blocking the complete worksheet; stop at the first invalid row. | Scenario 2366 explicitly permits the user to import valid data without repairing and re-uploading every offending source row. |
| Reuse the existing `SkippedRows` issue collection for wire compatibility and mark each issue with `IsFailure`. | Add a separate `FailedRows` collection; replace the existing collections. | A trailing additive property preserves old callers and keeps the current preview/report UI able to display the issue. A derived `FailedRecordCount` separates failed rows from intentional skips for new clients. |
| Missing/duplicate required headers, malformed workbooks, ambiguous formats, and missing required worksheet dependencies remain blocking. | Treat every validation issue as non-blocking. | A handler cannot safely map a structurally invalid worksheet, and silently treating a schema failure as empty input would be unsafe. |
| `CanImport` requires at least one valid record across the workbook and no blocking errors. | Allow an import of zero records. | An import containing only failed or intentionally skipped rows performs no useful action and should return the existing 400 validation result if submitted directly. |
| A row is counted once as either valid, intentionally skipped, or failed. | Count a failed row in both skipped and failed totals. | The preview and result totals remain auditable and the aggregate summary is not inflated. |
| Dependent transaction/split graphs fail as a unit when they cannot remain complete and balanced after invalid rows are removed. | Import an unbalanced graph; preserve only a valid subset of one transaction's splits. | Financial integrity takes priority. Independent transaction rows still import. |
| Import returns HTTP 200 when at least one row passes preview validation and the operation completes, including nonzero `Failed` counts. | Return 207 or 400 for any failed row. | The existing API represents worksheet outcomes and partial success; a valid row can also be intentionally skipped during persistence, such as an original duplicate. HTTP 400 is reserved for no valid rows or a blocking request/workbook failure. |
| Duplicate nonblank native Keys follow row-failure rules: the first fully valid occurrence is retained and later occurrences fail. | Let the later row win; fail the entire worksheet. | First-valid-row behavior is deterministic, avoids last-write surprises, and supports independent rows without changing normal Key upsert behavior. |
| Intentional skips retain the existing `Skipped` count; invalid rows populate `Failed`. | Count every omitted row as `Skipped`. | Users and telemetry need to distinguish expected behavior, such as blank-category legacy rows or duplicate originals, from data that could not be imported. |
| Persistence exceptions remain fatal rather than becoming row failures. | Convert persistence errors into a successful `Failed` result. | A database failure cannot reliably be attributed to one source row and must not produce a success-shaped response. |

## Entities

No entity changes are required. The existing
[`Transaction`](../../../src/Entities/Models/Transaction.cs),
[`Split`](../../../src/Entities/Models/Split.cs), and
[`PayeeMatchingRule`](../../../src/Entities/Models/PayeeMatchingRule.cs) entities
already support the valid-row subset.

## Data

No `DbContext`, migration, index, constraint, value conversion, or
`IDataProvider` changes are required. Each handler continues to persist only the
validated DTOs produced during re-analysis, through the existing tenant-scoped
[`DataImportService`](../../../src/Application/Services/DataImportService.cs).

No database rule is used to decide whether a row is failed. Workbook validation
and dependency analysis occur before staging.

## Data Integration Tests

No Data integration tests are required: this change makes no schema or provider
change.

## Application Features

### Preview issue contract

Keep the existing `DataImportIssueDto` positional parameters and add one optional
trailing property-compatible value:

```csharp
public record DataImportIssueDto(
    int RowNumber,
    string Field,
    string Code,
    string Message,
    bool IsFailure = false);
```

- `IsFailure = true` means the row was not imported because it failed
  row-level validation.
- `IsFailure = false` means the row was intentionally skipped.

Keep
[`ImportWorksheetPreviewDto`](../../../src/Application/Dto/TenantDataImportDto.cs)
wire-compatible and add computed properties:

```csharp
public int FailedRecordCount =>
    SkippedRows.Count(issue => issue.IsFailure);

public bool CanImport => Errors.Count == 0;
```

`SkippedRecordCount` is redefined as the number of `SkippedRows` whose
`IsFailure` is false. `SkippedRows` retains its existing wire name and contains
both intentional-skip and row-failure issues so existing clients can still
display the details. New clients use `IsFailure` and `FailedRecordCount` to
separate the two states.

`Errors` is reserved for blocking worksheet errors such as missing or duplicate
required headers. Structural errors remain in `Errors` and do not move to the
non-blocking row collections.

Update
[`TenantDataImportPreviewDto`](../../../src/Application/Dto/TenantDataImportDto.cs)
without changing its public parameters:

```csharp
public bool CanImport =>
    FormatId is not null
    && Worksheets.Count > 0
    && Worksheets.All(worksheet => worksheet.CanImport)
    && Worksheets.Sum(worksheet => worksheet.ValidRecordCount) > 0;
```

The existing `ImportWorksheetResultDto` is unchanged. `Failed` changes from an
always-zero value to the number of source rows that failed validation and were
not persisted for that worksheet. `Skipped` remains the number of intentional
skips reported by the handler. `Created` and `Updated` continue to count committed
records.

### Handler behavior

Update these handlers:

- [`OriginalYoFiPayeeWorksheetHandler`](../../../src/Application/Services/OriginalYoFiPayeeWorksheetHandler.cs)
- [`NativeYoFiPayeeWorksheetHandler`](../../../src/Application/Services/NativeYoFiPayeeWorksheetHandler.cs)
- [`OriginalYoFiTransactionWorksheetHandler`](../../../src/Application/Services/OriginalYoFiTransactionWorksheetHandler.cs)
- [`NativeYoFiTransactionWorksheetHandler`](../../../src/Application/Services/NativeYoFiTransactionWorksheetHandler.cs)
- [`OriginalYoFiSplitWorksheetHandler`](../../../src/Application/Services/OriginalYoFiSplitWorksheetHandler.cs)
- [`NativeYoFiSplitWorksheetHandler`](../../../src/Application/Services/NativeYoFiSplitWorksheetHandler.cs)

Each handler must:

1. Validate the worksheet structure first. Structural issues populate `Errors`
   and suppress row parsing.
2. Parse every nonblank data row independently.
3. Place row-level parse, formula, key, value, and domain-validation failures in
   `SkippedRows` with `IsFailure = true`.
4. Place intentional omissions, including the existing blank-category legacy
   payee behavior, in `SkippedRows` with the default `IsFailure = false`.
5. Add only valid rows to the DTO collection passed to
   `DataImportService`.
6. Return the preview and import result from the same analysis rules so confirmed
   import cannot reinterpret a row differently.

Invalid transaction examples include a zero amount, invalid date, invalid
decimal, invalid payee, formula in a required cell, malformed native Key, or
duplicate nonblank Key. Invalid split examples include a malformed amount,
category, order, key, or `TransactionKey`.

Native Key uniqueness is evaluated after all other fields in a row validate.
An invalid row does not reserve its Key, so a later fully valid row with the same
Key can be imported. The first fully valid occurrence reserves the Key; later
occurrences with that Key fail with a duplicate-key issue.

### Dependent row graphs

Add internal graph-analysis helpers below the worksheet handlers:

- `OriginalYoFiTransactionGraphAnalyzer` maps original `Transaction` and `Split`
  rows once for both the transaction and split worksheet previews.
- `NativeYoFiTransactionGraphAnalyzer` maps native `Transactions` and `Splits`
  rows once for both worksheet previews.

These are internal Application services; they do not become controller or
frontend interfaces.

The graph analyzers apply the following rules:

1. An invalid transaction row is not included in the valid transaction set.
2. A split row is failed when its own fields are invalid, its parent is absent,
   its parent failed, or it refers to a transaction that does not accept explicit
   split rows.
3. After invalid split rows are removed, a native `SPLIT` transaction is valid
   only if at least one split remains and the remaining split total equals the
   transaction amount with the existing decimal comparison semantics.
4. An original transaction is valid only if its selected original split graph
   balances. If no valid explicit split rows remain, retain the existing
   category/default-split behavior only when the original transaction has no
   explicit split rows at all. A workbook that supplies invalid explicit splits
   cannot silently replace them with the transaction category.
5. When a transaction fails because its dependent graph is invalid, the
   transaction row and every dependent split row receive failure issues that are
   associated with their actual source rows.
6. Valid transactions in the same worksheet continue to import. Split rows for
   failed or absent transactions do not persist.

For a workbook with an invalid zero-amount transaction and one valid transaction,
the zero-amount source row is the only failed row if it has no splits. The valid
transaction remains in the handler's DTO collection and is committed.

### Import coordination

Keep these
[`TenantDataImportFeature`](../../../src/Application/Features/TenantDataImportFeature.cs)
methods:

```csharp
TenantDataImportPreviewDto Preview(byte[] file)

Task<TenantDataImportResultDto> ImportAsync(
    byte[] file,
    string expectedSha256,
    CancellationToken cancellationToken = default)
```

`ImportAsync` still recomputes detection and analyses the exact uploaded bytes.
It throws `TenantDataImportValidationException` only when:

- Format detection failed.
- No supported worksheet has a valid record.
- Any worksheet contains a blocking error.
- A required dependency worksheet is missing or was not completed.

For a preview with one or more valid rows and nonzero `FailedRecordCount`,
`CanImport` is true and all handlers receive only their valid DTO collections.
Each handler returns its analysis's `FailedRecordCount` in
`ImportWorksheetResultDto.Failed`.

The feature does not stage client-supplied preview data and does not accept
client-supplied failed-row decisions. The workbook digest still binds import to
the reviewed file.

Exceptions remain:

- `ValidationException`: unreadable/non-XLSX file or digest mismatch.
- `TenantDataImportValidationException`: no actionable valid data, blocking
  worksheet errors, or dependency failure.
- `OperationCanceledException`: cancellation observed by a handler or provider.
- Persistence exceptions: propagate without a success result.

Unit tests for parsing and classification are sufficient at the handler level.
Application Integration tests below cover real persistence of the valid subset.

## Application Integration Tests

Extend
[`TenantDataImportFeatureTests`](../../../tests/Integration.Application/Tests/TenantDataAdmin/TenantDataImportFeatureTests.cs):

- **`Import_OriginalTransactionsWithInvalidRow_CreatesOnlyValidTenantGraph`** —
  Summary: "Verifies invalid original transaction rows are reported and omitted
  while valid graphs persist." Data contract: validated DTO filtering plus
  tenant-scoped original transaction/split persistence. Use one valid and one
  zero-amount transaction with valid split data. Verify one transaction/split
  graph, one failed row, and unchanged other-tenant data. This requires a real
  EF transaction to prove the staged graph excludes the failed row.
- **`Import_NativeTransactionsWithInvalidRow_PreservesValidGraphs`** —
  Summary: "Verifies native row failures do not prevent independent valid
  transaction upserts." Use an existing target-tenant transaction for a valid
  update and a new zero-amount row that fails. Verify the valid update commits,
  no failed row is created, and the result reports one update and one failure.
- **`Import_NativeSplitGraphWithInvalidSplit_FailsGraphWithoutBlockingIndependentRows`**
  — Summary: "Verifies an unbalanced native split graph is omitted while
  independent transactions import." Verify the invalid parent and its splits
  are absent, another simple transaction is committed, and other-tenant
  transactions are unchanged.
- **`Import_OriginalPayeeRowsWithValidationFailure_CreatesValidRulesOnly`** —
  Summary: "Verifies invalid payee rules are reported without blocking valid
  rules." Verify only the valid rule persists and the tenant rule cache is
  invalidated once.

Pure row parsing, duplicate-key ordering, formula rejection, and aggregate count
behavior remain unit tests; no additional provider query or translation contract
is introduced.

## Controllers

The existing routes and role remain unchanged:

| Method | Route | Tenant role | Request body | Success response | Error responses |
| ------ | ----- | ----------- | ------------ | ---------------- | --------------- |
| `POST` | `/api/tenant/{tenantKey:guid}/admin/import/preview` | Owner | multipart `file` | `200 TenantDataImportPreviewDto`, including valid, skipped, and failed row information; an unsupported or worksheet-free workbook has `CanImport = false` | `400 ProblemDetails` for an unreadable or ambiguous workbook or request validation |
| `POST` | `/api/tenant/{tenantKey:guid}/admin/import` | Owner | multipart `file` plus `expectedSha256` | `200 TenantDataImportResultDto` when preview has at least one valid record and the operation completes, even when `Failed > 0` or a valid duplicate is later skipped | `400 ProblemDetails` for no valid records, blocking worksheet errors, dependency failure, or digest mismatch; `500 ProblemDetails` for persistence failure |

Update
[`TenantDataAdminController`](../../../src/Controllers/TenantDataAdminController.cs):

- Include failed preview and import totals in the existing
  `[LoggerMessage]`-attributed events.
- Do not log row values, payee names, categories, file names, or workbook content.
- Keep route-established tenant context authoritative.

No exception-to-status mapping is added. The prior frontend remains compatible:
the endpoint paths, result properties, and existing preview collections retain
their shapes; `IsFailure` and `FailedRecordCount` are additive properties. A
prior client may continue to show failed rows under "Rows needing attention"
and may import when the server's `CanImport` is true. The new client provides the
separate failed-row wording and aggregate summary.

### Breaking changes

None.

## Controller Integration tests

Extend
[`TenantDataAdminControllerTests`](../../../tests/Integration.Controller/TenantDataAdminControllerTests.cs):

- **`Import_AsOwnerWithOneInvalidRow_ReturnsPartialSuccessAndPersistsValidRow`** —
  Summary: "Verifies partial-validity imports return committed and failed
  counts." Authenticate as Owner of the route tenant. Preview a `Payee`
  workbook with one valid row and one invalid regex row. Verify preview is
  `200` with one valid, one failed, no blocking errors, and `CanImport = true`.
  Submit the same file and digest. Verify `200`, `Created = 1`, `Failed = 1`,
  and only the valid rule in the authorized tenant.
- **`Import_AsOwnerWithOnlyInvalidRows_ReturnsValidationProblem`** —
  Summary: "Verifies an all-invalid workbook is not treated as a successful
  import." Verify preview is `200`, `CanImport = false`, and the direct import
  request returns `400 application/problem+json` without writes.
- **`Import_WithMissingRequiredHeader_RemainsBlocking`** —
  Summary: "Verifies row partiality does not relax worksheet structure." Verify
  the preview has a blocking `missing_header` error, `CanImport = false`, and
  the import writes nothing.
- **`Import_AsOwnerWithPartialTransactionSuccess_ReturnsAggregateFailedCount`**
  — Summary: "Verifies transaction row failures are represented in the
  per-worksheet result." Verify `200`, `Failed = 1`, and only the valid
  transaction graph in the route tenant.

Existing unauthenticated, non-Owner, malformed-route, tenant-isolation, digest,
and file-validation tests remain valid and need no duplication.

## Front End

Update
[`ImportDataPane.vue`](../../../src/FrontEnd.Nuxt/app/components/workspace/ImportDataPane.vue).
Its Nuxt auto-import name remains `WorkspaceImportDataPane`.

JSDoc summary remains:

```ts
/**
 * Previews and confirms automatic tenant-data imports from original or native YoFi workbooks.
 */
```

Props and emits are unchanged:

```ts
workspace: TenantRoleResultDto

imported: [result: TenantDataImportResultDto]
'update:busy': [value: boolean]
```

The component behavior changes as follows:

- The generated client types are used; the generated
  [`apiclient.ts`](../../../src/FrontEnd.Nuxt/app/utils/apiclient.ts) file is not
  hand-edited.
- A worksheet summary displays `valid`, `skipped`, and `failed` counts.
- `import-row-issues` displays an issue's disposition as "Skipped" or "Failed".
  Blocking `Errors` are displayed as failed-to-preview blockers.
- The confirmation button is enabled when server `preview.canImport` is true.
  This includes previews with failed rows, provided at least one valid record
  remains.
- The confirmation modal states that failed rows will not be imported and shows
  each worksheet's valid, skipped, and failed counts.
- The primary confirmation action remains unavailable while busy.
- The success toast uses
  `"{X} record(s) imported successfully, {Y} record(s) failed."`, with normal
  singular/plural wording, where `X` is the
  sum of `Created + Updated` and `Y` is the sum of `Failed` across worksheet
  results. The values include zero so a complete success explicitly reports
  `0 records failed`.
- A nonzero skipped count does not contribute to imported or failed totals.
  Per-worksheet details remain available in the emitted result.
- Preview failure, digest mismatch, cancellation, transport errors, and
  persistence errors retain their existing explicit error states.
- Changing the selected file still clears preview, result, confirmation, issue,
  and error state.

The downloadable CSV report includes:

| Column | Value |
| ------ | ----- |
| Worksheet | Worksheet name |
| Row Number | One-based source row |
| Disposition | `Failed`, `Skipped`, or `Blocked` |
| Field | Source field |
| Issue Code | Stable issue code |
| Message | User-readable issue |

Values retain the existing spreadsheet-formula-safe CSV escaping.

### Test IDs

| Locator hierarchy | Element | Purpose |
| ----------------- | ------- | ------- |
| `import-data-card` | Import card | Existing root. |
| ├─ `import-preview` | Preview region | Scope preview content. |
| │&nbsp;&nbsp;├─ `import-worksheet-preview-{dataType}` | Worksheet section | Show valid, skipped, and failed counts. |
| │&nbsp;&nbsp;├─ `import-row-issues` | Issue list | Show blocked, failed, and skipped source rows. |
| │&nbsp;&nbsp;│&nbsp;&nbsp;└─ `issue-disposition` | Issue label | Distinguish `Failed`, `Skipped`, and `Blocked`. |
| │&nbsp;&nbsp;├─ `download-import-errors-button` | CSV button | Download all preview issues with disposition. |
| │&nbsp;&nbsp;└─ `import-data-button` | Import button | Open confirmation when `CanImport` is true. |
| ├─ `import-data-confirm-modal` | Confirmation modal | Review partial-import counts. |
| │&nbsp;&nbsp;├─ `import-data-confirm-button` | Confirm button | Import the valid subset. |
| │&nbsp;&nbsp;└─ `import-data-cancel-button` | Cancel button | Dismiss without importing. |
| └─ `import-result` | Success toast | Display the aggregate success/failed summary. |

Existing `data-test-id` values for the file chooser, selected file, detected
format, ignored columns, ignored worksheets, and preview action remain unchanged.

## Component Tests

Extend
[`workspace-import-data-pane.test.ts`](../../../src/FrontEnd.Nuxt/tests/workspace-import-data-pane.test.ts)
with behavior contracts:

- "enables confirmation when valid rows coexist with failed rows"
- "labels failed rows separately from intentional skips"
- "reports valid, skipped, and failed counts in the confirmation modal"
- "imports the valid subset and summarizes the aggregate result"
- "keeps the action disabled when the workbook has no valid rows"
- "keeps blocking worksheet errors distinct from failed rows"
- "includes disposition in the formula-safe CSV report"

Do not assert CSS classes or duplicated markup. Verify behavior, emitted events,
generated-client calls, and visible state through the documented test IDs.

## Functional Tests

Add the scenario to
[`WorkspaceData.feature`](../../../tests/Functional/Features/WorkspaceData.feature):

```gherkin
@category:story-2224
@category:scenario-2366
@category:data-import
Scenario: Import valid transactions and ignore failed source rows
  Given I have a native YoFi transaction workbook with 2 valid transactions and 1 zero-amount transaction # NEW
  When I open the workspace management page # NEW
  And I upload the native YoFi transaction workbook # NEW
  And I preview the upload # NEW
  And I confirm the data import # NEW
  Then I should see 2 valid transactions in the preview # NEW
  And I should see 1 failed transaction row in the preview # NEW
  And I should see the preview issue for the zero amount # NEW
  And I should see "2 records imported successfully, 1 record failed." # NEW
  And I should see exactly 2 transactions on the transactions page
```

The step order asserts UI state only after the user actions are complete. The
workspace remains available for the existing transactions-list assertion after
the final `Then` navigation.

New steps not present in the current step catalog:

- `Given I have a native YoFi transaction workbook with 2 valid transactions and 1 zero-amount transaction`
- `When I open the workspace management page`
- `When I upload the native YoFi transaction workbook`
- `When I preview the upload`
- `When I confirm the data import`
- `Then I should see 2 valid transactions in the preview`
- `Then I should see 1 failed transaction row in the preview`
- `Then I should see the preview issue for the zero amount`
- `Then I should see "{summary}"`

The final transactions-page step reuses the existing step definition.

## Open Questions

None.

## Completion Checklist

- [ ] Every acceptance criterion for Scenario 2366 is traceable to this design.
- [ ] Every template section is present; untouched layers say so explicitly.
- [ ] Every endpoint lists its tenant role, request/response types, and error statuses.
- [ ] Existing exceptions and status-code mappings cover each new failure path.
- [ ] No schema, index, constraint, conversion, or provider capability changed.
- [ ] Backward compatibility with the previous frontend is stated; no breaking changes are required.
- [ ] Every `data-test-id` used in Gherkin is covered by the Test IDs table or an existing step contract.
- [ ] Gherkin scenarios put all `When` steps before `Then` steps.
- [ ] No placeholder or deferred implementation text is present.
- [ ] Open Questions is empty.
- [ ] All relative links resolve to existing files.
