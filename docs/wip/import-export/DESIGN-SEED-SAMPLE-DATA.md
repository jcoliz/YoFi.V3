---
status: Approved
target_release: V3.0
prd_document: PRD-TENANT-DATA-ADMIN.md
parent: Feature 2206
ado: Story 2364
---

# Technical Design Document: Seed Sample Data into Seeded Tenant

## Scope

This design covers **Story 2364: Developer - Seed Sample Data into Seeded Tenant
(seed-data)** in [PRD-TENANT-DATA-ADMIN.md](PRD-TENANT-DATA-ADMIN.md).

It covers:

- Binding configured `IdentitySeeder.Deployment.SampleData` entries.
- Resolving the target tenant and reporting a missing tenant as a failed seed item.
- Selecting the default scenario and current revision.
- Calculating the default historical date range from `TimeProvider`.
- Applying the transaction-count idempotency rule.
- Persisting the complete selected sample dataset for the explicit target tenant.
- Processing multiple configured items independently and in configuration order.

This design does not change the interactive sample-data experience, scenario
definitions, generated records, OFX output, API endpoints, or frontend UI. Story
2223 remains covered by [Design: Workspace Sample Data](DESIGN-SAMPLE-DATA.md).

## Architectural Considerations

This feature extends the existing NuxtIdentity `ISeedStage` pattern used by
[`TenantSeedStage`](../../../src/Controllers/Tenancy/Seeding/TenantSeedStage.cs).
It introduces no third-party dependency and does not require an ADR.

The interactive sample-data path is scoped by `ITenantProvider.CurrentTenant`.
Identity seeding has no authenticated HTTP request and therefore no current
tenant. For each configured item, the Controllers seed stage creates a new DI
scope, resolves `TenantContext`, and sets it from the configured public tenant
key. It resolves the sample-data seed service only after that context is set.
The feature then uses the same `ITenantProvider`-scoped business and persistence
path as interactive sample loading.

This is a trusted startup-only path. It does not authorize an end user and does
not bypass authorization on interactive routes. Normal `SampleDataFeature`
operations continue to use the request's `ITenantProvider`.

The stage runs once per configured item in a separate dependency-injection
scope. That both limits the tenant context to one configured item and preserves
independence after a persistence failure: records tracked by a failed data
context are discarded before the next item is processed. Expected sample volume
remains bounded by the existing generator limit and the one-year validation
rule.

## Design Decisions

| Decision | Alternatives considered | Rationale |
| --- | --- | --- |
| Put seed-specific orchestration in `SampleDataFeature.SeedAsync` | Implement all behavior in the `ISeedStage`; introduce a separate seeding feature | Keeps Controllers thin while placing scenario, date, idempotency, and persistence decisions in the existing Application feature. |
| Expose that operation through `ISampleDataSeedService` | Inject the concrete feature into the stage | The narrow Application interface gives the Controllers unit tests a seam for result mapping and item orchestration without reconstructing or mocking unrelated sample-data behavior. |
| Establish a `TenantContext` per seed item | Give `SampleDataFeature` `ITenantRepository`; add an explicit-tenant persistence overload | Reuses the existing `ITenantProvider` boundary, avoids a second tenant-targeted persistence path, and keeps `ITenantRepository` behind `TenantContext` in Controllers. |
| Return a typed seed outcome DTO for Application outcomes | Include tenant lookup outcomes in Application | Distinguishes `Seeded` and `AlreadyExists` without coupling Application to `NuxtIdentity` or tenant configuration lookup. A missing tenant is handled and mapped by the seed stage. |
| Reuse the current-tenant `DataImportService.CreateAsync` path | Add an explicit-tenant overload; duplicate entity construction | Preserves one validation, mapping, cache invalidation, and atomic persistence implementation for interactive and startup use. |
| Sort scenario IDs with `StringComparer.Ordinal` | Use catalog order; sort display names | The stable machine-facing ID is the resolved PRD contract and is independent of resource load order, display wording, and localization. |
| Use the UTC date from `TimeProvider` | Server-local date; configured timezone | Matches the resolved PRD decision and makes clock boundaries deterministic with a fixed provider in tests. |
| Set seed stage order to `2` | Assume registration order; assign the same order as tenancy | Runs after `TenantSeedStage` order `0` and `TenantRoleSeedStage` order `1`, ensuring configured tenants are available. |
| Process each item in its own DI scope | Reuse the outer seeding scope | A failed item cannot leave a poisoned EF change tracker in use by a later item. |

