using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Features;
using YoFi.V3.Entities.Exceptions;
using YoFi.V3.Entities.Models;
using YoFi.V3.Entities.Tenancy.Models;
using YoFi.V3.Entities.Tenancy.Providers;
using YoFi.V3.Tests.Integration.Application.TestHelpers;

namespace YoFi.V3.Tests.Integration.Application;

public class TransactionFilterFeatureTests : FeatureTestBase
{
    private TransactionsFeature _feature = null!;
    private Tenant _tenant = null!;

    [SetUp]
    public new async Task SetUp()
    {
        await base.SetUp();

        _tenant = new Tenant { Name = "Filter Tenant", Description = "Advanced transaction filter tests" };
        _context.Tenants.Add(_tenant);
        await _context.SaveChangesAsync();
        _feature = new TransactionsFeature(new FilterTestTenantProvider { CurrentTenant = _tenant }, _dataProvider);
    }

    [Test]
    public async Task GetTransactionsAsync_AdvancedTextFiltersMatchFieldsIndependentlyAndComposeWithSearch()
    {
        AddTransaction("Star Market", 12m, memo: "Trip expense", splits:
        [
            new Split { Amount = 4m, Category = "Food", Order = 0 },
            new Split { Amount = 4m, Category = "Other", Memo = "Refund details", Order = 1 }
        ]);
        AddTransaction("Star Market", 12m, memo: null,
        [
            new Split { Amount = 12m, Category = "Food", Memo = "Refund on later split", Order = 0 }
        ]);
        AddTransaction("Other Market", 12m, memo: "Trip expense",
        [
            new Split { Amount = 12m, Category = "Food", Order = 0 }
        ]);
        AddTransaction("Star Market", 12m, memo: "No match",
        [
            new Split { Amount = 12m, Category = "Food", Order = 0 }
        ]);
        await _context.SaveChangesAsync();

        var payeeResult = await GetFiltered(payee: " STAR ");
        var categoryResult = await GetFiltered(category: " food ");
        var memoResult = await GetFiltered(memo: " refund ");
        var transactionMemoResult = await GetFiltered(memo: "trip");
        var combinedResult = await GetFiltered(
            payee: "Star", category: " food ", memo: "refund",
            search: "Trip");

        Assert.That(payeeResult.Metadata.TotalCount, Is.EqualTo(3));
        Assert.That(categoryResult.Metadata.TotalCount, Is.EqualTo(4));
        Assert.That(memoResult.Metadata.TotalCount, Is.EqualTo(2));
        Assert.That(transactionMemoResult.Metadata.TotalCount, Is.EqualTo(2));
        Assert.That(combinedResult.Metadata.TotalCount, Is.EqualTo(1));
        Assert.That(combinedResult.Items.Single().Payee, Is.EqualTo("Star Market"));
    }



    [Test]
    public async Task GetTransactionsAsync_HierarchicalCategoryMatchesExactPathAndDescendantsAtSegmentBoundary()
    {
        // Given: exact, descendant, similar-name, and embedded category paths
        AddTransaction("Exact", 10m, splits:
        [
            new Split { Amount = 10m, Category = "Some:Thing", Order = 0 }
        ]);
        AddTransaction("Descendant", 20m, splits:
        [
            new Split { Amount = 20m, Category = "some:thing:Else", Order = 0 }
        ]);
        AddTransaction("Similar name", 30m, splits:
        [
            new Split { Amount = 30m, Category = "Some:Things", Order = 0 }
        ]);
        AddTransaction("Embedded", 40m, splits:
        [
            new Split { Amount = 40m, Category = "Many:Some:Things", Order = 0 }
        ]);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // When: filtering with a hierarchical category prefix
        var result = await GetFiltered(category: "^Some:Thing");

        // Then: exact and descendant paths match without substring false positives
        Assert.That(result.Metadata.TotalCount, Is.EqualTo(2));
        Assert.That(result.Items.Select(item => item.Payee),
            Is.EquivalentTo(new[] { "Exact", "Descendant" }));
    }

