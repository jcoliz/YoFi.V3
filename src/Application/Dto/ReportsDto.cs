using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace YoFi.V3.Application.Dto;

/// <summary>
/// Built-in or custom report metadata used to populate the report selector.
/// </summary>
public record ReportDefinitionDto(
    string Id,
    string Name,
    int DefaultDepth,
    bool HasMonthColumns,
    bool IncludesUncategorized,
    bool InvertChartValues = false,
    bool IsCustom = false,
    Guid? Key = null,
    string CategoryScope = "*",
    string CategoryColumnHeader = "Category",
    bool SortDescending = false);

/// <summary>Validated input defining one custom report.</summary>
public record CustomReportDefinitionEditDto(
    string Id,
    string Name,
    string CategoryScope,
    string CategoryColumnHeader,
    int DefaultDepth,
    bool HasMonthColumns,
    bool IncludesUncategorized,
    bool SortDescending);

/// <summary>
/// Unsaved custom report definition plus existing report-period inputs.
/// </summary>
public record CustomReportPreviewDto(
    CustomReportDefinitionEditDto Definition,
    int? Year = null,
    int? DisplayDepth = null,
    bool? ShowMonths = null,
    ReportPeriodMode? PeriodMode = null,
    int? StartYear = null,
    int? EndYear = null);

/// <summary>
/// Available calendar years for the current tenant's reports and the backend-selected default.
/// </summary>
/// <param name="Years">Distinct transaction years plus the current UTC year, sorted newest first.</param>
/// <param name="DefaultYear">The current UTC year, always included in <paramref name="Years"/>.</param>
/// <param name="FirstTransactionYear">Earliest committed transaction year, or null when the tenant has no transactions.</param>
/// <param name="LastTransactionYear">Latest committed transaction year, or null when the tenant has no transactions.</param>
public sealed record ReportYearsDto(
    [property: Required] IReadOnlyList<int> Years,
    [property: Required] int DefaultYear,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? FirstTransactionYear = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? LastTransactionYear = null);

/// <summary>
/// Period granularity used to shape a built-in report.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ReportPeriodMode>))]
public enum ReportPeriodMode
{
    /// <summary>Shows one signed annual total per category.</summary>
    [JsonStringEnumMemberName("annual")]
    Annual,

    /// <summary>Shows one January-through-December amount matrix.</summary>
    [JsonStringEnumMemberName("months")]
    Months,

    /// <summary>Shows one column for each calendar year in an inclusive range.</summary>
    [JsonStringEnumMemberName("multiYear")]
    MultiYear
}

/// <summary>
/// Annual report data with category rows and explicit report totals.
/// </summary>
/// <param name="Id">Stable report identifier.</param>
/// <param name="Name">Display name of the report.</param>
/// <param name="CategoryRoot">Category filter root, or null for reports spanning roots.</param>
/// <param name="CategoryHeader">Column heading used for the report's category column.</param>
/// <param name="Year">Calendar year represented by the report.</param>
/// <param name="DisplayDepth">Effective number of category levels included below the report filter root.</param>
/// <param name="HasMonthColumns">Whether monthly amount columns are included.</param>
/// <param name="Rows">Category rows included in the report.</param>
/// <param name="Totals">Overall and category totals for the report.</param>
/// <param name="TransactionCategoryFilter">Category token for report-wide transaction drilldown, or null when all categories are included.</param>
/// <param name="PeriodMode">Annual, monthly, or multi-year period granularity.</param>
/// <param name="StartYear">Inclusive first year for multi-year reports, or null for annual/monthly reports.</param>
/// <param name="EndYear">Inclusive last year for multi-year reports, or null for annual/monthly reports.</param>
/// <param name="YearColumns">Ascending year headings for a multi-year report, or null for annual/monthly reports.</param>
/// <param name="InvertChartValues">Whether chart geometry should multiply signed source values by -1.
/// This is the opposite of the report definition's <c>SortDescending</c> setting.</param>
public record ReportResultDto(
    string Id,
    string Name,
    string? CategoryRoot,
    string CategoryHeader,
    int Year,
    int DisplayDepth,
    bool HasMonthColumns,
    IReadOnlyList<ReportRowDto> Rows,
    ReportTotalsDto Totals,
    string? TransactionCategoryFilter,
    ReportPeriodMode PeriodMode,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? StartYear = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? EndYear = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<int>? YearColumns = null,
    bool InvertChartValues = false);

/// <summary>
/// One category's annual amount and optional January-to-December amounts.
/// </summary>
/// <param name="CategoryPath">Full category path; uncategorized splits use "Uncategorized".</param>
/// <param name="CategoryName">Local category name for display; ancestor names are provided by parent rows or the report.</param>
/// <param name="Depth">Displayed depth below the report filter root.</param>
/// <param name="IsSubtotal">Whether this row includes amounts from descendant categories.</param>
/// <param name="MonthlyAmounts">Whole-number amounts indexed January through December, or null when months are hidden.</param>
/// <param name="YearlyAmounts">Whole-number amounts aligned with the report's year columns, or null outside multi-year mode.</param>
/// <param name="AnnualTotal">Signed whole-number annual row amount including descendants.</param>
/// <param name="Percentage">Signed share of the report annual total, or null when that total is zero.</param>
public record ReportRowDto(
    string CategoryPath,
    string CategoryName,
    int Depth,
    bool IsSubtotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal[]? MonthlyAmounts,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal[]? YearlyAmounts,
    decimal AnnualTotal,
    decimal? Percentage);

/// <summary>
/// Grand totals computed from included split amounts, without summing overlapping category rows.
/// </summary>
/// <param name="MonthlyAmounts">Whole-number grand totals indexed January through December, or null when months are hidden.</param>
/// <param name="YearlyAmounts">Whole-number grand totals aligned with the report's year columns, or null outside multi-year mode.</param>
/// <param name="AnnualTotal">Signed whole-number annual report total.</param>
/// <param name="Percentage">Signed share of the applicable denominator, or null when that denominator is zero.</param>
public record ReportTotalsDto(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal[]? MonthlyAmounts,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal[]? YearlyAmounts,
    decimal AnnualTotal,
    decimal? Percentage);

/// <summary>
/// An annual financial summary grouped into the left and right presentation columns.
/// </summary>
public record ReportSummaryResultDto(
    int Year,
    IReadOnlyList<ReportSummarySectionDto> LeftSections,
    IReadOnlyList<ReportSummarySectionDto> RightSections);

/// <summary>
/// One report-backed or calculated table displayed in the financial summary.
/// </summary>
public record ReportSummarySectionDto(
    string Id,
    string Name,
    string? DetailReportId,
    bool IsCalculated,
    string PercentageLabel,
    ReportResultDto Report);
