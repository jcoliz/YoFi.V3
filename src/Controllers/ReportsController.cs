using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Features;
using YoFi.V3.Controllers.Tenancy.Authorization;
using YoFi.V3.Entities.Tenancy.Models;

namespace YoFi.V3.Controllers;

/// <summary>
/// Provides built-in reports for a tenant workspace.
/// </summary>
/// <param name="reportsFeature">Feature providing report definitions and report data.</param>
/// <param name="logger">Logger for diagnostic output.</param>
[Route("api/tenant/{tenantKey:guid}/reports")]
[ApiController]
[Produces("application/json")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
public partial class ReportsController(
    ReportsFeature reportsFeature,
    ILogger<ReportsController> logger) : ControllerBase
{
    /// <summary>
    /// Lists built-in and custom report definitions available to the tenant.
    /// </summary>
    /// <param name="cancellationToken">Token to cancel catalog loading.</param>
    [HttpGet("available")]
    [RequireTenantRole(TenantRole.Viewer)]
    [ProducesResponseType(typeof(IReadOnlyList<ReportDefinitionDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAvailableReports(CancellationToken cancellationToken)
    {
        LogStarting();

        var reports = await reportsFeature.GetAvailableReportsAsync(cancellationToken);

        LogOkCount(reports.Count);
        return Ok(reports);
    }

    /// <summary>
    /// Calculates an unsaved custom report definition without persisting it.
    /// </summary>
    /// <param name="preview">Unsaved custom report definition and report-period inputs.</param>
    /// <param name="cancellationToken">Token to cancel report calculation.</param>
    [HttpPost("preview")]
    [RequireTenantRole(TenantRole.Viewer)]
    [ProducesResponseType(typeof(ReportResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> PreviewCustomReport(
        [FromBody] CustomReportPreviewDto preview,
        CancellationToken cancellationToken)
    {
        LogStarting();
        var result = await reportsFeature.PreviewReportAsync(preview, cancellationToken);
        LogOkReport(result.Id, result.Rows.Count);
        return Ok(result);
    }

    /// <summary>
    /// Creates a custom report definition in the current tenant.
    /// </summary>
    /// <param name="tenantKey">The tenant workspace route key.</param>
    /// <param name="report">The custom report definition to create.</param>
    /// <param name="cancellationToken">Token to cancel persistence.</param>
    [HttpPost("custom")]
    [RequireTenantRole(TenantRole.Editor)]
    [ProducesResponseType(typeof(ReportDefinitionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateCustomReport(
        [FromRoute] Guid tenantKey,
        [FromBody] CustomReportDefinitionEditDto report,
        CancellationToken cancellationToken)
    {
        LogStarting();
        var created = await reportsFeature.CreateCustomReportAsync(report, cancellationToken);
        LogOkCount(1);
        return CreatedAtAction(
            nameof(GetReport),
            new { tenantKey, reportId = created.Id },
            created);
    }

    /// <summary>
    /// Updates a custom report definition in the current tenant.
    /// </summary>
    /// <param name="key">Stable custom report key.</param>
    /// <param name="report">The updated custom report definition.</param>
    /// <param name="cancellationToken">Token to cancel persistence.</param>
    [HttpPut("custom/{key:guid}")]
    [RequireTenantRole(TenantRole.Editor)]
    [ProducesResponseType(typeof(ReportDefinitionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateCustomReport(
        Guid key,
        [FromBody] CustomReportDefinitionEditDto report,
        CancellationToken cancellationToken)
    {
        LogStarting();
        var updated = await reportsFeature.UpdateCustomReportAsync(key, report, cancellationToken);
        LogOkCount(1);
        return Ok(updated);
    }

    /// <summary>
    /// Permanently deletes a custom report definition from the current tenant.
    /// </summary>
    /// <param name="key">Stable custom report key.</param>
    /// <param name="cancellationToken">Token to cancel persistence.</param>
    [HttpDelete("custom/{key:guid}")]
    [RequireTenantRole(TenantRole.Editor)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteCustomReport(
        Guid key,
        CancellationToken cancellationToken)
    {
        LogStarting();
        await reportsFeature.DeleteCustomReportAsync(key, cancellationToken);
        LogOkCount(1);
        return NoContent();
    }

    /// <summary>
    /// Lists the tenant's transaction years plus the current UTC year, which is the default.
    /// </summary>
    [HttpGet("years")]
    [RequireTenantRole(TenantRole.Viewer)]
    [ProducesResponseType(typeof(ReportYearsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAvailableYears()
    {
        LogStarting();

        var result = await reportsFeature.GetAvailableYearsAsync();

        LogOkCount(result.Years.Count);
        return Ok(result);
    }

    /// <summary>
    /// Gets the tenant's annual income, expense, and savings summary.
    /// </summary>
    /// <param name="year">Calendar year, or the current UTC year when omitted.</param>
    [HttpGet("summary")]
    [RequireTenantRole(TenantRole.Viewer)]
    [ProducesResponseType(typeof(ReportSummaryResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSummary([FromQuery] int? year = null)
    {
        LogStartingSummary(year);

        var result = await reportsFeature.GetSummaryAsync(year);

        LogOkSummary(result.Year);
        return Ok(result);
    }

    /// <summary>
    /// Gets the selected built-in or custom report for a calendar year with optional display overrides.
    /// </summary>
    /// <param name="reportId">Stable identifier of a built-in or custom report.</param>
    /// <param name="year">Calendar year to report, defaulting to the current UTC year.</param>
    /// <param name="displayDepth">Number of category levels below the report filter root.</param>
    /// <param name="showMonths">Whether monthly amounts and month columns are included.</param>
    /// <param name="periodMode">Annual, monthly, or inclusive multi-year report period.</param>
    /// <param name="startYear">Inclusive first year for a multi-year report.</param>
    /// <param name="endYear">Inclusive last year for a multi-year report.</param>
    /// <exception cref="KeyNotFoundException">The report identifier is not in the built-in catalog.</exception>
    /// <exception cref="YoFi.V3.Entities.Exceptions.ValidationException">The year, range, display depth, or period arguments are outside the supported range.</exception>
    [HttpGet("{reportId}")]
    [RequireTenantRole(TenantRole.Viewer)]
    [ProducesResponseType(typeof(ReportResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetReport(
        string reportId,
        [FromQuery] int? year = null,
        [FromQuery] int? displayDepth = null,
        [FromQuery] bool? showMonths = null,
        [FromQuery] ReportPeriodMode? periodMode = null,
        [FromQuery] int? startYear = null,
        [FromQuery] int? endYear = null)
    {
        LogStartingReport(reportId);

        var result = await reportsFeature.GetReportAsync(
            reportId,
            year,
            displayDepth,
            showMonths,
            periodMode,
            startYear,
            endYear);

        LogOkReport(reportId, result.Rows.Count);
        return Ok(result);
    }

    [LoggerMessage(1, LogLevel.Debug, "{Location}: Starting")]
    private partial void LogStarting([CallerMemberName] string? location = null);

    [LoggerMessage(2, LogLevel.Information, "{Location}: OK {Count} items")]
    private partial void LogOkCount(int count, [CallerMemberName] string? location = null);

    [LoggerMessage(3, LogLevel.Debug, "{Location}: Starting Report {ReportId}")]
    private partial void LogStartingReport(string reportId, [CallerMemberName] string? location = null);
    [LoggerMessage(4, LogLevel.Information, "{Location}: OK Report {ReportId} {Count} rows")]
    private partial void LogOkReport(string reportId, int count, [CallerMemberName] string? location = null);

    [LoggerMessage(5, LogLevel.Debug, "{Location}: Starting financial summary for {Year}")]
    private partial void LogStartingSummary(int? year, [CallerMemberName] string? location = null);

    [LoggerMessage(6, LogLevel.Information, "{Location}: OK financial summary for {Year}")]
    private partial void LogOkSummary(int year, [CallerMemberName] string? location = null);

}
