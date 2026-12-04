using YoFi.V3.Application.Features;
using YoFi.V3.Entities.Models;
using YoFi.V3.Entities.Tenancy.Models;
using YoFi.V3.Entities.Tenancy.Providers;
using YoFi.V3.Tests.Integration.Application.TestHelpers;

namespace YoFi.V3.Tests.Integration.Application;

public class ReportsFeatureTests : FeatureTestBase
{
    [Test]
    public async Task GetAvailableYearsAsync_QueriesDistinctTenantDateYearsIncludingCalendarBoundaries()
    {
        var currentTenant = await CreateTenantAsync("Report years tenant");
        var otherTenant = await CreateTenantAsync("Other years tenant");
        var feature = new ReportsFeature(
            new FixedTenantProvider(currentTenant),
            _dataProvider,
            new FixedTimeProvider());
        _context.Transactions.AddRange(
            CreateTransaction(currentTenant.Id, new DateOnly(2035, 1, 1), ("Income:Salary", 10m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2035, 12, 31), ("Home:Food", -5m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2038, 12, 31), ("", 0m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2042, 1, 1), ("Transfer:Internal", 20m)),
            CreateTransaction(otherTenant.Id, new DateOnly(2039, 6, 15), ("Home:OtherTenant", 100m)));
        await _context.SaveChangesAsync();

        var result = await feature.GetAvailableYearsAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Years, Is.EqualTo(new[] { 2042, 2040, 2038, 2035 }));
            Assert.That(result.DefaultYear, Is.EqualTo(2040));
        }
    }


    [Test]
    public async Task GetReportAsync_FiltersByTenantAndIncludesBothCalendarYearBoundariesAndAllSplits()
    {
        var currentTenant = await CreateTenantAsync("Report tenant");
        var otherTenant = await CreateTenantAsync("Other tenant");
        var feature = new ReportsFeature(
            new FixedTenantProvider(currentTenant),
            _dataProvider,
            TimeProvider.System);

        _context.Transactions.AddRange(
            CreateTransaction(currentTenant.Id, new DateOnly(2024, 1, 1),
                ("Home:Food", 10m), ("Home:Supplies", 5m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2024, 12, 31),
                ("Income:Salary", 20m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2023, 12, 31),
                ("Home:OutsideYear", 100m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2025, 1, 1),
                ("Home:OutsideYear", 100m)),
            CreateTransaction(otherTenant.Id, new DateOnly(2024, 6, 15),
                ("Home:OtherTenant", 1000m)));
        await _context.SaveChangesAsync();

        var result = await feature.GetReportAsync("all-detail", 2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(35m));
            Assert.That(result.Totals.MonthlyAmounts![0], Is.EqualTo(15m));
            Assert.That(result.Totals.MonthlyAmounts[11], Is.EqualTo(20m));
            Assert.That(result.Rows.Select(row => row.CategoryPath),
                Is.EqualTo(new[] { "Home", "Home:Supplies", "Home:Food", "Income", "Income:Salary" }));
            Assert.That(result.Rows.Single(row => row.CategoryPath == "Home").AnnualTotal, Is.EqualTo(15m));
        }
    }

    [Test]
    public async Task GetSummaryAsync_UsesOneTenantAndCalendarYearAndBuildsSignedSections()
    {
        // Given: all report families exist on both calendar boundaries, with outside-year and other-tenant data
        var currentTenant = await CreateTenantAsync("Report summary tenant");
        var otherTenant = await CreateTenantAsync("Other summary tenant");
        var feature = new ReportsFeature(
            new FixedTenantProvider(currentTenant),
            _dataProvider,
            TimeProvider.System);

        _context.Transactions.AddRange(
            CreateTransaction(currentTenant.Id, new DateOnly(2034, 1, 1),
                ("Income:Salary", 1000m),
                ("Taxes:Federal", -100m),
                ("Food:Groceries", -400m),
                ("Savings:Emergency", -200m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2034, 12, 31),
                ("Income:Bonus", 200m),
                ("Taxes:State", -50m),
                ("Home:Supplies", -300m),
                ("Savings:Retirement", -100m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2033, 12, 31),
                ("Income:OutsideYear", 10000m),
                ("Taxes:OutsideYear", -10000m),
                ("Home:OutsideYear", -10000m),
                ("Savings:OutsideYear", -10000m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2035, 1, 1),
                ("Income:OutsideYear", 10000m),
                ("Taxes:OutsideYear", -10000m),
                ("Home:OutsideYear", -10000m),
                ("Savings:OutsideYear", -10000m)),
            CreateTransaction(otherTenant.Id, new DateOnly(2034, 6, 15),
                ("Income:OtherTenant", 10000m),
                ("Taxes:OtherTenant", -10000m),
                ("Home:OtherTenant", -10000m),
                ("Savings:OtherTenant", -10000m)));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // When: the tenant's 2034 summary is requested
        var result = await feature.GetSummaryAsync(2034);

        // Then: only tenant-scoped 2034 splits build the signed summary sections
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Year, Is.EqualTo(2034));
            Assert.That(result.LeftSections.Select(section => section.Id),
                Is.EqualTo(new[] { "income", "taxes", "net-income" }));
            Assert.That(result.RightSections.Select(section => section.Id),
                Is.EqualTo(new[] { "expenses", "savings", "net-savings" }));
            Assert.That(result.LeftSections.Select(section => section.DetailReportId),
                Is.EqualTo(new[] { "income-detail", "taxes-detail", null }));
            Assert.That(result.RightSections.Select(section => section.DetailReportId),
                Is.EqualTo(new[] { "expenses-detail", "savings-detail", null }));
            Assert.That(result.LeftSections.Select(section => section.Report.Totals.AnnualTotal),
                Is.EqualTo(new[] { 1200m, -150m, 1050m }));
            Assert.That(result.RightSections.Select(section => section.Report.Totals.AnnualTotal),
                Is.EqualTo(new[] { -700m, -300m, 350m }));
        }
    }

    private async Task<Tenant> CreateTenantAsync(string name)
    {
        var tenant = new Tenant { Name = name, Description = name };
        _context.Tenants.Add(tenant);
        await _context.SaveChangesAsync();
        return tenant;
    }

    private static Transaction CreateTransaction(
        long tenantId,
        DateOnly date,
        params (string Category, decimal Amount)[] splits)
        => new()
        {
            TenantId = tenantId,
            Date = date,
            Payee = "Report test transaction",
            Amount = splits.Sum(split => split.Amount),
            Splits = splits.Select((split, index) => new Split
            {
                Amount = split.Amount,
                Category = split.Category,
                Order = index
            }).ToList()
        };

    private sealed class FixedTenantProvider(Tenant currentTenant) : ITenantProvider
    {
        public Tenant CurrentTenant { get; } = currentTenant;
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
            => new(2040, 7, 1, 0, 0, 0, TimeSpan.Zero);
    }
}
