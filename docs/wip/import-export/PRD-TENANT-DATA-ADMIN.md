---
status: Approved, In Progress
target_release: V3.0
ado: Feature 2206
---

# Product Requirements Document: Tenant Data Administration

## Problem Statement

Users need comprehensive capabilities to manage their complete tenant dataset throughout its lifecycle - from initial setup and migration, through ongoing bulk updates, to eventual deletion. Without these capabilities, users face several problems:

1. **Migration barrier** - V1 users cannot easily migrate their complete dataset to V3
2. **Bulk editing limitation** - No way to make bulk changes across hundreds of records efficiently
3. **GDPR compliance gap** - Cannot export complete data or delete all data (right to portability and erasure)
4. **Evaluation friction** - New users cannot quickly populate sample data to evaluate the application

Users need a unified data administration feature supporting the complete lifecycle: import, export, bulk update, sample data loading, and complete deletion.

This PRD supersedes [Simple Data Administration](PRD-SIMPLE-DATA-ADMIN.md).
Implement needed capabilities directly in their intended final form; there is
no intermediate developer-only YAML import/export phase.

---

## Goals & Non-Goals

### Goals

- [ ] Provide **single unified Data Administration page** for all import/export operations
- [ ] Enable **flexible export selection** - any combination of entity types with year/date filtering
- [ ] Enable **automatic import detection** - system detects entity types in uploaded XLSX
- [ ] Support **Key-based create/update logic** for all imports (no review workflow)
- [ ] Enable **complete data deletion** for GDPR "right to be forgotten" compliance
- [ ] Provide **sample data loading** for new users evaluating the application
- [ ] Support **"export → edit in Excel → re-import" workflow** for bulk updates
- [ ] Be **data-agnostic** - work with any tenant entity types, not hardcoded lists
- [ ] Provide clear validation feedback when import files are malformed
- [ ] Maintain data integrity and referential integrity during all operations
- [ ] Support bulk operations efficiently (hundreds to thousands of records)
- [ ] Maintain tenant isolation during all operations

### Administration Access and Counts

- All data administration operations require the current workspace's Owner role,
  enforced on the backend as well as in the UI.
- Provide one shared operation returning supported entity types and their current,
  unfiltered record counts. Query on page load and refresh after imports and
  deletions, and when the current workspace changes.
- Reuse these counts for destructive confirmation, including the sample-data
  workflow; displayed counts do not guarantee the eventual deletion count.

### Non-Goals

- Real-time sync with external systems (separate feature)
- Import/export of attachments/files (require different handling)
- Scheduled/automated exports
- Cross-tenant import/export (security concern)
- Import from bank formats (OFX/QFX) - covered by Bank Import feature
- Import review workflow - XLSX imports apply directly
- Individual entity-specific pages - all operations on single unified page
- Hardcoded entity types - system should discover available entities dynamically

---

## Key Concepts

### Single Unified Page Approach

All data administration operations happen on one page:

- **No separate pages per entity type** - User doesn't navigate to "Transactions Export" or "Payees Import"
- **Flexible selection model** - User picks what they want (any combination)
- **Intelligent defaults** - Typical use case is to export only transactions for current year, so that's the default.
- **Consistent UX** - Same interface patterns for all entity types

### Data-Agnostic Design

The system works generically with any tenant entity types:

- **Dynamic entity discovery** - System queries available entity types at runtime
- **No hardcoded field lists** - Export includes all fields from entity schema
- **Generic XLSX mapping** - Column headers match entity property names
- **Special handling only where needed** - Splits→Transactions relationship is special case

### Key-Based Create/Update Logic

All XLSX imports use GUID Key matching to determine create vs. update:

- **Key field is always included** in exports
- **If imported record has a Key that matches existing record**: Update operation (edit existing)
- **If imported record has no Key or Key doesn't match**: Insert operation (create new with new GUID)
- **Records are imported directly** - no review workflow needed
- **This enables the "export → edit in Excel → re-import" workflow**

### XLSX Format Standard

All imports and exports use XLSX format exclusively:

- **Multi-worksheet support** - Single file can contain multiple entity types
- **One worksheet per entity type** - Worksheet name matches entity type name
- **Schema validation** - Column headers define expected fields
- **Cell values only** - Formulas are NOT evaluated during import
- **UTF-8 encoding** - Consistent character encoding across all files

### Special Case: Transactions and Splits

Transactions have a special relationship with Splits (one-to-many):

- **Splits always exported with Transactions** - User doesn't select them separately
- **Two worksheets in XLSX** - "Transactions" and "Splits" worksheets
- **TransactionKey foreign key** - Splits reference parent transaction via Key
- **Single-split display** - Put the sole split's Category in the Transactions row; do not add it to the Splits worksheet
- **Multiple-split display** - Put `SPLIT` in the Transactions Category cell and include all of that transaction's splits in the Splits worksheet
- **Import relationship** - When reloading a `SPLIT` transaction, find its split rows by TransactionKey in the Splits worksheet
- **Referential integrity validation** - Warn if splits reference non-existent transactions

---

## User Stories

### Story 2220: User - Export Data with Flexible Selection (data-export)

**As a** YoFi user
**I want** to export any combination of my entity types with flexible filtering
**So that** I can get exactly the data I need without downloading everything

**Scenario 2278: Acceptance Criteria for Export Native Payees only**

Scenarios 2278 and 2279 are designed and delivered together as Scenario 2279;
see [Native Payee Export and Import](DESIGN-NATIVE-PAYEE-EXPORT-IMPORT.md).

- [ ] User can download native payees
- [ ] User can accomplish this from Workspace Administration page (Settings or Workspace menu)
- [ ] Export section displays checkboxes for each available entity type
- [ ] System generates single XLSX file with one worksheet per selected entity type
- [ ] Each worksheet includes ALL fields from entity schema (including Key)
- [ ] Worksheet names match entity type names
- [ ] Column headers match entity property names
- [ ] File downloads with descriptive filename indicating entities selected
- [ ] System logs export operation (who, when, what types, date range, record counts)
- [ ] User sees confirmation toast with record counts per entity type

**Acceptance Criteria**:

- [ ] System dynamically discovers entity types (not hardcoded list)
- [ ] Special handling: "Transactions" checkbox automatically includes Splitss
- [ ] User can select any combination of entity types (one, some, or all)
- [ ] User can specify date range filter:
  - Year selector dropdown (showing years with data, plus "All Years")
  - Optional: Custom date range with inclusive Start Date and/or End Date; either endpoint may be omitted for an open-ended range
  - Year selection and custom date endpoints are mutually exclusive
  - Date filter applies only to date-based entities (transactions, budget transactions, etc.)
  - Non-date-based entities (payees, reports (in future)) ignore date filter
- [ ] "Select All" and "Clear All" buttons for entity type selection
- [ ] Export button displays count: "Export Data (N types selected)"
- [ ] Quick action: "Export All Data" button for one-click complete export:
  - Exports ALL entity types for current tenant with ALL date ranges (no filtering)
  - File downloads as `yofi-complete-export-{date}.xlsx`
  - Primary path for GDPR data portability compliance
- [ ] File downloads with descriptive filename indicating selection and date range
- [ ] File downloads with metadata sheet identifying the data as a native YoFi.V3 export (as opposed to legacy original YoFi)

### Story 2221: User - Import Data with Automatic Detection (data-import)

**As a** YoFi user
**I want** to import an XLSX file and have the system automatically detect what entity types it contains
**So that** I don't have to specify what I'm importing

**Scenario 2233: Acceptance Criteria for Original Payees only**:

For initial implementation we will implement payees ONLY (scenario 2233)

- [ ] User can navigate to Manage Workspace page
- [ ] Import section has file upload area (drag-and-drop or browse button)
- [ ] User uploads XLSX file
- [ ] Accepts original YoFi export format
- [ ] System automatically detects if Payee worksheet present and maps to entity types
- [ ] System displays preview of what will be imported with record counts per worksheet
- [ ] System validates XLSX structure (column headers match entity properties)
- [ ] If validation fails, shows specific error messages
- [ ] User reviews preview and clicks "Import Data" button
- [ ] For each record: Key-based create/update logic applies
- [ ] User sees comprehensive summary showing results for each entity type: "EntityName: X created, Y updated, Z failed"
- [ ] Imported/updated records appear immediately in their respective list views
- [ ] NO import review workflow - changes are applied directly
- [ ] If any records fail, user can download error report (CSV format)
- [ ] Import is transactional per worksheet (all or nothing per entity type)
- [ ] System logs import operation (who, when, what types, success/failure counts)