## Entities

No entity changes are required. This feature reads existing `Tenant` and
`Transaction` records and writes through the existing sample-data model mapping.

## Data

No schema, `DbContext`, migration, index, constraint, or `IDataProvider` changes
are required.

The new persistence path uses the same `IDataProvider` operations as existing
sample loading: tenant-scoped transaction counting, `AddRange`, and one
`SaveChangesAsync` call for the complete transaction/rule/split graph.

## Data Integration Tests

No Data integration tests are required because this design introduces no
Data-layer or EF mapping changes. Persistence behavior is verified at the
Application integration boundary below.

## Application Features

### Sample-data seed outcome

Add the following to `src/Application/Dto/SampleDataDto.cs`:

```csharp
public enum SampleDataSeedStatus
{
    Seeded,
    AlreadyExists
}

public sealed record SampleDataSeedResultDto(
    SampleDataSeedStatus Status,
    SampleDataLoadResultDto? LoadResult = null);
```

`SampleDataSeedResultDto` reports the outcome of one startup seed operation.
`LoadResult` is populated only for `Seeded`; it is `null` for
`AlreadyExists`.

### SampleDataFeature

Update
[`SampleDataFeature`](../../../src/Application/Features/SampleDataFeature.cs) to
implement the new `ISampleDataSeedService` without adding an
`ITenantRepository` dependency. Add
`src/Application/Services/ISampleDataSeedService.cs`:

```csharp
public interface ISampleDataSeedService
{
    Task<SampleDataSeedResultDto> SeedAsync(
        CancellationToken cancellationToken = default);
}
```

Make `SampleDataFeature` implement that interface. Register the interface in
[`src/Application/ServiceCollectionExtensions.cs`](../../../src/Application/ServiceCollectionExtensions.cs)
as a scoped alias to `SampleDataFeature`. It has the following public method:

```csharp
Task<SampleDataSeedResultDto> SeedAsync(
    CancellationToken cancellationToken = default)
```

The method seeds `ITenantProvider.CurrentTenant` from bundled sample data. It
must perform these steps in order:

1. Observe cancellation.
2. Read the current tenant from `ITenantProvider` and count `Transaction` rows
   whose `TenantId` equals that tenant's ID.
3. Return `AlreadyExists` without generating or writing records when the count
   is greater than zero. Matching rules alone do not affect this decision.
4. Select the scenario whose `Id` is first under `StringComparer.Ordinal`.
5. Use that scenario's current `Revision`.
6. Derive today's UTC `DateOnly` from `timeProvider.GetUtcNow().UtcDateTime`.
7. Calculate the inclusive range:
   - Start: first day of the month 12 months before the current UTC month.
   - End: last day of the month 3 months before the current UTC month.
8. Build a `SampleDataRequest` and reuse the existing generation and validation
    path.
9. Persist through the existing `DataImportService.CreateAsync(dataset, token)`
   overload, which derives the same current tenant through `ITenantProvider`.
10. Return `Seeded` with the committed `SampleDataLoadResultDto`.

The method throws:

- `ValidationException` when the selected scenario or generated dataset is
  invalid.
- `OperationCanceledException` when cancellation is observed.
- Persistence exceptions from the data provider; it does not convert a failed
  commit into a seeded result.

The method relies on a set `ITenantProvider` but does not resolve or choose a
tenant. Existing `PreviewAsync`, `LoadAsync`, and `DownloadOfx` behavior is
unchanged.

`ISampleDataSeedService` is an interface-segregated host boundary. It exposes only
the startup operation and accepts no tenant input. The seed stage is responsible
for establishing the trusted tenant context. Application code therefore has no
tenant lookup, enumeration, creation, modification, or deletion capability;
interactive controllers continue to use `SampleDataFeature`.

