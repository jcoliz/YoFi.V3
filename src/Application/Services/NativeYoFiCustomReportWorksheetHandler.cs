using System.Collections.Immutable;
using ClosedXML.Excel;
using DotNetNuxt.Abstractions;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Helpers;
using YoFi.V3.Application.Validation;
using YoFi.V3.Entities.Models;
using YoFi.V3.Entities.Tenancy.Providers;

namespace YoFi.V3.Application.Services;

/// <summary>Maps and imports native YoFi.V3 custom report worksheet rows.</summary>
public sealed class NativeYoFiCustomReportWorksheetHandler(
    DataImportService dataImportService,
    ITenantProvider tenantProvider,
    IDataProvider dataProvider) : IImportWorksheetHandler
{
    /// <inheritdoc/>
    public string FormatId => "yofi.v3";

    /// <inheritdoc/>
    public string WorksheetName => "CustomReports";

    /// <inheritdoc/>
    public string DataType => "CustomReports";

    /// <inheritdoc/>
    public int DependencyOrder => 100;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> RequiresWorksheetNames => [];

    /// <inheritdoc/>
    public ImportWorksheetPreviewDto Preview(IXLWorksheet worksheet) =>
        Analyze(worksheet).Preview(worksheet.Name, DataType);

    /// <inheritdoc/>
    public async Task<ImportWorksheetResultDto> ImportAsync(
        IXLWorksheet worksheet,
        CancellationToken cancellationToken)
    {
        var analysis = Analyze(worksheet);
        var preview = analysis.Preview(worksheet.Name, DataType);
        if (!preview.CanImport)
        {
            throw new InvalidOperationException(
                "The worksheet must be validated by the import coordinator before persistence.");
        }

        var tenantId = tenantProvider.CurrentTenant.Id;
        var suppliedKeys = analysis.Reports
            .Where(report => report.Key.HasValue)
            .Select(report => report.Key!.Value)
            .ToArray();
        var reportIds = analysis.Reports
            .Select(report => report.ReportId)
            .ToArray();

        var existingKeys = suppliedKeys.Length == 0
            ? []
            : await dataProvider.ToListAsync(
                dataProvider.Get<CustomReport>()
                    .Where(report => report.TenantId == tenantId && suppliedKeys.Contains(report.Key))
                    .Select(report => report.Key));
        var existingIds = await dataProvider.ToListAsync(
            dataProvider.Get<CustomReport>()
                .Where(report => report.TenantId == tenantId && reportIds.Contains(report.ReportId))
                .Select(report => report.ReportId));

        var existingKeySet = existingKeys.ToHashSet();
        var existingIdSet = existingIds.ToHashSet(StringComparer.Ordinal);
        var issues = analysis.SkippedRows.ToList();
        var importable = new List<NativeCustomReportImportDto>();

        foreach (var (report, row) in analysis.ReportRows)
        {
            if (report.Key.HasValue && existingKeySet.Contains(report.Key.Value))
            {
                issues.Add(new DataImportIssueDto(row, "Key", "existing_key",
                    "A custom report with this Key already exists.", true));
                continue;
            }
            if (existingIdSet.Contains(report.ReportId))
            {
                issues.Add(new DataImportIssueDto(row, "ReportId", "existing_report_id",
                    "A custom report with this ReportId already exists.", true));
                continue;
            }
            importable.Add(report);
        }

        var created = await dataImportService.CreateNativeCustomReportsAsync(
            importable,
            cancellationToken);
        var failed = issues.Count(issue => issue.IsFailure);
        return new ImportWorksheetResultDto(
            worksheet.Name,
            DataType,
            created,
            issues.Count(issue => !issue.IsFailure),
            0,
            failed,
            issues);
    }

    private Analysis Analyze(IXLWorksheet worksheet)
    {
        var errors = ImmutableArray.CreateBuilder<DataImportIssueDto>();
        var skippedRows = ImmutableArray.CreateBuilder<DataImportIssueDto>();
        var headers = ReadHeaders(worksheet);
        var required = new[]
        {
            "ReportId",
            "Name",
            "CategoryScope",
            "CategoryColumnHeader",
            "DefaultDepth",
            "HasMonthColumns",
            "IncludesUncategorized",
            "SortDescending"
        };
        var ignored = headers.Names
            .Where(name => !required.Contains(name, StringComparer.OrdinalIgnoreCase)
                && !string.Equals(name, "Key", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(name, "CreatedAt", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(name, "ModifiedAt", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        ValidateHeaders(headers, required, errors);

        var reports = ImmutableArray.CreateBuilder<NativeCustomReportImportDto>();
        var reportRows = ImmutableArray.CreateBuilder<(NativeCustomReportImportDto Report, int Row)>();
        if (errors.Count == 0)
        {
            ParseRows(
                worksheet,
                headers,
                reports,
                reportRows,
                skippedRows);
        }

        return new Analysis(
            reports.ToImmutable(),
            reportRows.ToImmutable(),
            ignored,
            errors.ToImmutable(),
            skippedRows.ToImmutable());
    }

    private static void ValidateHeaders(
        HeaderMap headers,
        IReadOnlyCollection<string> required,
        ImmutableArray<DataImportIssueDto>.Builder errors)
    {
        foreach (var name in required)
        {
            if (!headers.Columns.ContainsKey(name) || headers.Duplicate(name))
            {
                errors.Add(new DataImportIssueDto(1, name, "missing_or_duplicate_header",
                    $"The {name} column must appear exactly once."));
            }
        }

        if (headers.Duplicate("Key"))
        {
            errors.Add(new DataImportIssueDto(1, "Key", "duplicate_header",
                "The Key column must appear at most once."));
        }
    }

    private static void ParseRows(
        IXLWorksheet worksheet,
        HeaderMap headers,
        ImmutableArray<NativeCustomReportImportDto>.Builder reports,
        ImmutableArray<(NativeCustomReportImportDto Report, int Row)>.Builder reportRows,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        var seenKeys = new HashSet<Guid>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var validator = new CustomReportDefinitionEditDtoValidator();
        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;

        for (var row = 2; row <= lastRow; row++)
        {
            if (worksheet.Row(row).IsEmpty())
            {
                continue;
            }

            var parsed = ParseRow(
                worksheet,
                headers,
                row,
                seenKeys,
                seenIds,
                validator,
                skippedRows);
            if (parsed is null)
            {
                continue;
            }

            reports.Add(parsed);
            reportRows.Add((parsed, row));
        }
    }

    private static NativeCustomReportImportDto? ParseRow(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        HashSet<Guid> seenKeys,
        HashSet<string> seenIds,
        CustomReportDefinitionEditDtoValidator validator,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        if (!TryReadKey(worksheet, headers, row, seenKeys, out var key, skippedRows))
        {
            return null;
        }

        if (!TryReadFields(
                worksheet,
                headers,
                row,
                out var reportId,
                out var name,
                out var scope,
                out var header,
                out var depth,
                out var hasMonths,
                out var includesUncategorized,
                out var sortDescending))
        {
            skippedRows.Add(new DataImportIssueDto(row, "Worksheet", "invalid_value",
                "One or more custom report fields are invalid.", true));
            return null;
        }

        reportId = reportId.Trim();
        if (!seenIds.Add(reportId))
        {
            skippedRows.Add(new DataImportIssueDto(row, "ReportId", "duplicate_report_id",
                "Duplicate ReportIds are not allowed in the worksheet.", true));
            return null;
        }

        var scopeNormalized = NormalizeScope(scope);
        var dto = new CustomReportDefinitionEditDto(
            reportId,
            name.Trim(),
            scopeNormalized,
            header.Trim(),
            depth,
            hasMonths,
            includesUncategorized,
            sortDescending);
        var validation = validator.Validate(dto);
        if (!validation.IsValid)
        {
            foreach (var failure in validation.Errors)
            {
                skippedRows.Add(new DataImportIssueDto(row, failure.PropertyName,
                    "invalid_value", failure.ErrorMessage, true));
            }
            return null;
        }

        return new NativeCustomReportImportDto(
            key,
            dto.Id,
            dto.Name,
            dto.CategoryScope,
            dto.CategoryColumnHeader,
            dto.DefaultDepth,
            dto.HasMonthColumns,
            dto.IncludesUncategorized,
            dto.SortDescending);
    }

    private static string NormalizeScope(string scope)
    {
        var trimmed = scope.Trim();
        if (string.Equals(trimmed, "Expenses", StringComparison.OrdinalIgnoreCase))
        {
            return "Expenses";
        }
        if (trimmed == "*")
        {
            return "*";
        }
        return CategoryHelper.SanitizeCategory(trimmed);
    }

    private static bool TryReadKey(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        HashSet<Guid> seenKeys,
        out Guid? key,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        key = null;
        if (!headers.Columns.TryGetValue("Key", out var keyColumn))
        {
            return true;
        }

        var keyCell = worksheet.Cell(row, keyColumn);
        if (keyCell.HasFormula)
        {
            skippedRows.Add(new DataImportIssueDto(row, "Key", "formula_not_allowed",
                "Formula cells are not supported for Key.", true));
            return false;
        }

        var keyText = keyCell.GetString().Trim();
        if (keyText.Length == 0)
        {
            return true;
        }
        if (!Guid.TryParse(keyText, out var parsed) || parsed == Guid.Empty)
        {
            skippedRows.Add(new DataImportIssueDto(row, "Key", "invalid_guid",
                "Key must be a valid GUID.", true));
            return false;
        }
        if (!seenKeys.Add(parsed))
        {
            skippedRows.Add(new DataImportIssueDto(row, "Key", "duplicate_key",
                "Duplicate nonblank Keys are not allowed.", true));
            return false;
        }

        key = parsed;
        return true;
    }

    private static bool TryReadFields(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        out string reportId,
        out string name,
        out string scope,
        out string header,
        out int depth,
        out bool hasMonths,
        out bool includesUncategorized,
        out bool sortDescending)
    {
        reportId = string.Empty;
        name = string.Empty;
        scope = string.Empty;
        header = string.Empty;
        depth = 0;
        hasMonths = false;
        includesUncategorized = false;
        sortDescending = false;
        return TryText(worksheet, headers, row, "ReportId", out reportId)
            && TryText(worksheet, headers, row, "Name", out name)
            && TryText(worksheet, headers, row, "CategoryScope", out scope)
            && TryText(worksheet, headers, row, "CategoryColumnHeader", out header)
            && TryInt(worksheet, headers, row, "DefaultDepth", out depth)
            && TryBool(worksheet, headers, row, "HasMonthColumns", out hasMonths)
            && TryBool(worksheet, headers, row, "IncludesUncategorized", out includesUncategorized)
            && TryBool(worksheet, headers, row, "SortDescending", out sortDescending);
    }

    private static bool TryText(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        string name,
        out string value)
    {
        value = string.Empty;
        if (!headers.Columns.TryGetValue(name, out var column))
        {
            return false;
        }
        var cell = worksheet.Cell(row, column);
        if (cell.HasFormula || cell.DataType != XLDataType.Text)
        {
            return false;
        }
        value = cell.GetString();
        return true;
    }

    private static bool TryInt(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        string name,
        out int value)
    {
        value = 0;
        if (!headers.Columns.TryGetValue(name, out var column))
        {
            return false;
        }
        var cell = worksheet.Cell(row, column);
        if (cell.HasFormula)
        {
            return false;
        }
        return cell.DataType == XLDataType.Number && cell.TryGetValue(out value);
    }

    private static bool TryBool(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        string name,
        out bool value)
    {
        value = false;
        if (!headers.Columns.TryGetValue(name, out var column))
        {
            return false;
        }
        var cell = worksheet.Cell(row, column);
        if (cell.HasFormula)
        {
            return false;
        }
        if (cell.DataType == XLDataType.Boolean)
        {
            value = cell.GetBoolean();
            return true;
        }
        return bool.TryParse(cell.GetString().Trim(), out value);
    }

    private static HeaderMap ReadHeaders(IXLWorksheet worksheet)
    {
        var dict = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var names = new List<string>();
        foreach (var cell in worksheet.Row(1).CellsUsed())
        {
            var name = cell.GetString().Trim();
            if (name.Length == 0)
            {
                continue;
            }
            names.Add(name);
            dict.TryAdd(name, cell.Address.ColumnNumber);
        }
        return new HeaderMap(dict, names);
    }

    private sealed record HeaderMap(
        Dictionary<string, int> Columns,
        IReadOnlyCollection<string> Names)
    {
        public bool Duplicate(string name) =>
            Names.Count(value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase)) > 1;
    }

    private sealed record Analysis(
        IReadOnlyCollection<NativeCustomReportImportDto> Reports,
        IReadOnlyCollection<(NativeCustomReportImportDto Report, int Row)> ReportRows,
        IReadOnlyCollection<string> IgnoredColumns,
        IReadOnlyCollection<DataImportIssueDto> Errors,
        IReadOnlyCollection<DataImportIssueDto> SkippedRows)
    {
        public ImportWorksheetPreviewDto Preview(string name, string dataType) =>
            new(
                name,
                dataType,
                Reports.Count,
                SkippedRows.Count(issue => !issue.IsFailure),
                IgnoredColumns,
                Errors,
                SkippedRows);
    }
}
