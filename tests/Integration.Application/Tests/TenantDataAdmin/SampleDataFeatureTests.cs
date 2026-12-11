using System.Collections.Immutable;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Features;
using YoFi.V3.Application.Services;
using YoFi.V3.Entities.Models;
using YoFi.V3.Entities.Tenancy.Models;
using YoFi.V3.Entities.Tenancy.Providers;
using YoFi.V3.Tests.Integration.Application.TestHelpers;

namespace YoFi.V3.Tests.Integration.Application;

public class SampleDataFeatureTests : FeatureTestBase
{
    private MemoryCache _cache = null!;
    private Tenant _tenant = null!;
    private Tenant _other = null!;
    private SampleDataFeature _feature = null!;
    private DataImportService _importer = null!;
    private TestTenantProvider _tenantProvider = null!;
    private TestTimeProvider _timeProvider = null!;
    private SampleDataRequest Request => new(
        "personal-finance",
        _feature.GetScenarios().Single(s => s.Id == "personal-finance").Revision,
        new(2024, 1, 1),
        new(2024, 1, 31));

    [SetUp]
    public new async Task SetUp()
    {
        await base.SetUp();
        _tenant = new Tenant { Name = "Samples", Description = "Target workspace" };
        _other = new Tenant { Name = "Other", Description = "Unchanged workspace" };
        _context.Tenants.AddRange(_tenant, _other);
        await _context.SaveChangesAsync();
        _tenantProvider = new TestTenantProvider { CurrentTenant = _tenant };
        _cache = new MemoryCache(new MemoryCacheOptions());
        var regex = new RegexValidationService();
        _timeProvider = new TestTimeProvider();
        _importer = new DataImportService(_tenantProvider, _dataProvider, _cache, regex, _timeProvider);
        _feature = new SampleDataFeature(new SampleScenarioLoader(), new SampleDataGenerator(), _importer, _tenantProvider, _dataProvider, regex, _timeProvider);
    }

    private sealed class TestTenantProvider : ITenantProvider
    {
        public required Tenant CurrentTenant { get; set; }
    }

    [TearDown]
    public void DisposeCache() => _cache.Dispose();