The interface exists primarily as the unit-test seam for the Controllers seed
stage. At runtime, `SampleDataFeature` provides the implementation, but the
stage can be tested with a narrow mock instead of constructing
`SampleDataFeature` and its generation, validation, tenant-provider, data-access,
cache, and clock dependencies. This keeps Controllers unit tests focused on
configuration-item processing, result mapping, context establishment, and
scope isolation. The real seeding behavior remains covered by
`SampleDataFeature` unit and Application integration tests.

### DataImportService

Use the existing method on
[`DataImportService`](../../../src/Application/Services/DataImportService.cs):

```csharp
Task<SampleDataCounts> CreateAsync(
    SampleDataSet dataset,
    CancellationToken cancellationToken = default)
```

for both interactive and startup seeding. It remains scoped through
`ITenantProvider.CurrentTenant.Id`; no explicit-tenant overload is added.

The Application methods do not log. Seed outcomes and exceptions are reported
by the host seeding infrastructure.

### Unit Tests

Extend
[`SampleDataFeatureTests`](../../../tests/Unit/Tests/TenantDataAdmin/SampleDataFeatureTests.cs):

| Test | Summary XMLdoc |
| --- | --- |
| `Seed_SelectsAlphabeticallyFirstScenarioIdAndCurrentRevision` | Verifies seed selection uses ordinal scenario ID order rather than catalog/resource order or display name. |
| `Seed_UsesTimeProviderUtcDateForHistoricalRange` | Verifies a fixed UTC clock produces the Story 2223 historical start and end dates. |
| `Seed_TenantWithAnyTransaction_ReturnsAlreadyExistsWithoutGenerationOrWrites` | Verifies transactions for the target tenant block the seed regardless of their dates. |
| `Seed_RulesOnlyTenant_UsesCurrentTenantContext` | Verifies matching rules alone do not block seeding and every staged record receives `ITenantProvider.CurrentTenant.Id`. |
| `Seed_SecondInvocation_ReturnsAlreadyExists` | Verifies the first success is enough for a later identical invocation to become idempotent. |
| `Seed_FailedPersistence_PropagatesAndDoesNotReportSuccess` | Verifies persistence errors do not become a success-shaped seed result or invalidate the rule cache. |

Cancellation and invalid generated data continue to be covered by the existing
sample-data loading tests. Staged-record assertions must prove that the
established current tenant, rather than another tenant in the provider data, is
used.

## Application Integration Tests

Extend
[`tests/Integration.Application/Tests/TenantDataAdmin/SampleDataFeatureTests.cs`](../../../tests/Integration.Application/Tests/TenantDataAdmin/SampleDataFeatureTests.cs).
Use the real PostgreSQL-backed `IDataProvider`. The tenant lookup is outside
the Application feature and therefore is covered by the Controllers unit-test
boundary rather than duplicated here.

### Seeded dataset contract

- **Test:** `Seed_EmptyTenant_PersistsCompleteDatasetOnlyForResolvedTenant`
- **Summary XMLdoc:** Verifies startup seeding commits the complete selected
  transaction, split, and matching-rule graph for only the established current
  tenant.
- **Operations:** tenant-scoped `IDataProvider.CountAsync`, `IDataProvider.AddRange`, and
  `IDataProvider.SaveChangesAsync`.
- **Provider behavior:** Proves EF mapping and one transaction commit the full
  graph with fresh Keys, internal splits, audit values, and correct tenant IDs.
  LINQ-to-Objects unit tests cannot prove this persistence contract.

### Idempotency and cross-tenant isolation contract

- **Test:** `Seed_PopulatedAndRulesOnlyTenants_ApplyTransactionCountRuleIndependently`
- **Summary XMLdoc:** Verifies one existing transaction blocks only its tenant
  while a rules-only second tenant still receives a complete seed.
- **Operations:** Current-tenant transaction counting and current-tenant
  insertion.
- **Provider behavior:** Proves the count and all inserted rows translate to
  correctly isolated PostgreSQL queries and that a rule in the target tenant
  does not make the seed idempotent.

### Repeat invocation contract

- **Test:** `Seed_SameTenantTwice_CreatesOneDatasetThenReturnsAlreadyExists`
- **Summary XMLdoc:** Verifies duplicate seed items create one committed copy and
  the second invocation performs no additional writes.
