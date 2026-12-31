using Microsoft.EntityFrameworkCore;
using YoFi.V3.Application.Features;
using YoFi.V3.Application.Dto;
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
            Assert.That(result.FirstTransactionYear, Is.EqualTo(2035));
            Assert.That(result.LastTransactionYear, Is.EqualTo(2042));
        }
    }

    [Test]
    public async Task GetReportAsync_MultiYearGroupsTenantScopedInclusiveRangeAndEveryYear()
    {
        // Given: two tenants and transactions on both range boundaries, one gap year, and one out-of-range transaction
        var currentTenant = await CreateTenantAsync("Multi-year range tenant");
        var otherTenant = await CreateTenantAsync("Other multi-year range tenant");
        var feature = new ReportsFeature(
            new FixedTenantProvider(currentTenant),
            _dataProvider,
            TimeProvider.System);

        _context.Transactions.AddRange(
            CreateTransaction(currentTenant.Id, new DateOnly(2034, 12, 31),
                ("Home:OutsideBefore", 1000m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2035, 1, 1),
                ("Home:Food", 10m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2038, 12, 31),
                ("Income:Salary", 20m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2039, 1, 1),
                ("Income:OutsideAfter", 1000m)),
            CreateTransaction(otherTenant.Id, new DateOnly(2036, 6, 15),
                ("Home:OtherTenant", 500m)));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // When: aggregating an inclusive range spanning a year with no transactions
        var result = await feature.GetReportAsync(
            "all-detail",
            displayDepth: 2,
            periodMode: ReportPeriodMode.MultiYear,
            startYear: 2035,
            endYear: 2038);

        // Then: PostgreSQL grouping returns aligned tenant-only columns and includes the zero gap year
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.PeriodMode, Is.EqualTo(ReportPeriodMode.MultiYear));
            Assert.That(result.StartYear, Is.EqualTo(2035));
            Assert.That(result.EndYear, Is.EqualTo(2038));
            Assert.That(result.Year, Is.EqualTo(2038));
            Assert.That(result.YearColumns, Is.EqualTo(new[] { 2035, 2036, 2037, 2038 }));
            Assert.That(result.HasMonthColumns, Is.False);
            Assert.That(result.Rows.Single(row => row.CategoryPath == "Home:Food").YearlyAmounts,
                Is.EqualTo(new[] { 10m, 0m, 0m, 0m }));
            Assert.That(result.Rows.Single(row => row.CategoryPath == "Income:Salary").YearlyAmounts,
                Is.EqualTo(new[] { 0m, 0m, 0m, 20m }));
            Assert.That(result.Totals.YearlyAmounts,
                Is.EqualTo(new[] { 10m, 0m, 0m, 20m }));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(30m));
            Assert.That(result.Totals.MonthlyAmounts, Is.Null);
        }
    }

    [Test]
    public async Task GetReportAsync_MultiYearUsesRangeTotalForHierarchyOrderingAndRollups()
    {
        // Given: parent and descendant amounts whose hierarchy and signed range totals share a real provider query
        var currentTenant = await CreateTenantAsync("Multi-year hierarchy tenant");
        var feature = new ReportsFeature(
            new FixedTenantProvider(currentTenant),
            _dataProvider,
            TimeProvider.System);

        _context.Transactions.AddRange(
            CreateTransaction(currentTenant.Id, new DateOnly(2035, 1, 15),
                ("Home", 10m),
                ("Home:Utilities:Power", 20m),
                ("Food:Dining", -100m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2036, 6, 15),
                ("Home:Utilities:Power", -5m),
                ("Food:Dining", -20m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2037, 12, 31),
                ("Home:Repairs", 15m),
                ("Food:Dining", 5m)));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // When: requesting depth one and the complete range
        var result = await feature.GetReportAsync(
            "all",
            displayDepth: 1,
            periodMode: ReportPeriodMode.MultiYear,
            startYear: 2035,
            endYear: 2037);

        // Then: hidden descendants roll into their parent and range totals never double count exact categories
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.YearColumns, Is.EqualTo(new[] { 2035, 2036, 2037 }));
            Assert.That(result.Rows.Select(row => row.CategoryPath),
                Is.EqualTo(new[] { "Food", "Home" }));
            Assert.That(result.Rows.Single(row => row.CategoryPath == "Home").YearlyAmounts,
                Is.EqualTo(new[] { 30m, -5m, 15m }));
            Assert.That(result.Rows.Single(row => row.CategoryPath == "Home").AnnualTotal,
                Is.EqualTo(40m));
            Assert.That(result.Rows.Single(row => row.CategoryPath == "Food").YearlyAmounts,
                Is.EqualTo(new[] { -100m, -20m, 5m }));
            Assert.That(result.Rows.Single(row => row.CategoryPath == "Food").AnnualTotal,
                Is.EqualTo(-115m));
            Assert.That(result.Totals.YearlyAmounts,
                Is.EqualTo(new[] { -70m, -25m, 20m }));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(-75m));
        }
    }

    [Test]
    public async Task GetAvailableYearsAsync_ReturnsTransactionBoundsSeparateFromCurrentYearDefault()
    {
        // Given: tenant and other-tenant transactions with gaps and future dates
        var currentTenant = await CreateTenantAsync("Year bounds tenant");
        var otherTenant = await CreateTenantAsync("Other year bounds tenant");
        var feature = new ReportsFeature(
            new FixedTenantProvider(currentTenant),
            _dataProvider,
            new FixedTimeProvider());

        _context.Transactions.AddRange(
            CreateTransaction(currentTenant.Id, new DateOnly(2032, 1, 1),
                ("Income:Salary", 10m)),
            CreateTransaction(currentTenant.Id, new DateOnly(2035, 12, 31),
                ("Income:Salary", 20m)),
            CreateTransaction(otherTenant.Id, new DateOnly(2028, 6, 15),
                ("Income:OtherTenant", 100m)));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // When: reading current-tenant year availability
        var result = await feature.GetAvailableYearsAsync();

        // Then: transaction bounds exclude gaps and synthetic current/other-tenant years
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Years, Is.EqualTo(new[] { 2040, 2035, 2032 }));
            Assert.That(result.DefaultYear, Is.EqualTo(2040));
            Assert.That(result.FirstTransactionYear, Is.EqualTo(2032));
            Assert.That(result.LastTransactionYear, Is.EqualTo(2035));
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

    [Test]
    public async Task CustomReportCrud_PersistsAndListsTenantScopedDefinitions()
    {
        // Given: two tenants
        var currentTenant = await CreateTenantAsync("Custom report owner");
        var otherTenant = await CreateTenantAsync("Other custom report tenant");
        var feature = new ReportsFeature(
            new FixedTenantProvider(currentTenant),
            _dataProvider,
            TimeProvider.System);
        var dto = new CustomReportDefinitionEditDto(
            "c-expenses-1",
            "Household",
            "Home",
            "Household",
            2,
            true,
            false,
            true);

        // When: one tenant creates and lists custom reports
        var created = await feature.CreateCustomReportAsync(dto);
        _context.ChangeTracker.Clear();
        var available = await feature.GetAvailableReportsAsync();

        // Then: only the owning tenant receives the custom definition
        var persisted = await _context.CustomReports
            .Where(report => report.TenantId == currentTenant.Id)
            .SingleAsync<CustomReport>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(created.Id, Is.EqualTo("c-expenses-1"));
            Assert.That(created.IsCustom, Is.True);
            Assert.That(persisted.TenantId, Is.EqualTo(currentTenant.Id));
            Assert.That(persisted.Name, Is.EqualTo("Household"));
            Assert.That(persisted.CategoryScope, Is.EqualTo("Home"));
            Assert.That(persisted.CategoryColumnHeader, Is.EqualTo("Household"));
            Assert.That(persisted.DefaultDepth, Is.EqualTo(2));
            Assert.That(persisted.HasMonthColumns, Is.True);
            Assert.That(persisted.IncludesUncategorized, Is.False);
            Assert.That(persisted.SortDescending, Is.True);
            Assert.That(available.Single(report => report.Id == "c-expenses-1").Key,
                Is.EqualTo(persisted.Key));
            Assert.That(await _context.CustomReports.CountAsync<CustomReport>(report =>
                report.TenantId == otherTenant.Id), Is.Zero);
        }
    }

    [Test]
    public async Task GetReportAsync_CustomScopeUsesExistingSplitAggregation()
    {
        // Given: transactions in two category roots and a custom Home report
        var tenant = await CreateTenantAsync("Custom scope report tenant");
        var feature = new ReportsFeature(
            new FixedTenantProvider(tenant),
            _dataProvider,
            TimeProvider.System);
        _context.CustomReports.Add(new CustomReport
        {
            TenantId = tenant.Id,
            ReportId = "c-home-1",
            Name = "Household",
            CategoryScope = "Home",
            CategoryColumnHeader = "Household",
            DefaultDepth = 2,
            HasMonthColumns = true,
            IncludesUncategorized = false,
            SortDescending = false,
            CreatedAt = DateTimeOffset.UtcNow,
            ModifiedAt = DateTimeOffset.UtcNow
        });
        _context.Transactions.AddRange(
            CreateTransaction(tenant.Id, new DateOnly(2024, 1, 15),
                ("Home:Utilities:Electric", -30m),
                ("Home:Repairs", -20m)),
            CreateTransaction(tenant.Id, new DateOnly(2024, 2, 15),
                ("Food:Dining", -100m)));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // When: the custom report is requested
        var result = await feature.GetReportAsync("c-home-1", 2024);

        // Then: PostgreSQL grouping includes only the Home category root
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.CategoryRoot, Is.EqualTo("Home"));
            Assert.That(result.CategoryHeader, Is.EqualTo("Household"));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(-50m));
            Assert.That(result.Rows.Select(row => row.CategoryPath).All(path =>
                path.StartsWith("Home", StringComparison.OrdinalIgnoreCase)), Is.True);
            Assert.That(result.Rows.Any(row =>
                row.CategoryPath.StartsWith("Food", StringComparison.OrdinalIgnoreCase)), Is.False);
            Assert.That(result.TransactionCategoryFilter, Is.EqualTo("^Home"));
        }
    }

    [Test]
    public async Task UpdateCustomReportAsync_ChangingReportIdLeavesOldIdUnavailable()
    {
        // Given: a saved custom report
        var tenant = await CreateTenantAsync("Renamed custom report tenant");
        var feature = new ReportsFeature(
            new FixedTenantProvider(tenant),
            _dataProvider,
            TimeProvider.System);
        var created = await feature.CreateCustomReportAsync(
            new CustomReportDefinitionEditDto(
                "c-home-1",
                "Old Household",
                "Home",
                "Home",
                1,
                false,
                false,
                false));
        var updated = await feature.UpdateCustomReportAsync(
            created.Key!.Value,
            new CustomReportDefinitionEditDto(
                "c-household-1",
                "New Household",
                "*",
                "Category",
                2,
                true,
                true,
                true));
        _context.ChangeTracker.Clear();

        // When: resolving both route IDs
        var newDefinition = await feature.GetAvailableReportsAsync();

        // Then: the new ID is available and the old ID is not
        await Assert.ThrowsAsync<YoFi.V3.Entities.Exceptions.CustomReportNotFoundException>(
            async () => await feature.GetReportAsync("c-home-1", 2024));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(updated.Id, Is.EqualTo("c-household-1"));
            Assert.That(newDefinition.Any(report => report.Id == "c-household-1"), Is.True);
            Assert.That(newDefinition.Any(report => report.Id == "c-home-1"), Is.False);
        }
    }

    [Test]
    public async Task PreviewReportAsync_DoesNotPersistDefinition()
    {
        // Given: a tenant and an unsaved custom report
        var tenant = await CreateTenantAsync("Preview custom report tenant");
        var feature = new ReportsFeature(
            new FixedTenantProvider(tenant),
            _dataProvider,
            TimeProvider.System);
        _context.Transactions.Add(
            CreateTransaction(tenant.Id, new DateOnly(2024, 3, 15),
                ("Home:Utilities", -25m)));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // When: previewing without saving
        var result = await feature.PreviewReportAsync(
            new CustomReportPreviewDto(
                new CustomReportDefinitionEditDto(
                    "c-preview-1",
                    "Preview",
                    "Home",
                    "Preview",
                    1,
                    false,
                    false,
                    false),
                Year: 2024));
        _context.ChangeTracker.Clear();

        // Then: the report result is produced and no entity is persisted
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Id, Is.EqualTo("c-preview-1"));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(-25m));
            Assert.That(await _context.CustomReports.CountAsync<CustomReport>(), Is.Zero);
            Assert.That((await feature.GetAvailableReportsAsync())
                .Any(report => report.Id == "c-preview-1"), Is.False);
        }
    }

    [Test]
    public async Task DeleteCustomReportAsync_RemovesOnlyCurrentTenantDefinition()
    {
        // Given: matching custom report IDs in two tenants
        var tenant = await CreateTenantAsync("Delete custom report tenant");
        var otherTenant = await CreateTenantAsync("Other custom report tenant");
        var feature = new ReportsFeature(
            new FixedTenantProvider(tenant),
            _dataProvider,
            TimeProvider.System);
        var own = await feature.CreateCustomReportAsync(
            new CustomReportDefinitionEditDto(
                "c-expenses-1",
                "Own",
                "Expenses",
                "Expenses",
                1,
                false,
                true,
                false));
        _context.CustomReports.Add(new CustomReport
        {
            TenantId = otherTenant.Id,
            ReportId = "c-expenses-1",
            Name = "Other",
            CategoryScope = "Expenses",
            CategoryColumnHeader = "Expenses",
            DefaultDepth = 1,
            HasMonthColumns = false,
            IncludesUncategorized = true,
            SortDescending = false,
            CreatedAt = DateTimeOffset.UtcNow,
            ModifiedAt = DateTimeOffset.UtcNow
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // When: deleting the current tenant report
        await feature.DeleteCustomReportAsync(own.Key!.Value);
        _context.ChangeTracker.Clear();

        // Then: only the other tenant definition remains
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await _context.CustomReports.CountAsync<CustomReport>(report =>
                report.TenantId == tenant.Id), Is.Zero);
            Assert.That(await _context.CustomReports.CountAsync<CustomReport>(report =>
                report.TenantId == otherTenant.Id), Is.EqualTo(1));
            Assert.That((await feature.GetAvailableReportsAsync())
                .Any(report => report.Id == "c-expenses-1"), Is.False);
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