    [Test]
    public async Task GetTransactionsAsync_ExpensesFilterIncludesOnlyNonReservedRootsAndUncategorized()
    {
        // Given: expense, reserved-root, empty-category, and tenant-scoped transactions
        AddTransaction("Home", 10m, splits:
        [
            new Split { Amount = 10m, Category = "Home:Utilities", Order = 0 }
        ]);
        AddTransaction("Uncategorized", 20m, splits:
        [
            new Split { Amount = 20m, Category = "", Order = 0 }
        ]);
        AddTransaction("IncomeTax", 30m, splits:
        [
            new Split { Amount = 30m, Category = "IncomeTax:Refund", Order = 0 }
        ]);
        AddTransaction("Income", 40m, splits:
        [
            new Split { Amount = 40m, Category = "Income:Salary", Order = 0 }
        ]);
        AddTransaction("Taxes", 50m, splits:
        [
            new Split { Amount = 50m, Category = "Taxes", Order = 0 }
        ]);
        AddTransaction("Savings", 60m, splits:
        [
            new Split { Amount = 60m, Category = "Savings:Emergency", Order = 0 }
        ]);
        AddTransaction("Transfer", 70m, splits:
        [
            new Split { Amount = 70m, Category = "Transfer:Internal", Order = 0 }
        ]);

        var otherTenant = new Tenant { Name = "Expenses Other Tenant", Description = "Other tenant" };
        _context.Tenants.Add(otherTenant);
        await _context.SaveChangesAsync();
        _context.Transactions.Add(new Transaction
        {
            Date = new DateOnly(2024, 6, 15),
            Payee = "Other tenant expense",
            Amount = 80m,
            TenantId = otherTenant.Id,
            Splits =
            [
                new Split { Amount = 80m, Category = "Home:Other", Order = 0 }
            ]
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // When: applying the reserved report Expenses moniker
        var result = await GetFiltered(category: "Expenses");

        // Then: non-reserved roots and uncategorized splits match in the current tenant only
        Assert.That(result.Metadata.TotalCount, Is.EqualTo(3));
        Assert.That(result.Items.Select(item => item.Payee),
            Is.EquivalentTo(new[] { "Home", "Uncategorized", "IncomeTax" }));
    }

    [Test]
    public async Task GetTransactionsAsync_ReportDrilldownFiltersDateAndCategoryBeforePagination()
    {
        // Given: matching and nonmatching transactions on both inclusive date boundaries and outside the range
        AddTransaction("March exact", 10m, date: new DateOnly(2024, 3, 1), splits:
        [
            new Split { Amount = 10m, Category = "Home:Utilities", Order = 0 }
        ]);
        AddTransaction("March descendant", 20m, date: new DateOnly(2024, 3, 31), splits:
        [
            new Split { Amount = 20m, Category = "Home:Utilities:Electric", Order = 0 }
        ]);
        AddTransaction("April exact", 30m, date: new DateOnly(2024, 4, 1), splits:
        [
            new Split { Amount = 30m, Category = "Home:Utilities", Order = 0 }
        ]);
        AddTransaction("February exact", 40m, date: new DateOnly(2024, 2, 29), splits:
        [
            new Split { Amount = 40m, Category = "Home:Utilities", Order = 0 }
        ]);
        for (var index = 0; index < 52; index++)
        {
            AddTransaction($"March excluded {index:D2}", 1m, date: new DateOnly(2024, 3, 15), splits:
            [
                new Split { Amount = 1m, Category = "Home:Repairs", Order = 0 }
            ]);
        }
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // When: filtering inclusive March dates and a Home:Utilities hierarchy
        var result = await GetFiltered(
            pageNumber: 1,
            fromDate: new DateOnly(2024, 3, 1),
            toDate: new DateOnly(2024, 3, 31),
            category: "^Home:Utilities");

        // Then: count and items are scoped after provider translation and before pagination
        Assert.That(result.Metadata.TotalCount, Is.EqualTo(2));
        Assert.That(result.Items, Has.Count.EqualTo(2));
        Assert.That(result.Items.Select(item => item.Payee),
            Is.EquivalentTo(new[] { "March exact", "March descendant" }));
    }

    [Test]
    public async Task GetTransactionsAsync_AdvancedFilterCountsBeforePagingAndRemainsTenantScoped()
    {
        for (var index = 0; index < 52; index++)
        {
            AddTransaction($"Matching {index:D2}", 5m);
        }

        var otherTenant = new Tenant { Name = "Other Filter Tenant", Description = "Other tenant" };
        _context.Tenants.Add(otherTenant);
        await _context.SaveChangesAsync();
        _context.Transactions.Add(new Transaction
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow),
            Payee = "Matching outside tenant",
            Amount = 5m,
            TenantId = otherTenant.Id
        });
        await _context.SaveChangesAsync();

        var firstPage = await GetFiltered(payee: "Matching", pageNumber: 1);
        var secondPage = await GetFiltered(payee: "Matching", pageNumber: 2);

        Assert.That(firstPage.Metadata.TotalCount, Is.EqualTo(52));
        Assert.That(firstPage.Items, Has.Count.EqualTo(50));
        Assert.That(secondPage.Metadata.TotalCount, Is.EqualTo(52));
        Assert.That(secondPage.Items, Has.Count.EqualTo(2));
        Assert.That(
            firstPage.Items.Concat(secondPage.Items).Select(item => item.Key).Distinct().ToArray(),
            Has.Length.EqualTo(52));
    }

    private Task<YoFi.V3.Application.Dto.PaginatedResultDto<YoFi.V3.Application.Dto.TransactionResultDto>> GetFiltered(
        int? pageNumber = null,
        string? search = null,
        string? payee = null,
        string? category = null,
        string? memo = null,
        string? amount = null,
        bool uncategorizedOnly = false,
        DateOnly? fromDate = null,
        DateOnly? toDate = null)
        => _feature.GetTransactionsAsync(
            pageNumber,
            fromDate,
            toDate,
            search,
            payee,
            category,
            memo,
            amount,
            uncategorizedOnly);

    private Transaction AddTransaction(
        string payee,
        decimal amount,
        string? memo = null,
        IReadOnlyCollection<Split>? splits = null,
        DateOnly? date = null)
    {
        var transaction = new Transaction
        {
            Date = date ?? DateOnly.FromDateTime(DateTime.UtcNow),
            Payee = payee,
            Amount = amount,
            Memo = memo,
            TenantId = _tenant.Id
        };

        if (splits is not null)
        {
            foreach (var split in splits)
            {
                transaction.Splits.Add(split);
            }
        }

        _context.Transactions.Add(transaction);
        return transaction;
    }

    private sealed class FilterTestTenantProvider : ITenantProvider
    {
        public required Tenant CurrentTenant { get; init; }
    }
}