- **Operations:** First committed graph followed by a second tenant-scoped count.
- **Provider behavior:** Proves committed data is visible to the next operation
  and that duplicate startup items remain database-state idempotent.

### Rollback contract

- **Test:** `Seed_PersistenceFailure_RollsBackCompleteDatasetAndLeavesOtherTenantUnchanged`
- **Summary XMLdoc:** Verifies an injected provider failure rolls back all seed
  records, including splits, without affecting another tenant.
- **Operations:** `AddRange` and failing `SaveChangesAsync` for the complete
  graph.
- **Provider behavior:** Only a real provider transaction can prove rollback
  across the related entity types.

The existing interactive-load integration tests continue to cover cache
invalidation and real matching behavior; duplicate tests for the same
persistence contract are not added.

## Controllers

No HTTP endpoint is added or changed. Consequently, there is no request or
response compatibility change and no generated API client update.

### SampleDataSeedStage

Add
`src/Controllers/Seeding/SampleDataSeedStage.cs`, outside
`src/Controllers/Tenancy/`, with the following seed-stage summary:

> Binds YoFi sample-data seed items, resolves them through the Application
> sample-data feature, and maps outcomes to NuxtIdentity seed results.

Construct the stage with `IServiceScopeFactory`. Do not inject
`TenantContext` or `ISampleDataSeedService` into the stage instance; dependencies
are resolved from the fresh item scope.

Implement `ISeedStage` with:

```csharp
string ISeedStage.Name => "SampleData";
int ISeedStage.Order => 2;
```

Add a configuration-bound `SampleDataSeedOptions` class:

```csharp
public sealed class SampleDataSeedOptions
{
    public Guid Key { get; init; }
}
```

For every item returned by
`group.Items<SampleDataSeedOptions>("SampleData")`, call `group.RunAsync` once.
Use the tenant key as the item description. Each callback must:

1. Return `SeedResult.Failure(...)` when `Key` is `Guid.Empty`.
2. Create a new asynchronous DI scope.
3. Resolve `TenantContext` from that scope.
4. Call `SetCurrentTenantAsync(Key)`. Catch only
   `TenantNotFoundException` and return
   `SeedResult.Failure("Tenant not found.")`.
5. Only after the context is set, resolve `ISampleDataSeedService`.
6. Call `SeedAsync(cancellationToken)`.
7. Map Application outcomes as follows:

| Application status | Seed result |
| --- | --- |
| `Seeded` | `SeedResult.Success()` |
| `AlreadyExists` | `SeedResult.AlreadyExists("Tenant already has transactions.")` |

Exceptions propagate to `group.RunAsync` so the seed item is recorded as
failed. After the callback, the item scope is disposed, and the next configured
item is processed independently.

Update the `TenantContext` XML documentation so it is explicitly valid for an
authenticated HTTP request scope or a trusted seed-item scope. Startup seeding
must use its public `SetCurrentTenantAsync` method and the same
`ITenantProvider` alias; it must not assign `TenantContext.CurrentTenant`
through an ad hoc setter.

Register the stage in
[`src/Controllers/Extensions/ServiceCollectionExtensions.cs`](../../../src/Controllers/Extensions/ServiceCollectionExtensions.cs):

```csharp
services.AddSeedStage<SampleDataSeedStage>();
```

No exception-to-HTTP-status mapping or controller logging event is added.
NuxtIdentity owns startup seed outcome reporting.

### Backend configuration template

Update [`src/BackEnd/config-template.toml`](../../../src/BackEnd/config-template.toml)
immediately after the tenant and tenant-role examples with:

```toml
#
# Seed sample data into a configured tenant
#

[[IdentitySeeder.Deployment.SampleData]]
Key = "00000000-0000-0000-0000-000000000000"
```

The key is a deployment placeholder and must match the tenant to seed after the
developer replaces it. Do not add scenario, revision, or date options.

## Controller Unit Tests

Add a ProjectReference from
[`tests/Unit/YoFi.V3.Tests.Unit.csproj`](../../../tests/Unit/YoFi.V3.Tests.Unit.csproj)
to `src/Controllers/YoFi.V3.Controllers.csproj`. This is intentionally the first
Controllers code included in the Unit test project; referencing the project
does not cause all Controllers classes to enter the coverage report.