**Scenario 2279: Acceptance Criteria for Import Native Payees only**

For next step, we will implement the ability to export (Scenario 2278) and import (Scenario 2279)
native payees. The above criteria apply, plus:

- [ ] Accepts native (new) YoFi export format
- [ ] System automatically detects native payee worksheets present and maps to Payee Rules type

**Remaining Acceptance Criteria**

- [ ] System automatically detects worksheets present and maps to entity types:
  - Worksheet name matches entity type name → Will import that entity
  - "Splits" worksheet is special case (requires "Transactions" worksheet)
- [ ] System determines dependency order for import:
  - Entities without foreign keys first
  - Entities with dependencies after their referenced entities
  - Splits always imported after Transactions
- [ ] System validates referential integrity (e.g., splits reference valid transaction Keys)
- [ ] If referential integrity fails, system shows warning but allows proceeding
- [ ] System accepts native YoFi transactions format.

### Story 2222: User - Delete All Tenant Data

**As a** YoFi user exercising GDPR rights
**I want** to permanently delete all my data from the system
**So that** I can exercise my "right to be forgotten" or reset my workspace

**Acceptance Criteria**:

- [ ] Data Administration page has "Delete All Data" button in danger zone section
- [ ] System displays strong warning with confirmation dialog:
  - "⚠️ WARNING: This will permanently delete ALL your data"
  - "This action cannot be undone"
  - "You may want to export your data first" (with quick export button when complete export is available; deletion may ship before export)
- [ ] User must enter the target workspace's name to proceed; show the name with a copy button so copying and pasting is supported
- [ ] System deletes all tenant data in correct dependency order (reverse of import order)
- [ ] System logs the deletion operation (who, when, record counts per entity)
- [ ] User sees confirmation with record counts per entity type deleted
- [ ] User remains on Manage Workspace with refreshed counts, deletion results, and the sample-data action; keep the same workspace selected
- [ ] Tenant membership record is preserved (user remains member of tenant)
- [ ] Replace the temporary reset within sample loading with this standalone danger-zone action; loading samples remains a separate explicit operation

### Story 2223: User - Load Sample Data

**As a** new YoFi user evaluating the application
**I want** to load pre-built sample data
**So that** I can explore features without manually entering data

**Acceptance Criteria**:

- [ ] Data Administration page (or "Getting Started" page) has "Load Sample Data" section
- [ ] User can choose from pre-built sample datasets (e.g., "Personal Finance", "Family Budget", "Small Business")
- [ ] System displays preview: "This will add approximately X records across Y entity types"
- [ ] User clicks "Load Sample Data"
- [ ] System imports sample data using same Key-based create/update logic
- [ ] Sample data does NOT overwrite existing data (only creates new records, no Keys in sample files)
- [ ] User sees confirmation with record counts per entity type
- [ ] User can immediately explore the application with realistic data
- [ ] User can later delete sample data using "Delete All Data" if desired
- [ ] User can control the timeframe of the sample data.
  - Default will be from the first day of 12 months prior to the last day of 3 months prior.
  - e.g. If today is 6/15/2026, the default range is to 6/1/2025 to 3/31/2026
- [ ] User can download OFX files which match the schema of the sample data set
  - These OFX files will match the payee rules included in the data set
  - User can control the time range
  - Default is first day of 2 months prior to today (e.g. 4/1/2026 to 6/15/2026 in the example above)
- [ ] User is prompted to load sample data from the transactions page if there are no transactions and the user is an owner of the current workspace.

### Story 2224: User - Handle Import Errors Gracefully (import-errors)

**As a** YoFi user
**I want** clear feedback when my import file has errors
**So that** I can correct the issues and successfully import my data

**Acceptance Criteria**:

- [ ] System displays specific error messages during validation (worksheet name, row number, field name, error reason)
- [ ] System continues processing valid rows when possible (partial success allowed)
- [ ] User sees summary: "X records imported successfully, Y records failed"
- [ ] User can download detailed error report as CSV (worksheet, row, field, error, original data)
- [ ] System does not create partial/incomplete records (validation happens before insert)
- [ ] XLSX imports only accept cell values (formulas are NOT evaluated)
- [ ] If foreign key references fail (e.g., splits reference non-existent transaction), system shows warnings but allows proceeding
- [ ] Standard controller logging is applied (who imported, when, entity types, success/failure counts)

### Story 2364: Developer - Seed Sample Data into Seeded Tenant (seed-data)

**As a** YoFi developer
**I want** to seed sample data into my seeded tenants
**So that** I don't have to manually go through the data seeding steps every time I test the app locally

**Acceptance Criteria**:

- [ ] The existing extensible identity seeder is further extended to provide sample data
- [ ] The following could be added to `config.toml`, which will result in a default sample data set seeded into the identified tenant

      ```toml
      [[IdentitySeeder.Deployment.SampleData]]
      Key = "c1b14442-3129-4332-9f22-de6248342154"
      ```

- [ ] If the tenant already has one or more transactions over any timeframe, the `AlreadyExists` state is set.
- [ ] If the tenant is not found, the seeding step fails.
- [ ] The first scenario in the list of available scenarios is chosen.
- [ ] The latest available revision of that scenario is chosen.
- [ ] The dates are chosen as described in Story 2223's acceptance criteria, above.

**Technical Approach**:

- In the future, we may consider allowing more customization. For now, we just want to get something going.
- NuxtIdentity has an extensible seeding mechanism, which is triggered by implementing `ISeedStage` in an application class.
- See `src\Controllers\Tenancy\Seeding\TenantSeedStage.cs` for the current application-specific seeding we have.
- This sample data seeder is MORE application-specific than everything else in `src\Controllers\Tenancy`, so I would like to keep it somewhere else. The current idea is that the `Tenancy` could be moved to a platform library in the future. But sample data is purely application-specific.
- The Order needs to be high enough to ensure the the TenantSeedStage executes first, because it will be doing the seeding.
- We should re-use `SampleDataFeature` as much as possible. It would be okay to add additional methods there to support this.
- I had originally planned to implement ISeedStage using SampleDataFeature itself, however I ran aground figuring out how to get the tenant key there, when the Application doesn't have a way to work with tenants directly.

---

## Dependencies & Constraints

**Dependencies**:

- Multi-tenancy framework must be fully functional (tenant isolation)
- All entity types must implement `ITenantModel` interface for discovery
- All entity types must have GUID Key property
- Authentication/authorization must be working

**Constraints**:

- Must maintain tenant data isolation (users cannot import into other tenants)
- Import/export operations should complete within reasonable time for typical file sizes (up to 10,000 records per entity)
- Must handle UTF-8 encoding consistently
- File uploads must be validated for security (file type, size, malware scanning)
- Only GUID Keys are used in import/export - no database auto-increment IDs exposed
- Sample data must be representative but not too large
- Complete data deletion is irreversible - strong warnings required
- XLSX cell formulas are NOT evaluated (values only)
- Single page must remain performant and not overwhelming with too many options
- Generic approach must support current and future entity types without code changes

---

## Technical Approach

### Layers Affected

- [x] Frontend (Vue/Nuxt) - Data Administration page
- [x] Controllers (API endpoints) - Import/export/delete endpoints
- [x] Application (Features/Business logic) - XLSX processing, entity discovery
- [x] Entities (Domain models) - ITenantModel interface validation
- [x] Database (Queries) - Bulk operations, dependency ordering

### Key Components

- New: `TenantDataAdminController` - General administration endpoints for counts, import, export, and deletion under `/api/tenant/{tenantKey:guid}/admin`
- Existing: `SampleDataController` - Retains scenario discovery, preview, append-only sample loading, and sample OFX download under `/api/tenant/{tenantKey:guid}/admin/sample-data`; do not expand it into general administration
- New: `ImportExportFeature` - Business logic for XLSX processing
- New: `TenantDataAdminFeature` - General administration orchestration for counts and deletion, separate from sample generation
- New: Frontend page: `app/pages/data-administration.vue`
- Library: XLSX processing (consider ClosedXML or EPPlus)
- Sample generation: Bundled scenario definitions and `SampleDataFeature`, as specified in [Design: Workspace Sample Data](DESIGN-SAMPLE-DATA.md)

