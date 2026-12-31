using System.Globalization;
using ClosedXML.Excel;
using DotNetNuxt.Abstractions;
using YoFi.V3.Application.Dto;
using YoFi.V3.Entities.Models;

namespace YoFi.V3.Application.Services;

/// <summary>Writes native YoFi.V3 custom report records.</summary>
public sealed class CustomReportExportWorksheetWriter(IDataProvider dataProvider)
    : IExportWorksheetWriter
{
    /// <inheritdoc/>
    public string DataType => "CustomReports";

    /// <inheritdoc/>
    public string WorksheetName => "CustomReports";

    /// <inheritdoc/>
    public string FileNamePart => "custom-reports";

    /// <inheritdoc/>
    public bool SupportsDateFilter => false;

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<TenantDataExportCountDto>> WriteAsync(
        XLWorkbook workbook,
        long tenantId,
        DateOnly? startDate,
        DateOnly? endDate,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var reports = await dataProvider.ToListNoTrackingAsync(
            dataProvider.Get<CustomReport>()
                .Where(report => report.TenantId == tenantId)
                .OrderBy(report => report.ReportId));
        cancellationToken.ThrowIfCancellationRequested();

        var worksheet = workbook.Worksheets.Add(WorksheetName);
        SetHeaders(
            worksheet,
            "Key",
            "ReportId",
            "Name",
            "CategoryScope",
            "CategoryColumnHeader",
            "DefaultDepth",
            "HasMonthColumns",
            "IncludesUncategorized",
            "SortDescending",
            "CreatedAt",
            "ModifiedAt");

        for (var index = 0; index < reports.Count; index++)
        {
            var row = index + 2;
            var report = reports[index];
            worksheet.Cell(row, 1).Value = report.Key.ToString("D");
            worksheet.Cell(row, 2).Value = report.ReportId;
            worksheet.Cell(row, 3).Value = report.Name;
            worksheet.Cell(row, 4).Value = report.CategoryScope;
            worksheet.Cell(row, 5).Value = report.CategoryColumnHeader;
            worksheet.Cell(row, 6).Value = report.DefaultDepth;
            worksheet.Cell(row, 7).Value = report.HasMonthColumns;
            worksheet.Cell(row, 8).Value = report.IncludesUncategorized;
            worksheet.Cell(row, 9).Value = report.SortDescending;
            worksheet.Cell(row, 10).Value =
                report.CreatedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
            worksheet.Cell(row, 11).Value =
                report.ModifiedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        }

        return [new TenantDataExportCountDto(DataType, reports.Count)];
    }

    private static void SetHeaders(IXLWorksheet worksheet, params string[] headers)
    {
        for (var index = 0; index < headers.Length; index++)
        {
            worksheet.Cell(1, index + 1).Value = headers[index];
        }
    }
}
