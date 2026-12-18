using DotNetNuxt.Abstractions;
using YoFi.V3.Application.Dto;
using YoFi.V3.Entities.Exceptions;
using YoFi.V3.Entities.Models;
using YoFi.V3.Entities.Tenancy.Providers;

namespace YoFi.V3.Application.Features;

/// <summary>
/// A split amount grouped by exact category and calendar month after the tenant/year query.
/// </summary>
internal sealed record ReportSplitAmount(string Category, int Month, decimal Amount);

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
                definition.IncludesUncategorized))
            .ToArray();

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
        var years = transactionYears
            .Append(currentYear)
            .Distinct()
            .OrderDescending()
            .ToArray();

        return new ReportYearsDto(years, currentYear);
    }

    /// <summary>
    /// Gets the current tenant's report data for a calendar year with optional display overrides.
    /// </summary>
    /// <param name="reportId">Stable ID of a built-in report.</param>
    /// <param name="year">Calendar year, or the current UTC year when omitted.</param>
    /// <param name="displayDepth">Category levels below the report filter root, or the definition default when omitted.</param>
    /// <param name="showMonths">Whether monthly amounts are included, or the definition default when omitted.</param>
    /// <exception cref="KeyNotFoundException">The report ID is not in the built-in catalog.</exception>
    /// <exception cref="ValidationException">The year or display depth is outside the supported range.</exception>
    public async Task<ReportResultDto> GetReportAsync(
        string reportId,
        int? year = null,
        int? displayDepth = null,
        bool? showMonths = null)
    {
        var definition = FindDefinition(reportId);
        var reportYear = ResolveReportYear(year);
        ValidateDisplayDepth(displayDepth);
        var effectiveDepth = displayDepth ?? definition.DefaultDepth;
        var effectiveShowMonths = showMonths ?? definition.HasMonthColumns;

        var splits = await GetSplitAmountsAsync(reportYear);
        var exactReport = BuildReport(definition, reportYear, effectiveDepth, effectiveShowMonths, splits);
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
                AnnualTotal = RoundReportAmountForDisplay(row.AnnualTotal)
            })
            .ToArray();
        var totals = report.Totals with
        {
            MonthlyAmounts = report.Totals.MonthlyAmounts?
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

    private int ResolveReportYear(int? year)
    {
        var reportYear = year ?? timeProvider.GetUtcNow().Year;
        return reportYear;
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

        var startDate = new DateOnly(year, 1, 1);
        var endDate = new DateOnly(year, 12, 31);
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
                new { split.Category, Month = transaction.Date.Month, split.Amount }))
            .GroupBy(split => new { split.Category, split.Month })
            .Select(group => new ReportSplitAmount(
                group.Key.Category,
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
                grandTotal,
                grandTotal == 0 ? null : 1),
            definition.TransactionCategoryFilter);
    }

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
                total,
                denominator == 0 ? null : total / denominator),
            null);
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
