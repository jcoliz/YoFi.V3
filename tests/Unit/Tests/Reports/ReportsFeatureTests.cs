using DotNetNuxt.Abstractions;
using Moq;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Features;
using YoFi.V3.Entities.Models;
using YoFi.V3.Tests.Unit.TestHelpers;

namespace YoFi.V3.Tests.Unit.Application;

[TestFixture]
public class ReportsFeatureTests
{
    private Mock<IDataProvider> _dataProvider = null!;
    private Mock<TimeProvider> _timeProvider = null!;
    private TestTenantProvider _tenantProvider = null!;
    private List<Transaction> _transactions = null!;
    private List<CustomReport> _customReports = null!;
    private ReportsFeature _feature = null!;

    [SetUp]
    public void SetUp()
    {
        _transactions = [];
        _customReports = [];
        _dataProvider = new Mock<IDataProvider>();
        _timeProvider = new Mock<TimeProvider>();
        _timeProvider.Setup(time => time.GetUtcNow())
            .Returns(new DateTimeOffset(2040, 7, 1, 0, 0, 0, TimeSpan.Zero));
        _tenantProvider = new TestTenantProvider();
        _tenantProvider.CurrentTenant.Id = 42;
        _dataProvider.Setup(data => data.Get<Transaction>())
            .Returns(() => _transactions.AsQueryable());
        _dataProvider.Setup(data => data.Get<CustomReport>())
            .Returns(() => _customReports.AsQueryable());
        _dataProvider.Setup(data =>
                data.ToListNoTrackingAsync(It.IsAny<IQueryable<ReportSplitAmount>>()))
            .Returns((IQueryable<ReportSplitAmount> query) => Task.FromResult(query.ToList()));
        _dataProvider.Setup(data => data.ToListAsync(It.IsAny<IQueryable<int>>()))
            .Returns((IQueryable<int> query) => Task.FromResult(query.ToList()));
        _dataProvider.Setup(data => data.ToListAsync(It.IsAny<IQueryable<CustomReport>>()))
            .Returns((IQueryable<CustomReport> query) => Task.FromResult(query.ToList()));
        _dataProvider.Setup(data => data.SingleOrDefaultAsync(It.IsAny<IQueryable<CustomReport>>()))
            .Returns((IQueryable<CustomReport> query) => Task.FromResult(query.SingleOrDefault()));
        _dataProvider.Setup(data => data.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        _feature = new ReportsFeature(_tenantProvider, _dataProvider.Object, _timeProvider.Object);
    }

    [Test]
    public void GetAvailableReports_ReturnsTheBuiltInCatalogAndDisplayDefaults()
    {
        var reports = _feature.GetAvailableReports();

        Assert.That(reports.Select(report => report.Id), Is.EqualTo(new[]
        {
            "expenses", "income", "taxes", "savings", "transfers",
            "income-detail", "taxes-detail", "expenses-detail", "savings-detail",
            "all", "all-detail"
        }));
        Assert.That(reports.Select(report => report.DefaultDepth),
            Is.EqualTo(new[] { 1, 1, 1, 1, 1, 2, 2, 2, 2, 1, 2 }));
        Assert.That(reports.Select(report => report.HasMonthColumns),
            Is.EqualTo(new[] { false, false, false, false, false, true, true, true, false, false, true }));
        Assert.That(reports.Select(report => report.IncludesUncategorized),
            Is.EqualTo(new[] { true, false, false, false, false, false, false, true, false, true, true }));
        Assert.That(reports.Select(report => report.InvertChartValues),
            Is.EqualTo(new[]
            {
                true, false, true, true, true, false, true, true, true, true, true
            }));
    }

    [TestCase("expenses")]
    [TestCase("expenses-detail")]
    [TestCase("taxes")]
    [TestCase("taxes-detail")]
    [TestCase("savings")]
    [TestCase("transfers")]
    [TestCase("savings-detail")]
    public async Task GetReportAsync_ReturnsChartValueInversionOppositeToSortDirection(string reportId)
    {
        var result = await _feature.GetReportAsync(reportId, 2024);

        Assert.That(result.InvertChartValues, Is.True);
    }

    [Test]
    public async Task GetReportAsync_ReturnsTransactionCategoryFilterForEveryDefinition()
    {
        var expectedFilters = new Dictionary<string, string?>
        {
            ["expenses"] = "Expenses",
            ["income"] = "^Income",
            ["taxes"] = "^Taxes",
            ["savings"] = "^Savings",
            ["transfers"] = "^Transfer",
            ["income-detail"] = "^Income",
            ["taxes-detail"] = "^Taxes",
            ["expenses-detail"] = "Expenses",
            ["savings-detail"] = "^Savings",
            ["all"] = null,
            ["all-detail"] = null
        };

        foreach (var definition in _feature.GetAvailableReports())
        {
            var result = await _feature.GetReportAsync(definition.Id, 2024);

            Assert.That(
                result.TransactionCategoryFilter,
                Is.EqualTo(expectedFilters[definition.Id]),
                definition.Id);
        }
    }

    [Test]
    public async Task GetAvailableYearsAsync_EmptyWorkspaceReturnsOnlyCurrentUtcYear()
    {
        var result = await _feature.GetAvailableYearsAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Years, Is.EqualTo(new[] { 2040 }));
            Assert.That(result.DefaultYear, Is.EqualTo(2040));
            Assert.That(result.FirstTransactionYear, Is.Null);
            Assert.That(result.LastTransactionYear, Is.Null);
        }
        _timeProvider.Verify(time => time.GetUtcNow(), Times.Once);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GetAvailableYearsAsync_ReturnsDistinctTenantYearsWithGapsAndCurrentYearDefault(
        bool hasCurrentYearTransactions)
    {
        AddTransaction(2035, 1, ("Income:Salary", 10m));
        AddTransaction(2035, 12, ("Home:Food", -5m));
        AddTransaction(2038, 6, ("", 0m));
        AddTransaction(2042, 1, ("Transfer:Internal", 20m));
        if (hasCurrentYearTransactions)
        {
            AddTransaction(2040, 7, ("Savings:Emergency", 30m));
        }
        _transactions.Add(new Transaction
        {
            TenantId = _tenantProvider.CurrentTenant.Id + 1,
            Date = new DateOnly(2039, 1, 1)
        });

        var result = await _feature.GetAvailableYearsAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Years, Is.EqualTo(new[] { 2042, 2040, 2038, 2035 }));
            Assert.That(result.DefaultYear, Is.EqualTo(2040));
            Assert.That(result.FirstTransactionYear, Is.EqualTo(2035));
            Assert.That(result.LastTransactionYear, Is.EqualTo(2042));
        }
        _timeProvider.Verify(time => time.GetUtcNow(), Times.Once);
    }

    [Test]
    public async Task GetAvailableYearsAsync_QueryFailurePropagates()
    {
        _dataProvider.Setup(data => data.ToListAsync(It.IsAny<IQueryable<int>>()))
            .ThrowsAsync(new InvalidOperationException("Query failed."));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _feature.GetAvailableYearsAsync());
    }

    [Test]
    public async Task GetReportAsync_MultiYearDefaultsToTransactionBoundsAndReturnsAlignedYearAmounts()
    {
        AddTransaction(2022, 1, ("Income:Salary", 100m));
        AddTransaction(2024, 6, ("Income:Salary", 200m));

        var result = await _feature.GetReportAsync(
            "income",
            periodMode: ReportPeriodMode.MultiYear);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.PeriodMode, Is.EqualTo(ReportPeriodMode.MultiYear));
            Assert.That(result.StartYear, Is.EqualTo(2022));
            Assert.That(result.EndYear, Is.EqualTo(2024));
            Assert.That(result.Year, Is.EqualTo(2024));
            Assert.That(result.YearColumns, Is.EqualTo(new[] { 2022, 2023, 2024 }));
            Assert.That(result.HasMonthColumns, Is.False);
            Assert.That(result.Rows.Single().YearlyAmounts,
                Is.EqualTo(new[] { 100m, 0m, 200m }));
            Assert.That(result.Totals.YearlyAmounts,
                Is.EqualTo(new[] { 100m, 0m, 200m }));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(300m));
            Assert.That(result.Rows.Single().AnnualTotal, Is.EqualTo(300m));
            Assert.That(result.Rows.Single().Percentage, Is.EqualTo(1m));
            Assert.That(result.Totals.MonthlyAmounts, Is.Null);
        }
    }

    [Test]
    public async Task GetReportAsync_MultiYearUsesExplicitRangeAndHiddenDescendantRollups()
    {
        AddTransaction(2023, 3, ("Home:Utilities:Power", -30m));
        AddTransaction(2024, 4, ("Home:Utilities:Power", -40m));
        AddTransaction(2025, 1, ("Home:Utilities:Power", -500m));

        var result = await _feature.GetReportAsync(
            "expenses-detail",
            displayDepth: 1,
            periodMode: ReportPeriodMode.MultiYear,
            startYear: 2023,
            endYear: 2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.YearColumns, Is.EqualTo(new[] { 2023, 2024 }));
            Assert.That(result.Rows.Select(row => row.CategoryPath),
                Is.EqualTo(new[] { "Home" }));
            Assert.That(result.Rows.Single().YearlyAmounts,
                Is.EqualTo(new[] { -30m, -40m }));
            Assert.That(result.Rows.Single().AnnualTotal, Is.EqualTo(-70m));
            Assert.That(result.Totals.YearlyAmounts,
                Is.EqualTo(new[] { -30m, -40m }));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(-70m));
        }
    }

    [Test]
    public async Task GetReportAsync_MultiYearEmptyRangeUsesCurrentUtcYearAndZeroColumns()
    {
        var result = await _feature.GetReportAsync(
            "all",
            periodMode: ReportPeriodMode.MultiYear);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.StartYear, Is.EqualTo(2040));
            Assert.That(result.EndYear, Is.EqualTo(2040));
            Assert.That(result.YearColumns, Is.EqualTo(new[] { 2040 }));
            Assert.That(result.Rows, Is.Empty);
            Assert.That(result.Totals.YearlyAmounts, Is.EqualTo(new[] { 0m }));
            Assert.That(result.Totals.AnnualTotal, Is.Zero);
        }
    }

    [Test]
    public async Task GetReportAsync_MultiYearRejectsInvertedRange()
    {
        var exception = await Assert.ThrowsAsync<YoFi.V3.Entities.Exceptions.ValidationException>(
            () => _feature.GetReportAsync(
                "all",
                periodMode: ReportPeriodMode.MultiYear,
                startYear: 2024,
                endYear: 2023));

        Assert.That(exception!.ParameterName, Is.EqualTo("endYear"));
        Assert.That(exception.Message,
            Is.EqualTo("End year must be greater than or equal to start year."));
    }

    [TestCase(0)]
    [TestCase(10000)]
    public async Task GetReportAsync_MultiYearRejectsCalendarYearsOutsideRange(int year)
    {
        var exception = await Assert.ThrowsAsync<YoFi.V3.Entities.Exceptions.ValidationException>(
            () => _feature.GetReportAsync(
                "all",
                periodMode: ReportPeriodMode.MultiYear,
                startYear: year,
                endYear: year));

        Assert.That(exception!.ParameterName, Is.EqualTo("startYear"));
    }

    [Test]
    public async Task GetReportAsync_MonthModeRejectsRangeArguments()
    {
        var exception = await Assert.ThrowsAsync<YoFi.V3.Entities.Exceptions.ValidationException>(
            () => _feature.GetReportAsync(
                "all-detail",
                periodMode: ReportPeriodMode.Months,
                startYear: 2023));

        Assert.That(exception!.ParameterName, Is.EqualTo("startYear"));
    }

    [Test]
    public async Task GetReportAsync_MultiYearUsesKnownTransactionEndWhenOnlyStartIsSupplied()
    {
        AddTransaction(2022, 1, ("Income:Salary", 100m));
        AddTransaction(2024, 12, ("Income:Salary", 200m));

        var result = await _feature.GetReportAsync(
            "income",
            periodMode: ReportPeriodMode.MultiYear,
            startYear: 2023);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.StartYear, Is.EqualTo(2023));
            Assert.That(result.EndYear, Is.EqualTo(2024));
            Assert.That(result.YearColumns, Is.EqualTo(new[] { 2023, 2024 }));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(200m));
        }
    }

    [Test]
    public async Task GetReportAsync_MultiYearUsesKnownTransactionStartWhenOnlyEndIsSupplied()
    {
        AddTransaction(2022, 1, ("Income:Salary", 100m));
        AddTransaction(2024, 12, ("Income:Salary", 200m));

        var result = await _feature.GetReportAsync(
            "income",
            periodMode: ReportPeriodMode.MultiYear,
            endYear: 2023);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.StartYear, Is.EqualTo(2022));
            Assert.That(result.EndYear, Is.EqualTo(2023));
            Assert.That(result.YearColumns, Is.EqualTo(new[] { 2022, 2023 }));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(100m));
        }
    }

    [Test]
    public async Task GetReportAsync_LegacyShowMonthsAndExplicitPeriodModeMustAgree()
    {
        var annualConflict = await Assert.ThrowsAsync<YoFi.V3.Entities.Exceptions.ValidationException>(
            () => _feature.GetReportAsync(
                "income",
                periodMode: ReportPeriodMode.Annual,
                showMonths: true));
        var monthConflict = await Assert.ThrowsAsync<YoFi.V3.Entities.Exceptions.ValidationException>(
            () => _feature.GetReportAsync(
                "income-detail",
                periodMode: ReportPeriodMode.Months,
                showMonths: false));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(annualConflict!.ParameterName, Is.EqualTo("showMonths"));
            Assert.That(monthConflict!.ParameterName, Is.EqualTo("showMonths"));
        }
    }

    [Test]
    public async Task GetReportAsync_LegacyShowMonthsReturnsMatchingPeriodMetadata()
    {
        var annual = await _feature.GetReportAsync("income-detail", 2024, showMonths: false);
        var monthly = await _feature.GetReportAsync("income", 2024, showMonths: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(annual.PeriodMode, Is.EqualTo(ReportPeriodMode.Annual));
            Assert.That(annual.HasMonthColumns, Is.False);
            Assert.That(monthly.PeriodMode, Is.EqualTo(ReportPeriodMode.Months));
            Assert.That(monthly.HasMonthColumns, Is.True);
        }
    }

    [Test]
    public async Task GetReportAsync_ReturnsCategoryRootForEachDefinitionIncludingEmptyReports()
    {
        foreach (var definition in _feature.GetAvailableReports())
        {
            var expectedRoot = definition.Id.Split('-')[0] switch
            {
                "income" => "Income",
                "taxes" => "Taxes",
                "savings" => "Savings",
                "transfers" => "Transfer",
                _ => null
            };

            var result = await _feature.GetReportAsync(definition.Id, 2024);

            Assert.That(result.CategoryRoot, Is.EqualTo(expectedRoot), definition.Id);
        }
    }

    [Test]
    public async Task GetReportAsync_ReturnsConfiguredCategoryColumnHeaderAndTotalPercentage()
    {
        var expectedHeaders = new Dictionary<string, string>
        {
            ["expenses"] = "Expenses",
            ["expenses-detail"] = "Expenses",
            ["income"] = "Income",
            ["income-detail"] = "Income",
            ["taxes"] = "Taxes",
            ["taxes-detail"] = "Taxes",
            ["savings"] = "Savings",
            ["savings-detail"] = "Savings",
            ["transfers"] = "Transfer",
            ["all"] = "Category",
            ["all-detail"] = "Category"
        };

        AddTransaction(2024, 1, ("Income:Salary", 100m));

        foreach (var definition in _feature.GetAvailableReports())
        {
            var result = await _feature.GetReportAsync(definition.Id, 2024);

            Assert.That(result.CategoryHeader, Is.EqualTo(expectedHeaders[definition.Id]), definition.Id);
            Assert.That(
                result.Totals.Percentage,
                Is.EqualTo(result.Totals.AnnualTotal == 0 ? null : 1m),
                definition.Id);
        }
    }

    [Test]
    public async Task GetReportAsync_FiltersReservedFamilyCaseInsensitivelyAtSegmentBoundary()
    {
        AddTransaction(2024, 1, ("Income:Salary", 100m), ("income:Bonus", -25m),
            ("IncomeTax:Refund", 200m), ("Taxes:Federal", 5m));

        var result = await _feature.GetReportAsync("income", 2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(75m));
            Assert.That(result.Rows.Select(row => row.CategoryPath),
                Is.EqualTo(new[] { "Income:Salary", "income:Bonus" }));
            Assert.That(result.Rows.Select(row => row.CategoryName),
                Is.EqualTo(new[] { "Salary", "Bonus" }));
            Assert.That(result.Rows.Select(row => row.AnnualTotal), Is.EqualTo(new[] { 100m, -25m }));
            Assert.That(result.Rows.Select(row => row.Percentage), Is.EqualTo(new[] { 4m / 3m, -1m / 3m }));
            Assert.That(result.Totals.MonthlyAmounts, Is.Null);
        }
    }

    [Test]
    public async Task GetReportAsync_ExpensesIncludesNonReservedCategoriesAndUncategorizedSplits()
    {
        AddTransaction(2024, 5, ("Food:Dining", 20m), ("Income:Salary", 100m),
            ("Taxes:Federal", 10m), ("Savings:Emergency", 30m), ("Transfer:Internal", 40m),
            ("", -5m), ("IncomeTax:Refund", 7m));

        var result = await _feature.GetReportAsync("expenses", 2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(22m));
            Assert.That(result.Rows.Select(row => row.CategoryPath),
                Is.EqualTo(new[] { "Uncategorized", "IncomeTax", "Food" }));
            Assert.That(result.Rows.Select(row => row.CategoryName),
                Is.EqualTo(new[] { "Uncategorized", "IncomeTax", "Food" }));
            Assert.That(result.Rows.Select(row => row.AnnualTotal), Is.EqualTo(new[] { -5m, 7m, 20m }));
            Assert.That(result.Rows.Select(row => row.IsSubtotal), Is.All.False);
        }
    }

    [Test]
    public async Task GetReportAsync_RollsDirectAndDescendantAmountsUpWithoutDoubleCountingTotals()
    {
        AddTransaction(2024, 1, ("Home", 10m), ("Food", 75m));
        AddTransaction(2024, 2, ("Home:Utilities", 20m));
        AddTransaction(2024, 3, ("Home:Utilities:Gas", -5m));

        var result = await _feature.GetReportAsync("all-detail", 2024);
        var home = result.Rows.Single(row => row.CategoryPath == "Home");
        var utilities = result.Rows.Single(row => row.CategoryPath == "Home:Utilities");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Rows.Select(row => (row.CategoryPath, row.Depth, row.IsSubtotal)),
                Is.EqualTo(new[]
                {
                    ("Home", 1, true),
                    ("Home:Utilities", 2, false),
                    ("Food", 1, false)
                }));
            Assert.That(home.AnnualTotal, Is.EqualTo(25m));
            Assert.That(utilities.AnnualTotal, Is.EqualTo(15m));
            Assert.That(home.CategoryName, Is.EqualTo("Home"));
            Assert.That(utilities.CategoryName, Is.EqualTo("Utilities"));
            Assert.That(home.MonthlyAmounts, Is.EqualTo(new[] { 10m, 20m, -5m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m }));
            Assert.That(result.Totals.MonthlyAmounts,
                Is.EqualTo(new[] { 85m, 20m, -5m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m }));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(100m));
            Assert.That(result.Rows.Sum(row => row.AnnualTotal), Is.Not.EqualTo(result.Totals.AnnualTotal));
        }
    }

    [Test]
    public async Task GetReportAsync_DepthOneUsesTheParentSubtotalAndOmitsMonthAmounts()
    {
        AddTransaction(2024, 4, ("Home:Utilities", 10m), ("Home:Repairs", 15m));

        var result = await _feature.GetReportAsync("all", 2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Rows, Has.Count.EqualTo(1));
            Assert.That(result.Rows[0].CategoryPath, Is.EqualTo("Home"));
            Assert.That(result.Rows[0].Depth, Is.EqualTo(1));
            Assert.That(result.Rows[0].IsSubtotal, Is.False);
            Assert.That(result.Rows[0].AnnualTotal, Is.EqualTo(25m));
            Assert.That(result.Rows[0].MonthlyAmounts, Is.Null);
            Assert.That(result.Totals.MonthlyAmounts, Is.Null);
        }
    }

    [Test]
    public async Task GetReportAsync_AppliesDisplayOverridesToRowsTotalsAndDepth()
    {
        AddTransaction(2024, 1, ("Home:Utilities:Electric", 10m));
        AddTransaction(2024, 2, ("Home:Utilities:Gas", 15m));
        AddTransaction(2024, 3, ("Home:Repairs", 5m));

        var depthThree = await _feature.GetReportAsync("all-detail", 2024, 3, false);
        var depthOne = await _feature.GetReportAsync("all-detail", 2024, 1, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(depthThree.DisplayDepth, Is.EqualTo(3));
            Assert.That(depthThree.HasMonthColumns, Is.False);
            Assert.That(depthThree.Rows.Select(row => row.CategoryPath), Is.EqualTo(new[]
            {
                "Home", "Home:Repairs", "Home:Utilities",
                "Home:Utilities:Electric", "Home:Utilities:Gas"
            }));
            Assert.That(depthThree.Rows.All(row => row.MonthlyAmounts is null), Is.True);
            Assert.That(depthThree.Totals.MonthlyAmounts, Is.Null);
            Assert.That(depthThree.Totals.AnnualTotal, Is.EqualTo(30m));

            Assert.That(depthOne.DisplayDepth, Is.EqualTo(1));
            Assert.That(depthOne.HasMonthColumns, Is.True);
            Assert.That(depthOne.Rows.Select(row => row.CategoryPath), Is.EqualTo(new[] { "Home" }));
            Assert.That(depthOne.Rows[0].IsSubtotal, Is.False);
            Assert.That(depthOne.Rows[0].MonthlyAmounts, Is.Not.Null);
            Assert.That(depthOne.Rows[0].MonthlyAmounts![0], Is.EqualTo(10m));
            Assert.That(depthOne.Rows[0].MonthlyAmounts![1], Is.EqualTo(15m));
            Assert.That(depthOne.Rows[0].MonthlyAmounts![2], Is.EqualTo(5m));
            Assert.That(depthOne.Totals.AnnualTotal, Is.EqualTo(30m));
        }
    }

    [Test]
    public async Task GetReportAsync_DisplayDefaultsRemainDefinitionSpecific()
    {
        var monthlyDetail = await _feature.GetReportAsync("income-detail", 2024);
        var annualSummary = await _feature.GetReportAsync("income", 2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(monthlyDetail.DisplayDepth, Is.EqualTo(2));
            Assert.That(monthlyDetail.HasMonthColumns, Is.True);
            Assert.That(annualSummary.DisplayDepth, Is.EqualTo(1));
            Assert.That(annualSummary.HasMonthColumns, Is.False);
        }
    }

    [Test]
    public async Task GetReportAsync_RoundsDisplayedAmountsAfterExactCategoryAggregation()
    {
        AddTransaction(2024, 1, ("Income:Salary", 100.49m));
        AddTransaction(2024, 2, ("Income:Salary", 20.49m));

        var result = await _feature.GetReportAsync("income-detail", 2024);
        var row = result.Rows.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.MonthlyAmounts![0], Is.EqualTo(100m));
            Assert.That(row.MonthlyAmounts![1], Is.EqualTo(20m));
            Assert.That(row.AnnualTotal, Is.EqualTo(121m));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(121m));
            Assert.That(row.Percentage, Is.EqualTo(1m));
            Assert.That(result.Totals.Percentage, Is.EqualTo(1m));
        }
    }

    [Test]
    public async Task GetReportAsync_RoundsPositiveAndNegativeMidpointsAwayFromZero()
    {
        AddTransaction(2024, 1,
            ("Income:Salary", 1.50m),
            ("Income:Refund", -1.50m));

        var result = await _feature.GetReportAsync("income", 2024);

        Assert.That(
            result.Rows.Select(row => row.AnnualTotal),
            Is.EqualTo(new[] { 2m, -2m }));
    }

    [Test]
    public async Task GetReportAsync_RoundsRowsWithoutChangingExactOrdering()
    {
        AddTransaction(2024, 1,
            ("Income:Higher", 10.49m),
            ("Income:Lower", 10.41m));

        var result = await _feature.GetReportAsync("income", 2024);

        Assert.That(
            result.Rows.Select(row => row.CategoryName),
            Is.EqualTo(new[] { "Higher", "Lower" }));
    }

    [Test]
    public async Task GetSummaryAsync_RoundsAfterCalculatingSignedSectionsFromExactTotals()
    {
        AddTransaction(2024, 1,
            ("Income:Salary", 100.40m),
            ("Taxes:Federal", -20.60m),
            ("Food:Groceries", -10.20m));

        var result = await _feature.GetSummaryAsync(2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(GetSummarySection(result, "income").Report.Totals.AnnualTotal, Is.EqualTo(100m));
            Assert.That(GetSummarySection(result, "taxes").Report.Totals.AnnualTotal, Is.EqualTo(-21m));
            Assert.That(GetSummarySection(result, "net-income").Report.Totals.AnnualTotal, Is.EqualTo(80m));
            Assert.That(GetSummarySection(result, "expenses").Report.Totals.AnnualTotal, Is.EqualTo(-10m));
            Assert.That(GetSummarySection(result, "net-savings").Report.Totals.AnnualTotal, Is.EqualTo(70m));
            Assert.That(
                GetSummarySection(result, "net-income").Report.Totals.Percentage,
                Is.EqualTo(79.80m / 100.40m));
        }
    }

    [Test]
    public async Task GetReportAsync_LargePositiveDisplayDepthIsLimitedByRealCategoryPaths()
    {
        AddTransaction(2024, 1, ("Home:Utilities:Electric", 10m));

        var result = await _feature.GetReportAsync("all-detail", 2024, 100, true);

        Assert.That(result.Rows.Select(row => row.CategoryPath), Is.EqualTo(new[]
        {
            "Home", "Home:Utilities", "Home:Utilities:Electric"
        }));
    }

    [TestCase(0)]
    [TestCase(-5)]
    public async Task GetReportAsync_DisplayDepthBelowOneThrowsValidationException(int displayDepth)
    {
        var exception = await Assert.ThrowsAsync<YoFi.V3.Entities.Exceptions.ValidationException>(
            () => _feature.GetReportAsync("all", 2024, displayDepth));

        Assert.That(exception!.ParameterName, Is.EqualTo("displayDepth"));
        Assert.That(exception.Message, Is.EqualTo("Display depth must be at least 1."));
    }

    [Test]
    public async Task GetReportAsync_ZeroGrandTotalReturnsNullPercentagesAndKeepsSignedValues()
    {
        AddTransaction(2024, 1, ("Income:Salary", 10m), ("Income:Refund", -10m));

        var result = await _feature.GetReportAsync("income-detail", 2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Totals.AnnualTotal, Is.Zero);
            Assert.That(result.Totals.Percentage, Is.Null);
            Assert.That(result.Rows.Select(row => row.AnnualTotal), Is.EqualTo(new[] { 10m, -10m }));
            Assert.That(result.Rows.Select(row => row.Percentage), Is.All.Null);
        }
    }

    [Test]
    public async Task GetSummaryAsync_BuildsSignedSectionsInRequiredOrder()
    {
        AddTransaction(2024, 1,
            ("Income:Salary", 1000m),
            ("Taxes:Federal", -250m),
            ("Food:Groceries", -600m),
            ("Savings:Emergency", -100m));
        AddTransaction(2024, 12, ("Income:Bonus", 200m));

        var result = await _feature.GetSummaryAsync(2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Year, Is.EqualTo(2024));
            Assert.That(result.LeftSections.Select(section => section.Id),
                Is.EqualTo(new[] { "income", "taxes", "net-income" }));
            Assert.That(result.RightSections.Select(section => section.Id),
                Is.EqualTo(new[] { "expenses", "savings", "net-savings" }));
            Assert.That(result.LeftSections.Select(section => section.DetailReportId),
                Is.EqualTo(new[] { "income-detail", "taxes-detail", null }));
            Assert.That(result.RightSections.Select(section => section.DetailReportId),
                Is.EqualTo(new[] { "expenses-detail", "savings-detail", null }));
            Assert.That(result.LeftSections.Select(section => section.IsCalculated),
                Is.EqualTo(new[] { false, false, true }));
            Assert.That(result.RightSections.Select(section => section.IsCalculated),
                Is.EqualTo(new[] { false, false, true }));
            Assert.That(result.LeftSections.Select(section => section.PercentageLabel),
                Is.EqualTo(new[] { "% Total", "% Total", "% of Income" }));
            Assert.That(result.RightSections.Select(section => section.PercentageLabel),
                Is.EqualTo(new[] { "% Total", "% Total", "% of Net Income" }));
            Assert.That(result.LeftSections.Select(section => section.Report.Totals.AnnualTotal),
                Is.EqualTo(new[] { 1200m, -250m, 950m }));
            Assert.That(result.RightSections.Select(section => section.Report.Totals.AnnualTotal),
                Is.EqualTo(new[] { -600m, -100m, 350m }));
            Assert.That(result.LeftSections[2].Report.Rows.Select(row => row.Percentage),
                Is.EqualTo(new[] { 1m, -250m / 1200m }));
            Assert.That(result.LeftSections[2].Report.Totals.Percentage, Is.EqualTo(950m / 1200m));
            Assert.That(result.RightSections[2].Report.Rows.Select(row => row.Percentage),
                Is.EqualTo(new[] { 1m, -600m / 950m }));
            Assert.That(result.RightSections[2].Report.Totals.Percentage, Is.EqualTo(350m / 950m));
            Assert.That(
                result.LeftSections[2].Report.Rows.Concat(result.RightSections[2].Report.Rows)
                    .All(row => row is
                    {
                        Depth: 1,
                        IsSubtotal: false,
                        MonthlyAmounts: null
                    }),
                Is.True);
            Assert.That(result.LeftSections[2].Report.CategoryRoot, Is.Null);
            Assert.That(result.LeftSections[2].Report.CategoryHeader, Is.EqualTo("Net Income"));
            Assert.That(result.LeftSections[2].Report.TransactionCategoryFilter, Is.Null);
            Assert.That(result.RightSections[2].Report.CategoryRoot, Is.Null);
            Assert.That(result.RightSections[2].Report.CategoryHeader, Is.EqualTo("Net Savings"));
            Assert.That(result.RightSections[2].Report.TransactionCategoryFilter, Is.Null);
        }

        _dataProvider.Verify(
            data => data.ToListNoTrackingAsync(It.IsAny<IQueryable<ReportSplitAmount>>()),
            Times.Once);
    }

    [Test]
    public async Task GetSummaryAsync_ZeroIncomeKeepsSignedValuesAndNullNetIncomePercentages()
    {
        AddTransaction(2024, 1, ("Taxes:Federal", -100m), ("Food:Groceries", -25m));

        var result = await _feature.GetSummaryAsync(2024);
        var netIncome = GetSummarySection(result, "net-income").Report;
        var netSavings = GetSummarySection(result, "net-savings").Report;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(netIncome.Totals.AnnualTotal, Is.EqualTo(-100m));
            Assert.That(netIncome.Rows.Select(row => row.AnnualTotal), Is.EqualTo(new[] { 0m, -100m }));
            Assert.That(netIncome.Rows.Select(row => row.Percentage), Is.All.Null);
            Assert.That(netIncome.Totals.Percentage, Is.Null);
            Assert.That(netSavings.Totals.AnnualTotal, Is.EqualTo(-125m));
            Assert.That(netSavings.Rows.Select(row => row.AnnualTotal), Is.EqualTo(new[] { -100m, -25m }));
            Assert.That(netSavings.Rows.Select(row => row.Percentage),
                Is.EqualTo(new[] { 1m, 0.25m }));
            Assert.That(netSavings.Totals.Percentage, Is.EqualTo(1.25m));
        }
    }

    [Test]
    public async Task GetSummaryAsync_ZeroNetIncomeKeepsSignedValuesAndNullNetSavingsPercentages()
    {
        AddTransaction(2024, 1,
            ("Income:Salary", 100m),
            ("Taxes:Federal", -100m),
            ("Food:Groceries", -25m));

        var netSavings = GetSummarySection(
            await _feature.GetSummaryAsync(2024),
            "net-savings").Report;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(netSavings.Totals.AnnualTotal, Is.EqualTo(-25m));
            Assert.That(netSavings.Rows.Select(row => row.AnnualTotal), Is.EqualTo(new[] { 0m, -25m }));
            Assert.That(netSavings.Rows.Select(row => row.Percentage), Is.All.Null);
            Assert.That(netSavings.Totals.Percentage, Is.Null);
        }
    }

    [Test]
    public async Task GetSummaryAsync_OmitsAbsentTaxesAndSavingsButKeepsZeroIncomeAndExpenses()
    {
        var result = await _feature.GetSummaryAsync(2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.LeftSections.Select(section => section.Id),
                Is.EqualTo(new[] { "income" }));
            Assert.That(result.RightSections.Select(section => section.Id),
                Is.EqualTo(new[] { "expenses", "net-savings" }));
            Assert.That(result.LeftSections[0].Report.Totals.AnnualTotal, Is.Zero);
            Assert.That(result.RightSections[0].Report.Totals.AnnualTotal, Is.Zero);
            Assert.That(result.RightSections[1].Report.Totals.AnnualTotal, Is.Zero);
        }
    }

    [Test]
    public async Task GetSummaryAsync_YearOmittedUsesCurrentUtcYear()
    {
        AddTransaction(2040, 1, ("Income:Salary", 80m));
        AddTransaction(2039, 1, ("Income:Salary", 100m));

        var result = await _feature.GetSummaryAsync();

        Assert.That(result.Year, Is.EqualTo(2040));
        Assert.That(GetSummarySection(result, "income").Report.Totals.AnnualTotal, Is.EqualTo(80m));
        _timeProvider.Verify(time => time.GetUtcNow(), Times.Once);
    }

    [TestCase(0)]
    [TestCase(10000)]
    public async Task GetSummaryAsync_YearOutsideCalendarRangeThrowsValidationException(int year)
    {
        var exception = await Assert.ThrowsAsync<YoFi.V3.Entities.Exceptions.ValidationException>(
            () => _feature.GetSummaryAsync(year));

        Assert.That(exception!.ParameterName, Is.EqualTo("year"));
        _dataProvider.Verify(
            data => data.ToListNoTrackingAsync(It.IsAny<IQueryable<ReportSplitAmount>>()),
            Times.Never);
    }

    [Test]
    public async Task GetReportAsync_EachDefinitionUsesItsConfiguredAmountSortDirection()
    {
        AddTransaction(2024, 1,
            ("Income:Alpha", -20m), ("Income:Zulu", 10m),
            ("Taxes:Alpha", 10m), ("Taxes:Zulu", -20m),
            ("Savings:Alpha", 10m), ("Savings:Zulu", -20m),
            ("Transfer:Alpha", 10m), ("Transfer:Zulu", -20m),
            ("Alpha", 10m), ("Zulu", -20m));

        foreach (var definition in _feature.GetAvailableReports())
        {
            var result = await _feature.GetReportAsync(definition.Id, 2024);
            var rootTotals = result.Rows.Where(row => row.Depth == 1)
                .Select(row => row.AnnualTotal).ToArray();
            var expected = definition.Id is "income" or "income-detail"
                ? rootTotals.OrderByDescending(amount => amount)
                : rootTotals.OrderBy(amount => amount);

            Assert.That(rootTotals, Is.EqualTo(expected), definition.Id);
        }
    }

    [TestCase("expenses-detail", "", -1)]
    [TestCase("income-detail", "Income:", 1)]
    public async Task GetReportAsync_SortsWithinParentsUsingFullSignedAnnualRollups(
        string reportId, string prefix, int sign)
    {
        AddTransaction(2024, 1,
            ($"{prefix}Alpha", sign * 5m),
            ($"{prefix}Alpha:First", sign * 10m),
            ($"{prefix}Alpha:Second", sign * 20m),
            ($"{prefix}Zulu:Small", sign * 2m),
            ($"{prefix}Zulu:Large:Hidden", sign * 40m),
            ($"{prefix}Refund", sign * -100m));
        AddTransaction(2024, 12, ($"{prefix}Zulu:Large:Hidden", sign * 10m));

        var result = await _feature.GetReportAsync(reportId, 2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Rows.Select(row => row.CategoryPath), Is.EqualTo(new[]
            {
                $"{prefix}Zulu", $"{prefix}Zulu:Large", $"{prefix}Zulu:Small",
                $"{prefix}Alpha", $"{prefix}Alpha:Second", $"{prefix}Alpha:First",
                $"{prefix}Refund"
            }));
            Assert.That(result.Rows.Select(row => row.AnnualTotal),
                Is.EqualTo(new[] { 52m, 50m, 2m, 35m, 20m, 10m, -100m }
                    .Select(amount => sign * amount)));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(sign * -13m));
        }
    }

    [TestCase("expenses", "")]
    [TestCase("income", "Income:")]
    public async Task GetReportAsync_EqualAnnualTotalsUseStableCategoryNameTieBreakers(
        string reportId, string prefix)
    {
        AddTransaction(2024, 1,
            ($"{prefix}beta", 10m), ($"{prefix}alpha", 10m));
        AddTransaction(2024, 12,
            ($"{prefix}Alpha", 10m), ($"{prefix}Zero", 0m));

        var result = await _feature.GetReportAsync(reportId, 2024);
        var tiedRows = result.Rows.Where(row => row.AnnualTotal == 10m);

        Assert.That(tiedRows.Select(row => row.CategoryName),
            Is.EqualTo(new[] { "Alpha", "alpha", "beta" }));
        Assert.That(result.Rows.Single(row => row.CategoryName == "Zero").AnnualTotal, Is.Zero);
    }

    [Test]
    public async Task GetReportAsync_EmptyYearReturnsNoRowsWithZeroTotals()
    {
        var result = await _feature.GetReportAsync("all-detail", 2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Rows, Is.Empty);
            Assert.That(result.Totals.AnnualTotal, Is.Zero);
            Assert.That(result.Totals.MonthlyAmounts, Is.EqualTo(new decimal[12]));
        }
    }

    [Test]
    public async Task GetReportAsync_YearOmittedUsesCurrentUtcYearFromTimeProvider()
    {
        AddTransaction(2040, 1, ("Income:Salary", 80m));
        AddTransaction(2039, 12, ("Income:Salary", 100m));

        var result = await _feature.GetReportAsync("income");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Year, Is.EqualTo(2040));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(80m));
        }
    }

    [Test]
    public async Task GetAvailableReportsAsync_AppendsTenantCustomReportsInNameAndIdOrder()
    {
        _customReports.AddRange(
            CreateCustomReport("c-expenses-2", "Zulu", "Expenses"),
            CreateCustomReport("c-expenses-1", "alpha", "*"));

        var reports = await _feature.GetAvailableReportsAsync();

        Assert.That(reports.Skip(11).Select(report => report.Id),
            Is.EqualTo(new[] { "c-expenses-1", "c-expenses-2" }));
        Assert.That(reports.Skip(11).All(report => report.IsCustom), Is.True);
    }

    [Test]
    public async Task PreviewReportAsync_UsesCustomScopeWithoutPersisting()
    {
        AddTransaction(2024, 1, ("Home:Utilities", -30m), ("Food:Dining", -20m));
        var preview = new CustomReportPreviewDto(
            new CustomReportDefinitionEditDto(
                "c-home-1",
                "Household",
                "Home",
                "Household",
                1,
                false,
                false,
                false),
            Year: 2024);

        var result = await _feature.PreviewReportAsync(preview);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Id, Is.EqualTo("c-home-1"));
            Assert.That(result.CategoryHeader, Is.EqualTo("Household"));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(-30m));
            Assert.That(result.TransactionCategoryFilter, Is.EqualTo("^Home"));
        }
        _dataProvider.Verify(
            data => data.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task CreateCustomReportAsync_PersistsTenantScopedDefinition()
    {
        var dto = new CustomReportDefinitionEditDto(
            "c-expenses-1",
            "Household",
            "home",
            "Household",
            2,
            true,
            false,
            true);

        var result = await _feature.CreateCustomReportAsync(dto);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Id, Is.EqualTo("c-expenses-1"));
            Assert.That(result.Name, Is.EqualTo("Household"));
            Assert.That(result.CategoryScope, Is.EqualTo("Home"));
            Assert.That(result.IsCustom, Is.True);
        }
        _dataProvider.Verify(data => data.Add(It.Is<CustomReport>(report =>
            report.TenantId == 42
            && report.ReportId == "c-expenses-1"
            && report.CategoryScope == "Home")), Times.Once);
    }

    [Test]
    public async Task CreateCustomReportAsync_DuplicateTenantIdThrowsValidationException()
    {
        _customReports.Add(CreateCustomReport("c-expenses-1", "Existing", "Expenses"));
        var dto = new CustomReportDefinitionEditDto(
            "c-expenses-1",
            "Duplicate",
            "*",
            "Category",
            1,
            false,
            true,
            false);

        var exception = await Assert.ThrowsAsync<YoFi.V3.Entities.Exceptions.ValidationException>(
            () => _feature.CreateCustomReportAsync(dto));

        Assert.That(exception!.ParameterName, Is.EqualTo("Id"));
    }

    [Test]
    public async Task GetReportAsync_CustomReportUsesTenantScopedDefinition()
    {
        _customReports.Add(CreateCustomReport("c-home-1", "Household", "Home"));
        AddTransaction(2024, 1, ("Home:Utilities", -30m), ("Food:Dining", -20m));

        var result = await _feature.GetReportAsync("c-home-1", 2024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Id, Is.EqualTo("c-home-1"));
            Assert.That(result.CategoryRoot, Is.EqualTo("Home"));
            Assert.That(result.Totals.AnnualTotal, Is.EqualTo(-30m));
            Assert.That(result.TransactionCategoryFilter, Is.EqualTo("^Home"));
        }
    }

    [Test]
    public async Task UpdateCustomReportAsync_MutatesOnlyTheRequestedTenantReport()
    {
        var report = CreateCustomReport("c-expenses-1", "Old", "Expenses");
        report.Id = 7;
        _customReports.Add(report);
        var dto = new CustomReportDefinitionEditDto(
            "c-expenses-2",
            "New",
            "*",
            "Category",
            3,
            true,
            true,
            true);

        var result = await _feature.UpdateCustomReportAsync(report.Key, dto);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Id, Is.EqualTo("c-expenses-2"));
            Assert.That(result.Name, Is.EqualTo("New"));
            Assert.That(result.CategoryScope, Is.EqualTo("*"));
            Assert.That(report.ReportId, Is.EqualTo("c-expenses-2"));
            Assert.That(report.ModifiedAt, Is.EqualTo(_timeProvider.Object.GetUtcNow()));
        }
    }

    [Test]
    public async Task DeleteCustomReportAsync_RemovesTenantScopedReport()
    {
        var report = CreateCustomReport("c-expenses-1", "Household", "Expenses");
        _customReports.Add(report);

        await _feature.DeleteCustomReportAsync(report.Key);

        _dataProvider.Verify(data => data.Remove(report), Times.Once);
    }

    [Test]
    public async Task GetReportAsync_UnknownReportIdThrowsCustomReportNotFound()
    {
        await Assert.ThrowsAsync<YoFi.V3.Entities.Exceptions.CustomReportNotFoundException>(
            () => _feature.GetReportAsync("custom-report", 2024));
    }

    [TestCase(0)]
    [TestCase(10000)]
    public async Task GetReportAsync_YearOutsideCalendarRangeThrowsValidationException(int year)
    {
        await Assert.ThrowsAsync<YoFi.V3.Entities.Exceptions.ValidationException>(
            () => _feature.GetReportAsync("all", year));
    }

    private static CustomReport CreateCustomReport(
        string reportId,
        string name,
        string categoryScope)
        => new()
        {
            TenantId = 42,
            ReportId = reportId,
            Name = name,
            CategoryScope = categoryScope,
            CategoryColumnHeader = "Category",
            DefaultDepth = 1,
            HasMonthColumns = false,
            IncludesUncategorized = true,
            SortDescending = false,
            CreatedAt = DateTimeOffset.UtcNow,
            ModifiedAt = DateTimeOffset.UtcNow
        };

    private void AddTransaction(int year, int month, params (string Category, decimal Amount)[] splits)
    {
        _transactions.Add(new Transaction
        {
            TenantId = _tenantProvider.CurrentTenant.Id,
            Date = new DateOnly(year, month, 15),
            Splits = splits.Select((split, index) => new Split
            {
                Amount = split.Amount,
                Category = split.Category,
                Order = index
            }).ToList()
        });
    }

    private static ReportSummarySectionDto GetSummarySection(
        ReportSummaryResultDto result,
        string sectionId)
        => result.LeftSections
            .Concat(result.RightSections)
            .Single(section => section.Id == sectionId);
}