Add `tests/Unit/Controllers/Seeding/SampleDataSeedStageTests.cs`. Use Moq for
`ITenantRepository`, `ISampleDataSeedService`, and a narrow fake or mock for
`ISeedGroupContext` and `IServiceScopeFactory`. The fake group must execute the
operation delegate passed to `RunAsync` and capture its `SeedResult`; it must
not replace NuxtIdentity's behavior in an integration test.

| Test | Summary XMLdoc |
| --- | --- |
| `Metadata_UsesSampleDataNameAndTenantSeedOrder` | Verifies the stable stage name and order `2`, which runs after tenant creation and role seeding. |
| `EmptyTenantKey_ReturnsFailureWithoutResolvingSeedService` | Verifies invalid placeholder configuration fails the item without creating a scope or calling Application. |
| `UnknownTenantKey_ReturnsFailureWithoutCallingSeedService` | Verifies `TenantContext` lookup failure maps to a failed result before Application is resolved. |
| `SeededResult_ReturnsSeedSuccess` | Verifies a successful seed maps to `SeedResult.Success` with the context established before Application resolves. |
| `AlreadyExistsResult_ReturnsSeedAlreadyExists` | Verifies the transaction-count branch maps to `AlreadyExists` without a success-shaped result. |
| `ConfiguredItems_CreateAndDisposeScopePerItem` | Verifies each bound key receives an independent context scope, that each context is set before service resolution, and that the prior context cannot leak. |
| `SeedServiceFailure_IsReportedThroughRunAsync` | Verifies exceptions remain inside the `RunAsync` callback so NuxtIdentity isolates and records the item failure. |
| `Registration_ContainsSampleDataSeedStage` | Verifies Controller service registration includes the new stage once. |

No Controller integration tests are added. The stage has no HTTP route, status
code, serialization, or authorization contract, so `WebApplicationFactory`
would duplicate startup and database behavior rather than isolate the adapter.
Configuration section enumeration through `ISeedGroupContext.Items<T>()` is
NuxtIdentity-owned behavior; this design tests that the stage binds the documented
`SampleData` item type and correctly processes each item supplied by that
contract.

### Unit-test coverage configuration

Update
[`tests/coverlet.runsettings`](../../../tests/coverlet.runsettings) to include
only the new Controllers seed surface in addition to the existing Application
and Entities coverage. Extend the `Include` filter with:

```text
[YoFi.V3.Controllers]YoFi.V3.Controllers.Seeding.SampleDataSeed*
```

This includes `SampleDataSeedStage` and `SampleDataSeedOptions` without
including other Controllers classes. Do not add the whole `YoFi.V3.Controllers`
assembly. Coverage thresholds and exclusions for Application and Entities remain
unchanged.

## Front End

No frontend changes are required. Configuration-driven startup seeding has no
user interface and does not change API DTOs or generated clients.

### Test IDs

No test IDs are added.

## Component Tests

No frontend component tests are required.

## Functional Tests

No functional tests are added. This is a developer startup-configuration
workflow with no browser behavior; Unit, Application integration, and seed-host
integration tests provide the required coverage without adding Gherkin or
Playwright infrastructure.

## Open Questions

None.

## Completion Checklist

- [ ] Every Story 2364 PRD acceptance criterion is traceable to the Application,
  Controllers, or test sections.
- [ ] Every section is present; untouched layers state why.
- [ ] No endpoint changes are required, so no route contract or generated client
  is added.
- [ ] No new exception requires an HTTP status mapping.
- [ ] No Data-layer schema or provider capability changes are introduced.
- [ ] Backward compatibility is preserved for existing interactive sample-data
  calls.
- [ ] No frontend locators or Gherkin scenarios are introduced.
- [ ] Controllers seed mapping is unit tested, and coverage includes only the
  new sample-data seed surface rather than the whole Controllers assembly.
- [ ] Scenario selection, date defaults, result mapping, and duplicate-item
  behavior are specified precisely.
- [ ] No `TBD`, placeholder, or deferred implementation decision remains.
- [ ] Open Questions is empty.
- [ ] All relative links resolve to existing source or design files.