    [Test]
    public async Task Load_PersistsEveryPaycheckAllocationWithExactAmountsAndOrder()
    {
        var scenario = new SampleScenarioLoader().Scenarios.Single(s => s.Id == Request.ScenarioId);
        var generated = new SampleDataGenerator().Generate(scenario, Request.StartDate!.Value, Request.EndDate!.Value);
        await _feature.LoadAsync(Request);
        _context.ChangeTracker.Clear();
        var paychecks = await _context.Transactions.Include(t => t.Splits)
            .Where(t => t.TenantId == _tenant.Id && t.Payee == "Megacorp Inc").ToListAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(paychecks, Has.Count.EqualTo(2));
            foreach (var paycheck in paychecks)
            {
                var expected = generated.TransactionSplits[paycheck.ExternalId!];
                var actual = paycheck.Splits.OrderBy(s => s.Order).ToArray();
                Assert.That(actual.Select(s => s.Category), Is.EqualTo(expected.Select(s => s.Category)));
                Assert.That(actual.Select(s => s.Amount), Is.EqualTo(expected.Select(s => s.Amount)));
                Assert.That(actual.Select(s => s.Order), Is.EqualTo(Enumerable.Range(0, 12)));
                Assert.That(actual.Select(s => s.Key), Is.Unique.And.All.Not.EqualTo(Guid.Empty));
                Assert.That(actual.Sum(s => s.Amount), Is.EqualTo(paycheck.Amount));
                Assert.That(actual[0].Amount, Is.EqualTo(5000m));
                Assert.That(actual[2].Amount, Is.EqualTo(-687m));
            }
        }
    }

    [Test]
    public async Task SplitPersistenceFailure_RollsBackTransactionsRulesAndSplits()
    {
        await _context.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION reject_sample_splits() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'Injected sample split failure';
            END;
            $$;
            CREATE TRIGGER reject_sample_splits BEFORE INSERT ON "Splits"
            FOR EACH ROW WHEN (NEW."Order" = 1)
            EXECUTE FUNCTION reject_sample_splits();
            """);
        await Assert.ThrowsAsync<DbUpdateException>(() => _feature.LoadAsync(Request));
        _context.ChangeTracker.Clear();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await _context.Transactions.CountAsync(), Is.Zero);
            Assert.That(await _context.Splits.CountAsync(), Is.Zero);
            Assert.That(await _context.PayeeMatchingRules.CountAsync(), Is.Zero);
        }
    }


    [Test]
    public async Task PersistenceFailure_RollsBackBothTypesAndSplits()
    {
        await _context.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION reject_sample_transactions() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'Injected sample persistence failure';
            END;
            $$;
            CREATE TRIGGER reject_sample_transactions BEFORE INSERT ON "Transactions"
            FOR EACH ROW EXECUTE FUNCTION reject_sample_transactions();
            """);

        await Assert.ThrowsAsync<DbUpdateException>(() => _feature.LoadAsync(Request));
        _context.ChangeTracker.Clear();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await _context.Transactions.CountAsync(), Is.Zero);
            Assert.That(await _context.Splits.CountAsync(), Is.Zero);
            Assert.That(await _context.PayeeMatchingRules.CountAsync(), Is.Zero);
            Assert.That(await _context.Tenants.CountAsync(), Is.EqualTo(2));
        }
    }

    [Test]
    public async Task ExistingRuleCache_IsInvalidatedAfterCommitAndSamplesMatchThroughRealRuleFeature()
    {
        var ruleFeature = new PayeeMatchingRuleFeature(_tenantProvider, _dataProvider, _cache, _timeProvider);
        Assert.That((await ruleFeature.GetRulesAsync()).Items, Is.Empty);
        await _feature.LoadAsync(Request);
        _timeProvider.UtcNow = _timeProvider.GetUtcNow().AddDays(1);
        var scenario = new SampleScenarioLoader().Scenarios[0];
        var payees = scenario.Patterns.SelectMany(p => p.Payees).Distinct().ToArray();
        var matches = await ruleFeature.MatchPayeesAsync(payees);
        Assert.That(matches, Has.Count.EqualTo(payees.Length));
        foreach (var pattern in scenario.Patterns)
        {
            foreach (var payee in pattern.Payees)
            {
                Assert.That(matches[payee], Is.EqualTo(pattern.Category));
            }
        }

        _context.ChangeTracker.Clear();
        var rules = await _context.PayeeMatchingRules.ToListAsync();
        Assert.That(rules.Select(rule => rule.CreatedAt), Is.All.EqualTo(_timeProvider.GetUtcNow().AddDays(-1)));
        var usedRules = rules.Where(rule => rule.MatchCount > 0).ToArray();
        Assert.That(usedRules, Is.Not.Empty);
        Assert.That(usedRules.Select(rule => rule.LastUsedAt), Is.All.EqualTo(_timeProvider.GetUtcNow()));
    }

    /// <summary>Verifies startup seeding commits the complete selected transaction, split, and matching-rule graph only for the established tenant.</summary>
    [Test]
    public async Task Seed_EmptyTenant_PersistsCompleteDatasetOnlyForResolvedTenant()
    {
        // Given: an empty target tenant and a separate tenant
        _context.ChangeTracker.Clear();

        // When: seeding the established target tenant
        var result = await _feature.SeedAsync();
        _context.ChangeTracker.Clear();

        // Then: the complete graph is committed only for the target tenant
        var transactions = await _context.Transactions.Include(transaction => transaction.Splits)
            .Where(transaction => transaction.TenantId == _tenant.Id).ToListAsync();
        var rules = await _context.PayeeMatchingRules
            .Where(rule => rule.TenantId == _tenant.Id).ToListAsync();
        var otherTransactions = await _context.Transactions
            .Where(transaction => transaction.TenantId == _other.Id).ToListAsync();
        var otherRules = await _context.PayeeMatchingRules
            .Where(rule => rule.TenantId == _other.Id).ToListAsync();
        var splits = transactions.SelectMany(transaction => transaction.Splits).ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(SampleDataSeedStatus.Seeded));
            Assert.That(result.LoadResult, Is.Not.Null);
            Assert.That(transactions, Has.Count.EqualTo(result.LoadResult!.Created.Transactions));
            Assert.That(rules, Has.Count.EqualTo(result.LoadResult!.Created.PayeeMatchingRules));
            Assert.That(transactions.Select(transaction => transaction.TenantId), Is.All.EqualTo(_tenant.Id));
            Assert.That(rules.Select(rule => rule.TenantId), Is.All.EqualTo(_tenant.Id));
            Assert.That(transactionsHaveUniqueKeys(transactions), Is.True);
            Assert.That(splits.Select(split => split.Key), Is.Unique.And.All.Not.EqualTo(Guid.Empty));
            Assert.That(splits.Any(split => split.Order > 0), Is.True);
            Assert.That(splits.All(split => !string.IsNullOrEmpty(split.Category)), Is.True);
            Assert.That(rules.Select(rule => rule.CreatedAt), Is.All.EqualTo(_timeProvider.GetUtcNow()));
            Assert.That(rules.Select(rule => rule.ModifiedAt), Is.All.EqualTo(_timeProvider.GetUtcNow()));
            Assert.That(rules.Select(rule => rule.MatchCount), Is.All.Zero);
            Assert.That(rules.Select(rule => rule.LastUsedAt), Is.All.Null);
            Assert.That(otherTransactions, Is.Empty);
            Assert.That(otherRules, Is.Empty);
        }
    }

    /// <summary>Verifies transaction-count idempotency blocks only a populated tenant while a rules-only tenant receives a complete seed.</summary>
    [Test]
    public async Task Seed_PopulatedAndRulesOnlyTenants_ApplyTransactionCountRuleIndependently()
    {
        // Given: a transaction in the target tenant and only a matching rule in the second tenant
        _context.Transactions.Add(new Transaction
        {
            TenantId = _tenant.Id,
            Date = new DateOnly(2024, 1, 1),
            Payee = "Existing",
            Amount = 10m
        });
        _context.PayeeMatchingRules.Add(new PayeeMatchingRule
        {
            TenantId = _other.Id,
            PayeePattern = "Existing Rule",
            PayeeIsRegex = false,
            Category = "Other",
            CreatedAt = _timeProvider.GetUtcNow(),
            ModifiedAt = _timeProvider.GetUtcNow()
        });
        await _context.SaveChangesAsync();

        // When: seeding the populated tenant
        var populated = await _feature.SeedAsync();
        _context.ChangeTracker.Clear();

        // Then: the populated tenant remains unseeded
        using (Assert.EnterMultipleScope())
        {
            Assert.That(populated.Status, Is.EqualTo(SampleDataSeedStatus.AlreadyExists));
            Assert.That(await _context.Transactions.CountAsync(transaction => transaction.TenantId == _tenant.Id),
                Is.EqualTo(1));
            Assert.That(await _context.Splits.CountAsync(split =>
                _context.Transactions.Where(transaction => transaction.TenantId == _tenant.Id)
                    .Select(transaction => transaction.Id).Contains(split.TransactionId)), Is.Zero);
            Assert.That(await _context.PayeeMatchingRules.CountAsync(rule => rule.TenantId == _tenant.Id),
                Is.Zero);
        }

        // When: switching to the rules-only tenant
        _tenantProvider.CurrentTenant = _other;
        var rulesOnly = await _feature.SeedAsync();
        _context.ChangeTracker.Clear();

        // Then: the rule does not block seeding and only the second tenant receives the graph
        var targetTransactions = await _context.Transactions
            .Where(transaction => transaction.TenantId == _tenant.Id).ToListAsync();
        var secondTransactions = await _context.Transactions.Include(transaction => transaction.Splits)
            .Where(transaction => transaction.TenantId == _other.Id).ToListAsync();
        var secondRules = await _context.PayeeMatchingRules
            .Where(rule => rule.TenantId == _other.Id).ToListAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rulesOnly.Status, Is.EqualTo(SampleDataSeedStatus.Seeded));
            Assert.That(targetTransactions, Has.Count.EqualTo(1));
            Assert.That(secondTransactions, Has.Count.EqualTo(rulesOnly.LoadResult!.Created.Transactions));
            Assert.That(secondRules, Has.Count.EqualTo(rulesOnly.LoadResult!.Created.PayeeMatchingRules + 1));
            Assert.That(secondTransactions.Select(transaction => transaction.TenantId),
                Is.All.EqualTo(_other.Id));
            Assert.That(secondRules.Where(rule => rule.PayeePattern != "Existing Rule")
                .Select(rule => rule.TenantId), Is.All.EqualTo(_other.Id));
            Assert.That(secondTransactions.SelectMany(transaction => transaction.Splits), Is.Not.Empty);
        }
    }

    /// <summary>Verifies repeated startup seed invocations create one committed copy and then return already-exists.</summary>
    [Test]
    public async Task Seed_SameTenantTwice_CreatesOneDatasetThenReturnsAlreadyExists()
    {
        // Given: an empty target tenant

        // When: seeding the tenant twice
        var first = await _feature.SeedAsync();
        _context.ChangeTracker.Clear();
        var firstCounts = new
        {
            Transactions = await _context.Transactions.CountAsync(transaction => transaction.TenantId == _tenant.Id),
            Rules = await _context.PayeeMatchingRules.CountAsync(rule => rule.TenantId == _tenant.Id),
            Splits = await _context.Splits.CountAsync(split =>
                _context.Transactions.Where(transaction => transaction.TenantId == _tenant.Id)
                    .Select(transaction => transaction.Id).Contains(split.TransactionId))
        };
        var second = await _feature.SeedAsync();
        _context.ChangeTracker.Clear();
        var secondCounts = new
        {
            Transactions = await _context.Transactions.CountAsync(transaction => transaction.TenantId == _tenant.Id),
            Rules = await _context.PayeeMatchingRules.CountAsync(rule => rule.TenantId == _tenant.Id),
            Splits = await _context.Splits.CountAsync(split =>
                _context.Transactions.Where(transaction => transaction.TenantId == _tenant.Id)
                    .Select(transaction => transaction.Id).Contains(split.TransactionId))
        };

        // Then: only the first invocation commits records
        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Status, Is.EqualTo(SampleDataSeedStatus.Seeded));
            Assert.That(second.Status, Is.EqualTo(SampleDataSeedStatus.AlreadyExists));
            Assert.That(second.LoadResult, Is.Null);
            Assert.That(secondCounts, Is.EqualTo(firstCounts));
            Assert.That(firstCounts.Transactions, Is.EqualTo(first.LoadResult!.Created.Transactions));
            Assert.That(firstCounts.Rules, Is.EqualTo(first.LoadResult.Created.PayeeMatchingRules));
        }
    }

    /// <summary>Verifies an injected persistence failure rolls back the complete seed graph without changing another tenant.</summary>
    [Test]
    public async Task Seed_PersistenceFailure_RollsBackCompleteDatasetAndLeavesOtherTenantUnchanged()
    {
        // Given: one unchanged transaction in the other tenant and an injected split failure
        var unchanged = new Transaction
        {
            TenantId = _other.Id,
            Date = new DateOnly(2024, 2, 1),
            Payee = "Unchanged",
            Amount = 25m
        };
        _context.Transactions.Add(unchanged);
        await _context.SaveChangesAsync();
        await _context.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION reject_seed_splits() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'Injected seed split failure';
            END;
            $$;
            CREATE TRIGGER reject_seed_splits BEFORE INSERT ON "Splits"
            FOR EACH ROW WHEN (NEW."Order" = 1)
            EXECUTE FUNCTION reject_seed_splits();
            """);

        // When: seeding the target tenant
        await Assert.ThrowsAsync<DbUpdateException>(() => _feature.SeedAsync());
        _context.ChangeTracker.Clear();

        // Then: the target graph rolls back and the other tenant is unchanged
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await _context.Transactions.CountAsync(transaction => transaction.TenantId == _tenant.Id),
                Is.Zero);
            Assert.That(await _context.Splits.CountAsync(), Is.EqualTo(0));
            Assert.That(await _context.PayeeMatchingRules.CountAsync(rule => rule.TenantId == _tenant.Id),
                Is.Zero);
            Assert.That(await _context.Transactions.CountAsync(transaction => transaction.TenantId == _other.Id),
                Is.EqualTo(1));
            Assert.That(await _context.Transactions
                .Where(transaction => transaction.TenantId == _other.Id)
                .Select(transaction => transaction.Payee).SingleAsync(), Is.EqualTo("Unchanged"));
        }
    }

    private static bool transactionsHaveUniqueKeys(IEnumerable<Transaction> transactions)
        => transactions.Select(transaction => transaction.Key).Distinct().Count()
            == transactions.Count() && transactions.All(transaction => transaction.Key != Guid.Empty);

}
