using DotNetNuxt.Abstractions;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Helpers;
using YoFi.V3.Application.Validation;
using YoFi.V3.Entities.Exceptions;
using YoFi.V3.Entities.Models;
using YoFi.V3.Entities.Tenancy.Providers;

namespace YoFi.V3.Application.Features;

/// <summary>
/// A split amount grouped by exact category and calendar month after the tenant/year query.
/// </summary>
internal sealed record ReportSplitAmount(string Category, int Year, int Month, decimal Amount);

/// <summary>
/// Provides the built-in report catalog and tenant-scoped yearly report data.
/// </summary>
public class ReportsFeature(
    ITenantProvider tenantProvider,
    IDataProvider dataProvider,
    TimeProvider timeProvider)
{
    private static readonly IReadOnlyList<ReportDefinition> Definitions =
    [
        new("expenses", "Expenses", null, "Expenses", 1, false, true, ReportCategoryFilter.Expenses,
            TransactionCategoryFilter: "Expenses"),
        new("income", "Income", "Income", "Income", 1, false, false,
            SortDescending: true, TransactionCategoryFilter: "^Income"),
        new("taxes", "Taxes", "Taxes", "Taxes", 1, false, false,
            TransactionCategoryFilter: "^Taxes"),
        new("savings", "Savings", "Savings", "Savings", 1, false, false,
            TransactionCategoryFilter: "^Savings"),
        new("transfers", "Transfers", "Transfer", "Transfer", 1, false, false,
            TransactionCategoryFilter: "^Transfer"),
        new("income-detail", "Income Detail", "Income", "Income", 2, true, false,
            SortDescending: true, TransactionCategoryFilter: "^Income"),
        new("taxes-detail", "Taxes Detail", "Taxes", "Taxes", 2, true, false,
            TransactionCategoryFilter: "^Taxes"),
        new("expenses-detail", "Expenses Detail", null, "Expenses", 2, true, true,
            ReportCategoryFilter.Expenses, TransactionCategoryFilter: "Expenses"),
        new("savings-detail", "Savings Detail", "Savings", "Savings", 2, false, false,
            TransactionCategoryFilter: "^Savings"),
        new("all", "All", null, "Category", 1, false, true, ReportCategoryFilter.All),
        new("all-detail", "All Detail", null, "Category", 2, true, true, ReportCategoryFilter.All)
    ];

    /// <summary>
    /// Gets the definitions of all built-in reports.
    /// </summary>
    public IReadOnlyList<ReportDefinitionDto> GetAvailableReports()
        => Definitions
            .Select(definition => new ReportDefinitionDto(
                definition.Id,
                definition.Name,
                definition.DefaultDepth,
                definition.HasMonthColumns,
                definition.IncludesUncategorized,
                !definition.SortDescending,
                false,
                null,
                definition.CategoryFilter == ReportCategoryFilter.All
                    ? "*"
                    : definition.CategoryFilter == ReportCategoryFilter.Expenses
                        ? "Expenses"
                        : definition.CategoryRoot ?? "*",
                definition.CategoryColumnHeader,
                definition.SortDescending))
            .ToArray();

    /// <summary>
    /// Gets built-in and tenant custom report definitions.
    /// </summary>
    public async Task<IReadOnlyList<ReportDefinitionDto>> GetAvailableReportsAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builtIns = GetAvailableReports();
        var customReports = await dataProvider.ToListAsync(
            dataProvider.Get<CustomReport>()
                .Where(report => report.TenantId == tenantProvider.CurrentTenant.Id)
                .OrderBy(report => report.Name)
                .ThenBy(report => report.ReportId));
        cancellationToken.ThrowIfCancellationRequested();

        var customDtos = customReports
            .OrderBy(report => report.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(report => report.ReportId, StringComparer.OrdinalIgnoreCase)
            .Select(ToDefinitionDto)
            .ToArray();
        return builtIns.Concat(customDtos).ToArray();
    }

    /// <summary>
    /// Calculates an unsaved custom report definition without persisting it.
    /// </summary>
    public Task<ReportResultDto> PreviewReportAsync(
        CustomReportPreviewDto preview,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preview);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateCustomReport(preview.Definition);

        var definition = ToReportDefinition(preview.Definition, preview.Definition.Id);
        return GetReportFromDefinitionAsync(
            definition,
            preview.Year,
            preview.DisplayDepth,
            preview.ShowMonths,
            preview.PeriodMode,
            preview.StartYear,
            preview.EndYear);
    }

    /// <summary>
    /// Creates a custom report definition in the current tenant.
    /// </summary>
    public async Task<ReportDefinitionDto> CreateCustomReportAsync(
        CustomReportDefinitionEditDto dto,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateCustomReport(dto);
        await ValidateUniqueReportIdAsync(dto.Id, null, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var report = new CustomReport
        {
            TenantId = tenantProvider.CurrentTenant.Id,
            ReportId = dto.Id.Trim(),
            Name = dto.Name.Trim(),
            CategoryScope = NormalizeCategoryScope(dto.CategoryScope),
            CategoryColumnHeader = dto.CategoryColumnHeader.Trim(),
            DefaultDepth = dto.DefaultDepth,
            HasMonthColumns = dto.HasMonthColumns,
            IncludesUncategorized = dto.IncludesUncategorized,
            SortDescending = dto.SortDescending,
            CreatedAt = now,
            ModifiedAt = now
        };

        dataProvider.Add(report);
        await dataProvider.SaveChangesAsync(cancellationToken);
        return ToDefinitionDto(report);
    }

    /// <summary>
    /// Updates a custom report definition in the current tenant.
    /// </summary>
    public async Task<ReportDefinitionDto> UpdateCustomReportAsync(
        Guid key,
        CustomReportDefinitionEditDto dto,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateCustomReport(dto);

        var report = await dataProvider.SingleOrDefaultAsync(
            dataProvider.Get<CustomReport>().Where(item =>
                item.TenantId == tenantProvider.CurrentTenant.Id && item.Key == key));
        if (report is null)
        {
            throw new CustomReportNotFoundException(key);
        }

        await ValidateUniqueReportIdAsync(dto.Id, report.Id, cancellationToken);
        report.ReportId = dto.Id.Trim();
        report.Name = dto.Name.Trim();
        report.CategoryScope = NormalizeCategoryScope(dto.CategoryScope);
        report.CategoryColumnHeader = dto.CategoryColumnHeader.Trim();
        report.DefaultDepth = dto.DefaultDepth;
        report.HasMonthColumns = dto.HasMonthColumns;
        report.IncludesUncategorized = dto.IncludesUncategorized;
        report.SortDescending = dto.SortDescending;
        report.ModifiedAt = timeProvider.GetUtcNow();

        dataProvider.UpdateRange([report]);
        await dataProvider.SaveChangesAsync(cancellationToken);
        return ToDefinitionDto(report);
    }

    /// <summary>
    /// Permanently deletes a custom report definition from the current tenant.
    /// </summary>
    public async Task DeleteCustomReportAsync(
        Guid key,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var report = await dataProvider.SingleOrDefaultAsync(
            dataProvider.Get<CustomReport>().Where(item =>
                item.TenantId == tenantProvider.CurrentTenant.Id && item.Key == key));
        if (report is null)
        {
            throw new CustomReportNotFoundException(key);
        }

        dataProvider.Remove(report);
        await dataProvider.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Gets the current tenant's transaction years plus the current UTC year as the default.
    /// </summary>
    /// <returns>Unique calendar years sorted newest first, always including the default year.</returns>
    public async Task<ReportYearsDto> GetAvailableYearsAsync()
    {
        var currentYear = timeProvider.GetUtcNow().Year;
        var query = dataProvider.Get<Transaction>()
            .Where(transaction => transaction.TenantId == tenantProvider.CurrentTenant.Id)
            .Select(transaction => transaction.Date.Year)
            .Distinct();

        var transactionYears = await dataProvider.ToListAsync(query);
        var firstTransactionYear = transactionYears.Count == 0 ? (int?)null : transactionYears.Min();
        var lastTransactionYear = transactionYears.Count == 0 ? (int?)null : transactionYears.Max();
        var years = transactionYears
            .Append(currentYear)
            .Distinct()
            .OrderDescending()
            .ToArray();

        return new ReportYearsDto(years, currentYear, firstTransactionYear, lastTransactionYear);
    }

    /// <summary>
    /// Gets the current tenant's report data for a calendar year with optional display overrides.
    /// </summary>
    /// <param name="reportId">Stable ID of a built-in report.</param>
    /// <param name="year">Calendar year, or the current UTC year when omitted.</param>
    /// <param name="displayDepth">Category levels below the report filter root, or the definition default when omitted.</param>
    /// <param name="showMonths">Whether monthly amounts are included, or the definition default when omitted.</param>
    /// <param name="periodMode">Annual, monthly, or inclusive multi-year period granularity.</param>
    /// <param name="startYear">Inclusive first year for a multi-year report.</param>
    /// <param name="endYear">Inclusive last year for a multi-year report.</param>
    /// <exception cref="KeyNotFoundException">The report ID is not in the built-in catalog.</exception>
    /// <exception cref="ValidationException">The year or display depth is outside the supported range.</exception>
    public async Task<ReportResultDto> GetReportAsync(
        string reportId,
        int? year = null,
        int? displayDepth = null,
        bool? showMonths = null,
        ReportPeriodMode? periodMode = null,
        int? startYear = null,
        int? endYear = null)
    {
        var definition = await FindDefinitionAsync(reportId);
        return await GetReportFromDefinitionAsync(
            definition,
            year,
            displayDepth,
            showMonths,
            periodMode,
            startYear,
            endYear);
    }

    private async Task<ReportResultDto> GetReportFromDefinitionAsync(
        ReportDefinition definition,
        int? year,
        int? displayDepth,
        bool? showMonths,
        ReportPeriodMode? periodMode,
        int? startYear,
        int? endYear)
    {
        ValidateDisplayDepth(displayDepth);
        var effectiveDepth = displayDepth ?? definition.DefaultDepth;
        var effectivePeriodMode = ResolvePeriodMode(definition, showMonths, periodMode);
        ValidatePeriodArguments(effectivePeriodMode, showMonths, startYear, endYear);

        if (effectivePeriodMode == ReportPeriodMode.MultiYear)
        {
            var (effectiveStartYear, effectiveEndYear) =
                await ResolveMultiYearRangeAsync(startYear, endYear);
            var rangeSplits = await GetSplitAmountsAsync(effectiveStartYear, effectiveEndYear);
            var rangeReport = BuildMultiYearReport(
                definition,
                effectiveDepth,
                effectiveStartYear,
                effectiveEndYear,
                rangeSplits);
            return RoundReportAmountsForDisplay(rangeReport);
        }

        var reportYear = ResolveReportYear(year);
        var effectiveShowMonths = effectivePeriodMode == ReportPeriodMode.Months;
        var splits = await GetSplitAmountsAsync(reportYear);
        var exactReport = BuildReport(
            definition,
            reportYear,
            effectiveDepth,
            effectiveShowMonths,
            splits);
        return RoundReportAmountsForDisplay(exactReport);
    }

    /// <summary>
    /// Gets the current tenant's annual financial summary.
    /// </summary>
    /// <param name="year">Calendar year, or the current UTC year when omitted.</param>
    /// <returns>Report-backed and calculated annual summary sections.</returns>
    /// <exception cref="ValidationException">The year is outside the supported calendar range.</exception>
    public async Task<ReportSummaryResultDto> GetSummaryAsync(int? year = null)
    {
        var reportYear = ResolveReportYear(year);
        var splits = await GetSplitAmountsAsync(reportYear);

        var income = BuildReport(FindDefinition("income"), reportYear, 1, false, splits);
        var taxes = BuildReport(FindDefinition("taxes"), reportYear, 1, false, splits);
        var expenses = BuildReport(FindDefinition("expenses"), reportYear, 1, false, splits);
        var savings = BuildReport(FindDefinition("savings"), reportYear, 1, false, splits);

        var netIncomeTotal = income.Totals.AnnualTotal + taxes.Totals.AnnualTotal;
        var netIncome = BuildCalculatedReport(
            "net-income",
            "Net Income",
            reportYear,
            [
                ("Income", income.Totals.AnnualTotal),
                ("Taxes", taxes.Totals.AnnualTotal)
            ],
            income.Totals.AnnualTotal);

        var netSavings = BuildCalculatedReport(
            "net-savings",
            "Net Savings",
            reportYear,
            [
                ("Net Income", netIncomeTotal),
                ("Expenses", expenses.Totals.AnnualTotal)
            ],
            netIncomeTotal);

        var leftSections = new List<ReportSummarySectionDto>
        {
            BuildSummarySection("income", "Income", "income-detail", false, "% Total", income)
        };
        if (taxes.Rows.Count > 0)
        {
            leftSections.Add(
                BuildSummarySection("taxes", "Taxes", "taxes-detail", false, "% Total", taxes));
            leftSections.Add(
                BuildSummarySection("net-income", "Net Income", null, true, "% of Income", netIncome));
        }

        var rightSections = new List<ReportSummarySectionDto>
        {
            BuildSummarySection("expenses", "Expenses", "expenses-detail", false, "% Total", expenses)
        };
        if (savings.Rows.Count > 0)
        {
            rightSections.Add(
                BuildSummarySection("savings", "Savings", "savings-detail", false, "% Total", savings));
        }
        rightSections.Add(
            BuildSummarySection("net-savings", "Net Savings", null, true, "% of Net Income", netSavings));

        var displayedLeftSections = leftSections
            .Select(section => section with { Report = RoundReportAmountsForDisplay(section.Report) })
            .ToArray();
        var displayedRightSections = rightSections
            .Select(section => section with { Report = RoundReportAmountsForDisplay(section.Report) })
            .ToArray();

        return new ReportSummaryResultDto(reportYear, displayedLeftSections, displayedRightSections);
    }

    /// <summary>
    /// Rounds all emitted report amount fields to the nearest whole number without changing
    /// report metadata or percentage ratios.
    /// </summary>
    /// <param name="report">Exact report data before display presentation.</param>
    /// <returns>A report with whole-number monetary values and unchanged percentage ratios.</returns>
    private static ReportResultDto RoundReportAmountsForDisplay(ReportResultDto report)
    {
        var rows = report.Rows
            .Select(row => row with
            {
                MonthlyAmounts = row.MonthlyAmounts?.Select(RoundReportAmountForDisplay).ToArray(),
                YearlyAmounts = row.YearlyAmounts?.Select(RoundReportAmountForDisplay).ToArray(),
                AnnualTotal = RoundReportAmountForDisplay(row.AnnualTotal)
            })
            .ToArray();
        var totals = report.Totals with
        {
            MonthlyAmounts = report.Totals.MonthlyAmounts?
                .Select(RoundReportAmountForDisplay)
                .ToArray(),
            YearlyAmounts = report.Totals.YearlyAmounts?
                .Select(RoundReportAmountForDisplay)
                .ToArray(),
            AnnualTotal = RoundReportAmountForDisplay(report.Totals.AnnualTotal)
        };

        return report with
        {
            Rows = rows,
            Totals = totals
        };
    }

    private static decimal RoundReportAmountForDisplay(decimal amount)
        => decimal.Round(amount, 0, MidpointRounding.AwayFromZero);

    private ReportDefinition FindDefinition(string reportId)
    {
        var definition = Definitions.FirstOrDefault(item =>
            string.Equals(item.Id, reportId, StringComparison.Ordinal));
        if (definition is null)
        {
            throw new KeyNotFoundException($"Report with ID '{reportId}' was not found.");
        }

        return definition;
    }

    private async Task<ReportDefinition> FindDefinitionAsync(string reportId)
    {
        var builtIn = Definitions.FirstOrDefault(item =>
            string.Equals(item.Id, reportId, StringComparison.Ordinal));
        if (builtIn is not null)
        {
            return builtIn;
        }

        var custom = await dataProvider.SingleOrDefaultAsync(
            dataProvider.Get<CustomReport>().Where(item =>
                item.TenantId == tenantProvider.CurrentTenant.Id
                && item.ReportId == reportId));
        if (custom is null)
        {
            throw new CustomReportNotFoundException(reportId);
        }

        return ToReportDefinition(custom);
    }

    private static ReportDefinition ToReportDefinition(
        CustomReport report)
        => ToReportDefinition(new CustomReportDefinitionEditDto(
            report.ReportId,
            report.Name,
            report.CategoryScope,
            report.CategoryColumnHeader,
            report.DefaultDepth,
            report.HasMonthColumns,
            report.IncludesUncategorized,
            report.SortDescending),
            report.ReportId);

    private static ReportDefinition ToReportDefinition(
        CustomReportDefinitionEditDto dto,
        string reportId)
    {
        var scope = NormalizeCategoryScope(dto.CategoryScope);
        return scope switch
        {
            "*" => new ReportDefinition(
                reportId,
                dto.Name,
                null,
                dto.CategoryColumnHeader,
                dto.DefaultDepth,
                dto.HasMonthColumns,
                dto.IncludesUncategorized,
                ReportCategoryFilter.All,
                dto.SortDescending,
                null),
            "Expenses" => new ReportDefinition(
                reportId,
                dto.Name,
                null,
                dto.CategoryColumnHeader,
                dto.DefaultDepth,
                dto.HasMonthColumns,
                dto.IncludesUncategorized,
                ReportCategoryFilter.Expenses,
                dto.SortDescending,
                "Expenses"),
            _ => new ReportDefinition(
                reportId,
                dto.Name,
                scope,
                dto.CategoryColumnHeader,
                dto.DefaultDepth,
                dto.HasMonthColumns,
                dto.IncludesUncategorized,
                ReportCategoryFilter.Root,
                dto.SortDescending,
                $"^{scope}")
        };
    }

    private static ReportDefinitionDto ToDefinitionDto(CustomReport report)
        => new(
            report.ReportId,
            report.Name,
            report.DefaultDepth,
            report.HasMonthColumns,
            report.IncludesUncategorized,
            !report.SortDescending,
            true,
            report.Key,
            report.CategoryScope,
            report.CategoryColumnHeader,
            report.SortDescending);

    private static string NormalizeCategoryScope(string? categoryScope)
    {
        var trimmed = categoryScope?.Trim() ?? string.Empty;
        if (string.Equals(trimmed, "*", StringComparison.Ordinal))
        {
            return "*";
        }
        if (string.Equals(trimmed, "Expenses", StringComparison.OrdinalIgnoreCase))
        {
            return "Expenses";
        }

        return CategoryHelper.SanitizeCategory(trimmed);
    }

    private static void ValidateCustomReport(CustomReportDefinitionEditDto dto)
    {
        var validation = new CustomReportDefinitionEditDtoValidator().Validate(dto);
        if (validation.IsValid)
        {
            var scope = NormalizeCategoryScope(dto.CategoryScope);
            if (scope.Length == 0)
            {
                throw new ValidationException("CategoryScope", "Category scope is required.");
            }
            return;
        }

        var first = validation.Errors[0];
        throw new ValidationException(first.PropertyName, first.ErrorMessage);
    }

    private async Task ValidateUniqueReportIdAsync(
        string reportId,
        int? excludingEntityId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = reportId.Trim();
        var existing = await dataProvider.SingleOrDefaultAsync(
            dataProvider.Get<CustomReport>().Where(item =>
                item.TenantId == tenantProvider.CurrentTenant.Id
                && item.ReportId == normalized));
        if (existing is not null && (!excludingEntityId.HasValue || existing.Id != excludingEntityId.Value))
        {
            throw new ValidationException("Id", $"A custom report with ID '{normalized}' already exists.");
        }
    }

    private int ResolveReportYear(int? year)
    {
        var reportYear = year ?? timeProvider.GetUtcNow().Year;
        return reportYear;
    }

    private static ReportPeriodMode ResolvePeriodMode(
        ReportDefinition definition,
        bool? showMonths,
        ReportPeriodMode? periodMode)
    {
        if (periodMode is not null)
        {
            return periodMode.Value;
        }

        if (showMonths is not null)
        {
            return showMonths.Value ? ReportPeriodMode.Months : ReportPeriodMode.Annual;
        }

        return definition.HasMonthColumns
            ? ReportPeriodMode.Months
            : ReportPeriodMode.Annual;
    }

    private static void ValidatePeriodArguments(
        ReportPeriodMode periodMode,
        bool? showMonths,
        int? startYear,
        int? endYear)
    {
        if (showMonths is not null)
        {
            var consistent = periodMode switch
            {
                ReportPeriodMode.Months => showMonths.Value,
                ReportPeriodMode.Annual => !showMonths.Value,
                _ => true
            };
            if (!consistent)
            {
                throw new ValidationException("showMonths", "showMonths conflicts with periodMode.");
            }
        }

        if (periodMode == ReportPeriodMode.MultiYear)
        {
            ValidateCalendarYear(startYear, "startYear");
            ValidateCalendarYear(endYear, "endYear");
            return;
        }

        if (startYear is not null)
        {
            throw new ValidationException("startYear", "Start year is only valid for multi-year reports.");
        }
        if (endYear is not null)
        {
            throw new ValidationException("endYear", "End year is only valid for multi-year reports.");
        }
    }

    private async Task<(int StartYear, int EndYear)> ResolveMultiYearRangeAsync(
        int? startYear,
        int? endYear)
    {
        if (startYear is not null && endYear is not null)
        {
            return ValidateAndReturnRange(startYear.Value, endYear.Value);
        }

        var knownBounds = await GetTransactionYearBoundsAsync();
        var effectiveStart = startYear ?? knownBounds.StartYear;
        var effectiveEnd = endYear ?? knownBounds.EndYear;
        return ValidateAndReturnRange(effectiveStart, effectiveEnd);
    }

    private async Task<(int StartYear, int EndYear)> GetTransactionYearBoundsAsync()
    {
        var query = dataProvider.Get<Transaction>()
            .Where(transaction => transaction.TenantId == tenantProvider.CurrentTenant.Id)
            .Select(transaction => transaction.Date.Year)
            .Distinct();
        var transactionYears = await dataProvider.ToListAsync(query);
        if (transactionYears.Count == 0)
        {
            var currentYear = timeProvider.GetUtcNow().Year;
            return (currentYear, currentYear);
        }

        return (transactionYears.Min(), transactionYears.Max());
    }

    private static (int StartYear, int EndYear) ValidateAndReturnRange(
        int startYear,
        int endYear)
    {
        if (endYear < startYear)
        {
            throw new ValidationException(
                "endYear",
                "End year must be greater than or equal to start year.");
        }

        return (startYear, endYear);
    }

    private static void ValidateCalendarYear(int? year, string parameterName)
    {
        if (year is < 1 or > 9999)
        {
            throw new ValidationException(parameterName, "Year must be between 1 and 9999.");
        }
    }

    private static void ValidateDisplayDepth(int? displayDepth)
    {
        if (displayDepth is < 1)
        {
            throw new ValidationException("displayDepth", "Display depth must be at least 1.");
        }
    }

    /// <summary>
    /// Loads split amounts grouped by exact category and month for one tenant and calendar year.
    /// </summary>
    /// <param name="year">Calendar year to query.</param>
    /// <returns>The materialized tenant-scoped split totals.</returns>
    /// <exception cref="ValidationException">The year is outside the supported calendar range.</exception>
    private async Task<List<ReportSplitAmount>> GetSplitAmountsAsync(int year)
    {
        if (year < DateOnly.MinValue.Year || year > DateOnly.MaxValue.Year)
        {
            throw new ValidationException(nameof(year), "Year must be between 1 and 9999.");
        }

        return await GetSplitAmountsAsync(year, year);
    }

    private async Task<List<ReportSplitAmount>> GetSplitAmountsAsync(int startYear, int endYear)
    {
        ValidateCalendarYear(startYear, "startYear");
        ValidateCalendarYear(endYear, "endYear");
        if (endYear < startYear)
        {
            throw new ValidationException(
                "endYear",
                "End year must be greater than or equal to start year.");
        }

        var startDate = new DateOnly(startYear, 1, 1);
        var endDate = new DateOnly(endYear, 12, 31);
        return await dataProvider.ToListNoTrackingAsync(BuildSplitQuery(startDate, endDate));
    }

    private IQueryable<ReportSplitAmount> BuildSplitQuery(DateOnly startDate, DateOnly endDate)
    {
        return dataProvider.Get<Transaction>()
            .Where(transaction =>
                transaction.TenantId == tenantProvider.CurrentTenant.Id
                && transaction.Date >= startDate
                && transaction.Date <= endDate)
            .SelectMany(transaction => transaction.Splits.Select(split =>
                new
                {
                    split.Category,
                    Year = transaction.Date.Year,
                    Month = transaction.Date.Month,
                    split.Amount
                }))
            .GroupBy(split => new { split.Category, split.Year, split.Month })
            .Select(group => new ReportSplitAmount(
                group.Key.Category,
                group.Key.Year,
                group.Key.Month,
                group.Sum(split => split.Amount)));
    }

    /// <summary>
    /// Filters queried split totals, builds the visible category tree, and creates the response.
    /// The report grand total is calculated from exact categories before roll-ups so parent and
    /// child rows can never cause the same amount to be counted more than once.
    /// </summary>
    /// <param name="definition">Catalog settings that determine filtering and display defaults.</param>
    /// <param name="year">Calendar year represented by the result.</param>
    /// <param name="displayDepth">Effective number of category levels to emit.</param>
    /// <param name="showMonths">Whether monthly amounts are emitted.</param>
    /// <param name="splits">Database-aggregated split amounts grouped by category and month.</param>
    /// <returns>The report rows and independently calculated month and annual totals.</returns>
    private static ReportResultDto BuildReport(
        ReportDefinition definition,
        int year,
        int displayDepth,
        bool showMonths,
        IEnumerable<ReportSplitAmount> splits)
    {
        var matchingSplits = splits
            .Where(split => IsIncluded(definition, split.Category))
            .ToArray();

        var exactCategoryAmounts = matchingSplits
            .GroupBy(split => split.Category, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, SumMonths, StringComparer.Ordinal);

        var grandTotals = new decimal[12];
        foreach (var amounts in exactCategoryAmounts.Values)
        {
            AddAmounts(grandTotals, amounts);
        }

        var grandTotal = grandTotals.Sum();
        var roots = BuildCategoryTree(definition, exactCategoryAmounts);
        var rows = BuildRows(definition, displayDepth, showMonths, grandTotal, roots);

        return new ReportResultDto(
            definition.Id,
            definition.Name,
            definition.CategoryRoot,
            definition.CategoryColumnHeader,
            year,
            displayDepth,
            showMonths,
            rows,
            new ReportTotalsDto(
                showMonths ? grandTotals : null,
                null,
                grandTotal,
                grandTotal == 0 ? null : 1),
            definition.TransactionCategoryFilter,
            showMonths ? ReportPeriodMode.Months : ReportPeriodMode.Annual,
            InvertChartValues: !definition.SortDescending);
    }

    private static ReportResultDto BuildMultiYearReport(
        ReportDefinition definition,
        int displayDepth,
        int startYear,
        int endYear,
        IEnumerable<ReportSplitAmount> splits)
    {
        var matchingSplits = splits
            .Where(split => IsIncluded(definition, split.Category))
            .ToArray();
        var yearColumns = Enumerable.Range(startYear, endYear - startYear + 1).ToArray();
        var yearIndex = yearColumns
            .Select((year, index) => (Year: year, Index: index))
            .ToDictionary(item => item.Year, item => item.Index);

        var exactCategoryAmounts = new Dictionary<string, decimal[]>(
            StringComparer.Ordinal);
        foreach (var split in matchingSplits)
        {
            if (!yearIndex.TryGetValue(split.Year, out var index))
            {
                continue;
            }

            if (!exactCategoryAmounts.TryGetValue(split.Category, out var amounts))
            {
                amounts = new decimal[yearColumns.Length];
                exactCategoryAmounts.Add(split.Category, amounts);
            }
            amounts[index] += split.Amount;
        }

        var grandTotals = new decimal[yearColumns.Length];
        foreach (var amounts in exactCategoryAmounts.Values)
        {
            AddAmounts(grandTotals, amounts);
        }

        var grandTotal = grandTotals.Sum();
        var roots = BuildMultiYearCategoryTree(definition, exactCategoryAmounts, yearColumns.Length);
        var rows = BuildMultiYearRows(
            definition,
            displayDepth,
            grandTotal,
            roots);

        return new ReportResultDto(
            definition.Id,
            definition.Name,
            definition.CategoryRoot,
            definition.CategoryColumnHeader,
            endYear,
            displayDepth,
            false,
            rows,
            new ReportTotalsDto(
                null,
                grandTotals,
                grandTotal,
                grandTotal == 0 ? null : 1),
            definition.TransactionCategoryFilter,
            ReportPeriodMode.MultiYear,
            startYear,
            endYear,
            yearColumns,
            !definition.SortDescending);
    }

    private static List<MultiYearCategoryNode> BuildMultiYearCategoryTree(
        ReportDefinition definition,
        IReadOnlyDictionary<string, decimal[]> exactCategoryAmounts,
        int yearCount)
    {
        var roots = new List<MultiYearCategoryNode>();
        foreach (var (category, amounts) in exactCategoryAmounts)
        {
            AddMultiYearCategoryAmounts(definition, roots, category, amounts, yearCount);
        }

        foreach (var root in roots)
        {
            CalculateMultiYearTotals(root);
        }

        return roots;
    }

    private static void AddMultiYearCategoryAmounts(
        ReportDefinition definition,
        ICollection<MultiYearCategoryNode> roots,
        string category,
        decimal[] amounts,
        int yearCount)
    {
        if (category.Length == 0)
        {
            var uncategorized = new MultiYearCategoryNode(
                "Uncategorized",
                "Uncategorized",
                yearCount);
            AddAmounts(uncategorized.DirectAmounts, amounts);
            roots.Add(uncategorized);
            return;
        }

        var segments = category.Split(':');
        var firstDisplayedSegment = definition.CategoryRoot is null ? 0 : 1;
        if (firstDisplayedSegment == segments.Length)
        {
            return;
        }

        var nodes = (ICollection<MultiYearCategoryNode>)roots;
        MultiYearCategoryNode? node = null;
        for (var index = firstDisplayedSegment; index < segments.Length; index++)
        {
            var segment = segments[index];
            var path = string.Join(":", segments.Take(index + 1));
            node = FindOrCreateMultiYearNode(nodes, segment, path, yearCount);
            nodes = node.Children;
        }

        AddAmounts(node!.DirectAmounts, amounts);
    }

    private static MultiYearCategoryNode FindOrCreateMultiYearNode(
        ICollection<MultiYearCategoryNode> nodes,
        string name,
        string path,
        int yearCount)
    {
        var node = nodes.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, name, StringComparison.Ordinal));
        if (node is not null)
        {
            return node;
        }

        node = new MultiYearCategoryNode(name, path, yearCount);
        nodes.Add(node);
        return node;
    }

    private static void CalculateMultiYearTotals(MultiYearCategoryNode node)
    {
        AddAmounts(node.TotalAmounts, node.DirectAmounts);
        foreach (var child in node.Children)
        {
            CalculateMultiYearTotals(child);
            AddAmounts(node.TotalAmounts, child.TotalAmounts);
        }
        node.AnnualTotal = node.TotalAmounts.Sum();
    }

    private static List<ReportRowDto> BuildMultiYearRows(
        ReportDefinition definition,
        int displayDepth,
        decimal grandTotal,
        IReadOnlyCollection<MultiYearCategoryNode> roots)
    {
        var rows = new List<ReportRowDto>();
        foreach (var root in OrderMultiYearSiblings(roots, definition))
        {
            AppendMultiYearRows(
                root,
                1,
                definition,
                displayDepth,
                grandTotal,
                rows);
        }
        return rows;
    }

    private static void AppendMultiYearRows(
        MultiYearCategoryNode node,
        int depth,
        ReportDefinition definition,
        int displayDepth,
        decimal grandTotal,
        ICollection<ReportRowDto> rows)
    {
        rows.Add(new ReportRowDto(
            node.Path,
            node.Name,
            depth,
            depth < displayDepth && node.Children.Count > 0,
            null,
            node.TotalAmounts,
            node.AnnualTotal,
            grandTotal == 0 ? null : node.AnnualTotal / grandTotal));

        if (depth >= displayDepth)
        {
            return;
        }

        foreach (var child in OrderMultiYearSiblings(node.Children, definition))
        {
            AppendMultiYearRows(
                child,
                depth + 1,
                definition,
                displayDepth,
                grandTotal,
                rows);
        }
    }

    private static IOrderedEnumerable<MultiYearCategoryNode> OrderMultiYearSiblings(
        IEnumerable<MultiYearCategoryNode> nodes,
        ReportDefinition definition)
        => (definition.SortDescending
                ? nodes.OrderByDescending(node => node.AnnualTotal)
                : nodes.OrderBy(node => node.AnnualTotal))
            .ThenBy(node => node.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(node => node.Name, StringComparer.Ordinal);

    private static ReportSummarySectionDto BuildSummarySection(
        string id,
        string name,
        string? detailReportId,
        bool isCalculated,
        string percentageLabel,
        ReportResultDto report)
        => new(id, name, detailReportId, isCalculated, percentageLabel, report);

    /// <summary>
    /// Builds a report-shaped calculation table using signed source totals and one denominator.
    /// </summary>
    private static ReportResultDto BuildCalculatedReport(
        string id,
        string name,
        int year,
        IReadOnlyList<(string Name, decimal Total)> sourceTotals,
        decimal denominator)
    {
        var total = sourceTotals.Sum(source => source.Total);
        var rows = sourceTotals
            .Select(source => new ReportRowDto(
                source.Name,
                source.Name,
                1,
                false,
                null,
                null,
                source.Total,
                denominator == 0 ? null : source.Total / denominator))
            .ToArray();

        return new ReportResultDto(
            id,
            name,
            null,
            name,
            year,
            1,
            false,
            rows,
            new ReportTotalsDto(
                null,
                null,
                total,
                denominator == 0 ? null : total / denominator),
            null,
            ReportPeriodMode.Annual);
    }

    /// <summary>
    /// Applies a report's category-family rule to an exact category path.
    /// Only the first segment determines reserved-family membership; matching a family name
    /// does not match longer names such as <c>IncomeTax</c>.
    /// </summary>
    /// <param name="definition">The report filter and uncategorized setting.</param>
    /// <param name="category">The exact category path, or an empty string for uncategorized.</param>
    /// <returns><see langword="true"/> when the split belongs in the report.</returns>
    private static bool IsIncluded(ReportDefinition definition, string category)
    {
        if (category.Length == 0)
        {
            return definition.IncludesUncategorized;
        }

        if (definition.CategoryFilter == ReportCategoryFilter.All)
        {
            return true;
        }

        var separatorIndex = category.IndexOf(':');
        var topLevel = separatorIndex < 0 ? category : category[..separatorIndex];
        if (definition.CategoryFilter == ReportCategoryFilter.Expenses)
        {
            return !ReservedTopLevelCategories.Contains(topLevel);
        }

        return string.Equals(topLevel, definition.CategoryRoot, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly HashSet<string> ReservedTopLevelCategories =
        new(StringComparer.OrdinalIgnoreCase) { "Income", "Taxes", "Savings", "Transfer" };

    /// <summary>
    /// Creates a January-to-December amount vector from grouped split amounts.
    /// </summary>
    /// <param name="splits">Amounts for one exact category, potentially across all twelve months.</param>
    /// <returns>A twelve-element array whose index zero represents January.</returns>
    private static decimal[] SumMonths(IEnumerable<ReportSplitAmount> splits)
    {
        var amounts = new decimal[12];
        foreach (var split in splits)
        {
            amounts[split.Month - 1] += split.Amount;
        }

        return amounts;
    }

    private static List<CategoryNode> BuildCategoryTree(
        ReportDefinition definition,
        IReadOnlyDictionary<string, decimal[]> exactCategoryAmounts)
    {
        var roots = new List<CategoryNode>();
        foreach (var (category, amounts) in exactCategoryAmounts)
        {
            AddCategoryAmounts(definition, roots, category, amounts);
        }

        foreach (var root in roots)
        {
            CalculateTotals(root);
        }

        return roots;
    }

    private static void AddCategoryAmounts(
        ReportDefinition definition,
        ICollection<CategoryNode> roots,
        string category,
        decimal[] amounts)
    {
        if (category.Length == 0)
        {
            var uncategorized = new CategoryNode("Uncategorized", "Uncategorized");
            AddAmounts(uncategorized.DirectAmounts, amounts);
            roots.Add(uncategorized);
            return;
        }

        var segments = category.Split(':');
        var firstDisplayedSegment = definition.CategoryRoot is null ? 0 : 1;
        if (firstDisplayedSegment == segments.Length)
        {
            return;
        }

        var nodes = (ICollection<CategoryNode>)roots;
        CategoryNode? node = null;
        for (var index = firstDisplayedSegment; index < segments.Length; index++)
        {
            var segment = segments[index];
            var path = string.Join(":", segments.Take(index + 1));
            node = FindOrCreateNode(nodes, segment, path);
            nodes = node.Children;
        }

        AddAmounts(node!.DirectAmounts, amounts);
    }

    private static CategoryNode FindOrCreateNode(
        ICollection<CategoryNode> nodes,
        string name,
        string path)
    {
        var node = nodes.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, name, StringComparison.Ordinal));
        if (node is not null)
        {
            return node;
        }

        node = new CategoryNode(name, path);
        nodes.Add(node);
        return node;
    }

    private static List<ReportRowDto> BuildRows(
        ReportDefinition definition,
        int displayDepth,
        bool showMonths,
        decimal grandTotal,
        IReadOnlyCollection<CategoryNode> roots)
    {
        var rows = new List<ReportRowDto>();
        foreach (var root in OrderSiblings(roots, definition))
        {
            AppendRows(root, 1, definition, displayDepth, showMonths, grandTotal, rows);
        }

        return rows;
    }

    /// <summary>
    /// Adds one January-to-December amount vector into another vector in place.
    /// </summary>
    /// <param name="target">The vector to update.</param>
    /// <param name="amounts">The vector to add, aligned by calendar month.</param>
    private static void AddAmounts(decimal[] target, decimal[] amounts)
    {
        for (var month = 0; month < target.Length; month++)
        {
            target[month] += amounts[month];
        }
    }

    /// <summary>
    /// Emits a category subtotal before its descendants in depth-first order.
    /// The row amount includes direct amounts and every descendant, while the separate report
    /// total remains based on exact categories. Descendants below the display depth are not
    /// emitted, but their values are included in the precomputed totals.
    /// </summary>
    /// <param name="node">Category node to emit and traverse.</param>
    /// <param name="depth">Displayed depth, with report-level categories at depth one.</param>
    /// <param name="definition">Report settings that control category ordering.</param>
    /// <param name="displayDepth">Effective number of category levels to emit.</param>
    /// <param name="showMonths">Whether monthly amounts are emitted.</param>
    /// <param name="grandTotal">Exact-category report total used as the percentage denominator.</param>
    /// <param name="rows">Output collection receiving rows in depth-first order.</param>
    private static void AppendRows(
        CategoryNode node,
        int depth,
        ReportDefinition definition,
        int displayDepth,
        bool showMonths,
        decimal grandTotal,
        ICollection<ReportRowDto> rows)
    {
        rows.Add(new ReportRowDto(
            node.Path,
            node.Name,
            depth,
            depth < displayDepth && node.Children.Count > 0,
            showMonths ? node.TotalAmounts : null,
            null,
            node.AnnualTotal,
            grandTotal == 0 ? null : node.AnnualTotal / grandTotal));

        if (depth >= displayDepth)
        {
            return;
        }

        foreach (var child in OrderSiblings(node.Children, definition))
        {
            AppendRows(child, depth + 1, definition, displayDepth, showMonths, grandTotal, rows);
        }
    }

    /// <summary>
    /// Calculates monthly and annual roll-ups bottom-up before sibling ordering.
    /// Each child contributes once, including descendants hidden by the display depth.
    /// </summary>
    /// <param name="node">Node whose totals and descendant totals are calculated.</param>
    private static void CalculateTotals(CategoryNode node)
    {
        AddAmounts(node.TotalAmounts, node.DirectAmounts);
        foreach (var child in node.Children)
        {
            CalculateTotals(child);
            AddAmounts(node.TotalAmounts, child.TotalAmounts);
        }

        node.AnnualTotal = node.TotalAmounts.Sum();
    }

    /// <summary>
    /// Orders siblings by signed annual roll-up in the report's direction, breaking equal totals
    /// by case-insensitive category name and then ordinal name for deterministic results.
    /// </summary>
    /// <param name="nodes">Sibling nodes to sort.</param>
    /// <param name="definition">Report settings that select the amount sort direction.</param>
    /// <returns>Nodes in deterministic display order.</returns>
    private static IOrderedEnumerable<CategoryNode> OrderSiblings(
        IEnumerable<CategoryNode> nodes,
        ReportDefinition definition)
        => (definition.SortDescending
                ? nodes.OrderByDescending(node => node.AnnualTotal)
                : nodes.OrderBy(node => node.AnnualTotal))
            .ThenBy(node => node.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(node => node.Name, StringComparer.Ordinal);

    /// <summary>
    /// In-memory category node retaining direct amounts and precomputed descendant roll-ups
    /// so row rendering and sibling sorting use the same totals.
    /// </summary>
    private sealed class CategoryNode(string name, string path)
    {
        public string Name { get; } = name;
        public string Path { get; } = path;
        public decimal[] DirectAmounts { get; } = new decimal[12];
        public decimal[] TotalAmounts { get; } = new decimal[12];
        public decimal AnnualTotal { get; set; }
        public List<CategoryNode> Children { get; } = [];
    }

    /// <summary>
    /// In-memory category node retaining direct and descendant totals across an
    /// inclusive year range.
    /// </summary>
    private sealed class MultiYearCategoryNode(
        string name,
        string path,
        int yearCount)
    {
        public string Name { get; } = name;
        public string Path { get; } = path;
        public decimal[] DirectAmounts { get; } = new decimal[yearCount];
        public decimal[] TotalAmounts { get; } = new decimal[yearCount];
        public decimal AnnualTotal { get; set; }
        public List<MultiYearCategoryNode> Children { get; } = [];
    }

    /// <summary>
    /// Internal catalog configuration separating category selection from table presentation.
    /// </summary>
    private sealed record ReportDefinition(
        string Id,
        string Name,
        string? CategoryRoot,
        string CategoryColumnHeader,
        int DefaultDepth,
        bool HasMonthColumns,
        bool IncludesUncategorized,
        ReportCategoryFilter CategoryFilter = ReportCategoryFilter.Root,
        bool SortDescending = false,
        string? TransactionCategoryFilter = null);

    /// <summary>
    /// Describes the built-in category-selection rule independently of display settings.
    /// </summary>
    private enum ReportCategoryFilter
    {
        Root,
        Expenses,
        All
    }
}