The unified administration UI composes these controllers; it does not require a
single controller. General counts and deletion remain administration operations,
including when used by the sample-data workflow. Application features may share
tenant-scoped persistence helpers without depending on sample generation.

See [Design: Tenant Data Administration](DESIGN-TENANT-DATA-ADMIN.md) for the
endpoint sketch for final-form counts, XLSX import/export, and deletion.

### Entity Discovery Mechanism

- Implementation will use the particular entity types available in the app.
- For the future we could consider a dynamic approach, however adding new entities will be rare.

### Native YoFi.V3 workbook identification

Native YoFi.V3 workbooks identify their source format with a reserved
`Metadata` worksheet. It contains `Name` and `Value` columns in columns A and B,
with a `Format` / `YoFi.V3` pair to identify the native format. This is a
workbook format identifier, not schema-version metadata.

The importer treats a recognized format marker as authoritative. If the marker
is absent, it may detect original YoFi using that format's worksheet and header
signatures; it must not guess when the evidence is unknown or ambiguous. Native
payee export/import metadata and worksheet details are specified in
[Native Payee Export and Import](DESIGN-NATIVE-PAYEE-EXPORT-IMPORT.md).

### Original YoFi export format

All original YoFi exports must be supported for import, in addition to natively exported YoFi.V3 exports

For payees, the schema is:
- Worksheet named "Payee"
- Integer "ID" column. We can ignore this.
- String "Name" column. If this column starts and ends with a slash `/`, this is a Regex rule
- String "Category" column.  Note that this column may have blanks, in which case we can ignore the containing row
- Boolean Selected column. We can ignore this.

For budget transactions, the schema is:
- Worksheet named "BudgetTx"
- Integer "ID" column. We can ignore this.
- Currency "Amount" column, with negatives indicating money expected to be spent
- DateOnly "TimeStamp" column, indicating when the money becomes available for that item
- String "Category" column.  Note that this column may have blanks, in which case we can ignore the containing row
- Integer "Frequency" column, which corresponds to "FrequencyName" column. 0 for Yearly, else the number of times in a year that the budget becomes available.
- String "FrequencyName" column, which gives the human-readable form of the frequency
- String "Memo" column, which can be blank.
- Boolean "Selected" column, which we can ignore
- "Reportables" column, which we can ignore

---

## Open Questions

- [ ] What file size limits should we enforce? (Defer until real-world testing)
- [X] Should we provide import templates as downloadable XLSX files? YES, sounds helpful.
- [X] Should we version the XLSX schema (e.g., include version metadata in file)? NO, keep it simple
- [ ] How many sample data sets should we provide initially? (Implementation detail, can be decided when implementing sample data)
- [ ] Should complete data export be async with progress tracking for very large datasets? (Implementation detail)
- [ ] Should we auto-expire deleted tenant data or keep tombstone records for audit? (Defer for later)
- [X] Should year selector show only years with actual data, or all years? -> Only years with active data
- [X] How to handle entity types with complex navigation properties? -> Design detail. The PRD is entity agnostic, the implementation doesn't need to be.
- [X] Should we support JSON format in addition to XLSX for API-friendly workflows? NO, API workflows would be their own feature.

---

## Success Metrics

- **Export Adoption**: 50%+ of users export data at least once
- **Flexible Export Usage**: 60%+ of exports use custom selection (not "Export All")
- **Bulk Update Usage**: 40%+ of users who export also re-import (export→edit→import workflow)
- **Sample Data Adoption**: 60%+ of new users load sample data during first session
- **V1 Migration Success**: Track how many V1 users successfully migrate using import
- **Error Rate**: <3% of imports fail with validation errors
- **GDPR Requests**: Track complete deletion requests (should be rare but available)
- **Page Usability**: <5% of users navigate away without completing intended action
- **Future Entity Support**: New entity types work without PRD changes (measure success of generic approach)

---

## Notes & Context

**Data-Agnostic Philosophy**:
This PRD intentionally avoids specifying exact entity types or field lists. The system discovers available entities at runtime and works generically with any tenant entity type. This makes the feature future-proof as new entities are added to the application.

**YoFi V1 Reference**:
The original YoFi V1 application (<https://github.com/jcoliz/yofi>) implemented import/export with hardcoded entity types. This V3 PRD modernizes with:

- **Data-agnostic design** - Works with any entity type
- **Single unified page** - One place for all operations
- **Flexible selection model** - Any combination of entities
- **Year-based filtering** - Easier date range selection
- **XLSX format** - Better than CSV for multi-entity
- **GUID Keys throughout** - No database IDs
- **Generic Key-based create/update** - Same pattern for all entities

**GDPR Compliance**:
This feature addresses two key GDPR requirements:

- **Right to Data Portability** (Article 20) - Complete data export in structured format
- **Right to Erasure** (Article 17) - Complete data deletion on user request

**Related Features**:

- **Bank Import** (separate PRD) - Handles OFX/QFX import with review workflow
- Entity type schemas are defined in their respective PRDs/design docs

---

## ✅ Handoff Checklist Review: PRD-TENANT-DATA-ADMIN.md (Updated)

Reviewed [`docs/wip/import-export/PRD-TENANT-DATA-ADMIN.md`](docs/wip/import-export/PRD-TENANT-DATA-ADMIN.md:1) against the handoff checklist from [`docs/wip/PRD-TEMPLATE.md`](docs/wip/PRD-TEMPLATE.md:94).

---

### ✅ ALL CHECKLIST ITEMS PASS

#### ✅ All user stories have clear acceptance criteria

**All 5 stories have comprehensive, testable acceptance criteria:**

- Story 1 (Export): 15 detailed criteria covering UI, file format, logging
- Story 2 (Import): 17 criteria including validation, preview, error handling
- Story 3 (Delete): 8 criteria with strong confirmation and logging requirements
- Story 4 (Sample Data): 7 criteria defining non-destructive import behavior
- Story 5 (Error Handling): 7 criteria for graceful error feedback

#### ✅ Open questions resolved or documented as design decisions

**9 questions total:**

- **5 resolved** with clear YES/NO decisions and rationale
- **4 deferred** appropriately as implementation details or future considerations
- All resolved questions include justification

#### ✅ Technical approach indicates affected layers

**Section added (lines 239-259):**

- All 5 layers explicitly identified with checkboxes
- Key components listed (controller, feature, service, frontend page)
- XLSX library recommendations provided
- Entity discovery mechanism documented
- Sample data storage location specified

#### ✅ Existing code patterns and files referenced

**Comprehensive references:**

- YoFi V1 GitHub link with comparison of V3 improvements
- Related PRD links (Bank Import, entity schemas)
- GDPR article citations (Articles 17 and 20)
- Multi-tenancy interface requirements (`ITenantModel`)
- Key implementation patterns documented in Key Concepts section

---

### Data-Agnostic Design Philosophy - Implementation Clarification

**PRD Intent**: The PRD is intentionally data-agnostic, avoiding hardcoded entity lists to make the document future-proof.

**Implementation Flexibility**: The implementation is **NOT required** to use runtime entity discovery. Using a concrete list of known entity types (Transactions, Splits, Payees, Categories, BudgetTransactions, etc.) is perfectly reasonable and acceptable.

**Rationale for Implementation Choice**:

- **Simpler implementation** - Explicit entity handling is more straightforward
- **Better type safety** - Compile-time checking of entity types
- **Easier testing** - Known entity set is easier to test comprehensively
- **Performance** - No reflection overhead for discovery
- **Clear dependencies** - Import ordering explicit and visible
- **Future extensibility** - When new entities are added, explicitly add them to the import/export feature (which requires review anyway)

**Key Point**: The PRD's data-agnostic language ensures the **requirements** don't need updating when entities change, but the **implementation** can use concrete types. This is the right balance between specification flexibility and implementation pragmatism.

---

### Overall Assessment

**✅ READY FOR HANDOFF** - The PRD successfully meets all 4 handoff criteria:

1. ✅ **Clear acceptance criteria** - 5 comprehensive user stories with 54 total testable criteria
2. ✅ **Resolved open questions** - All critical questions answered with clear decisions
3. ✅ **Technical approach documented** - All layers, components, and libraries specified
4. ✅ **Code patterns referenced** - V1 implementation, related PRDs, and interface requirements noted

**The PRD provides excellent balance**:

- **Requirements are entity-agnostic** (no hardcoded entity names in acceptance criteria)
- **Implementation is flexible** (can use concrete types without violating requirements)
- **Documentation is clear** (Technical Approach section guides implementation choices)

**Ready for AI-assisted implementation** with clear requirements, comprehensive user stories, and appropriate technical guidance.

---

## Story 2364 Addendum (seed-data)

### 1. Which clock defines the seeded date range?

Story 2223 calculates defaults from the browser’s local calendar date, but seeding runs without a browser. Should the backend use:

- UTC date from `TimeProvider` (recommended),
- server/local system date, or
- an optional configured date/timezone?

This matters near midnight and for deterministic tests. The intended range should be captured explicitly in the story: first day 12 months prior through last day 3 months prior, relative to the selected clock.

> A: Yes, UTC date from `TimeProvider` is good.

### 2. Is “first scenario” a stable contract?

The catalog currently exposes scenarios in embedded-resource load order, and each scenario has only its current revision (`SampleScenarioLoader.cs`).

Should seeding:

- use the first catalog item, with “first” explicitly guaranteed by ordering;
- use a named default scenario such as `personal-finance` (recommended); or
- use a catalog-level `Default = true` indicator?

> A: Let's use first alphabetically

Also, “latest available revision” does not currently mean selecting among multiple revisions—the catalog exposes one bundled revision. The criterion can be simplified to “use the revision currently exposed by the catalog.”

> A: OK, sounds good

### 3. Should existing rules block seeding?

The story says `AlreadyExists` when the tenant has one or more **transactions**. A tenant may have matching rules but no transactions.

Is transaction count intentionally the sole idempotency gate, or should any existing sample-related data cause `AlreadyExists`?

My recommendation is to retain transaction count as the gate, consistent with the implemented sample-data workflow, and test the rules-only case explicitly.

> A: Use transactions for simplicity. The problem case here is vanishingly small.

### 4. What happens to other configured seed items after failure?

The story says the seed item fails when the tenant is absent, but should that:

- fail only this item and continue processing other seed items, or
- fail/abort the complete startup seeding group?

I recommend per-item failure through `group.RunAsync`, matching the existing tenant and role seeders (`TenantSeedStage.cs`), while leaving startup behavior to NuxtIdentity’s existing policy.

> A: Follow the current form of the seeder. It's entire design is that one item is processed at a time, and failures in one cannot affect others

### 5. Confirm the tenant-selection approach

`SampleDataFeature.LoadAsync` currently requires `ITenantProvider.CurrentTenant` and `DataImportService` is also current-tenant scoped (`SampleDataFeature.cs`). There is no default tenant during identity seeding.

The technical design will need to choose either:

- a trusted seed-stage adapter in Controllers that sets `TenantContext` from the configured key, or
- an explicitly tenant-targeted Application method that still preserves tenant isolation.

That is primarily a design decision, but the PRD should explicitly state that this is a trusted startup-only path and does not bypass normal authorization.

> A: Yes, this is the big problem. OK to state the obvious that this is a trusted startup-only path.

## Minor clarifications

- Replace “`AlreadyExists` state is set” with “returns `SeedResult.AlreadyExists(...)` and writes no data.”

> OK

- Define whether duplicate `SampleData` entries for the same tenant are independently processed and both become `AlreadyExists`/`Success`.

> The first would become success, the second now already exists

- Include tests for:
  - tenant absent → failure;
  - empty tenant → success;
  - populated tenant → `AlreadyExists`;
  - rerun → `AlreadyExists`;
  - fixed clock producing deterministic dates;
  - multiple configured tenants isolated correctly.

> This is a technical design concern

With the recommended answers—UTC `TimeProvider`, explicit stable default scenario, transaction-count-only idempotency, and per-item seed failure—the section is ready for technical design.
