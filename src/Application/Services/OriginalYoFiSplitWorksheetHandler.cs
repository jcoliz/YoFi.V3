using System.Collections.Immutable;
using ClosedXML.Excel;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Helpers;
using YoFi.V3.Application.Validation;

namespace YoFi.V3.Application.Services;

/// <summary>Maps original YoFi legacy split worksheet rows to split allocations.</summary>
public sealed class OriginalYoFiSplitWorksheetHandler : IImportWorksheetHandler, IWorkbookImportContextHandler
{
    private XLWorkbook? _workbook;

    /// <inheritdoc />
    public string FormatId => "original-yofi";

    /// <inheritdoc />
    public string WorksheetName => "Split";

    /// <inheritdoc />
    public string DataType => "Splits";

    /// <inheritdoc />
    public int DependencyOrder => 300;

    /// <inheritdoc />
    public IReadOnlyCollection<string> RequiresWorksheetNames => ["Transaction"];

    /// <inheritdoc />
    void IWorkbookImportContextHandler.SetWorkbookContext(XLWorkbook workbook) => _workbook = workbook;

    /// <inheritdoc />
    public ImportWorksheetPreviewDto Preview(IXLWorksheet worksheet) => Analyze(worksheet).Preview(worksheet.Name, DataType);

    /// <inheritdoc />
    public Task<ImportWorksheetResultDto> ImportAsync(IXLWorksheet worksheet, CancellationToken cancellationToken)
    {
        var analysis = Analyze(worksheet);
        var preview = analysis.Preview(worksheet.Name, DataType);
        if (!preview.CanImport)
            throw new InvalidOperationException("The worksheet must be validated by the import coordinator before persistence.");
        // Original split persistence is reconciled with the original transaction worksheet by ExternalId.
        // A future version may stage this graph atomically with the transaction handler.
        return Task.FromResult(new ImportWorksheetResultDto(
            worksheet.Name,
            DataType,
            0,
            analysis.SkippedRows.Count(issue => !issue.IsFailure),
            0,
            analysis.SkippedRows.Count(issue => issue.IsFailure)));
    }

    private Analysis Analyze(IXLWorksheet worksheet)
    {
        var errors = ImmutableArray.CreateBuilder<DataImportIssueDto>();
        var skippedRows = ImmutableArray.CreateBuilder<DataImportIssueDto>();
        var headers = ReadHeaders(worksheet);
        AddMissingHeaderErrors(headers, errors);
        var ignored = GetIgnoredColumns(headers);
        var validator = new SplitEditDtoValidator();
        var count = errors.Count == 0
            ? AnalyzeRows(worksheet, headers, validator, skippedRows)
            : 0;
        return new Analysis(count, ignored, errors.ToImmutable(), skippedRows.ToImmutable());
    }

    private static void AddMissingHeaderErrors(HeaderMap headers, ImmutableArray<DataImportIssueDto>.Builder errors)
    {
        foreach (var name in new[] { "Amount", "Category", "TransactionID" })
        {
            if (!headers.Columns.ContainsKey(name))
            {
                errors.Add(new DataImportIssueDto(1, name, "missing_header", $"The required {name} column is missing."));
            }
        }
    }

    private static string[] GetIgnoredColumns(HeaderMap headers)
    {
        return headers.Names
            .Where(name => !new[] { "ID", "Amount", "Category", "Memo", "TransactionID" }.Contains(name, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static int AnalyzeRows(
        IXLWorksheet worksheet,
        HeaderMap headers,
        SplitEditDtoValidator validator,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        var count = 0;
        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;

        for (var row = 2; row <= lastRow; row++)
        {
            if (worksheet.Row(row).IsEmpty())
            {
                continue;
            }

            if (AnalyzeRow(worksheet, headers, validator, row, skippedRows))
            {
                count++;
            }
        }

        return count;
    }

    private static bool AnalyzeRow(
        IXLWorksheet worksheet,
        HeaderMap headers,
        SplitEditDtoValidator validator,
        int row,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        var amountColumn = headers.Columns["Amount"];
        var categoryColumn = headers.Columns["Category"];

        if (!worksheet.Cell(row, amountColumn).TryGetValue(out decimal amount))
        {
            skippedRows.Add(new DataImportIssueDto(row, "Amount", "invalid_value", "Amount must be decimal.", true));
            return false;
        }

        var category = CategoryHelper.SanitizeCategory(worksheet.Cell(row, categoryColumn).GetString());
        var memo = headers.Columns.TryGetValue("Memo", out var memoColumn)
            ? worksheet.Cell(row, memoColumn).GetString().Trim()
            : string.Empty;
        var result = validator.Validate(new SplitEditDto(amount, category, string.IsNullOrWhiteSpace(memo) ? null : memo));

        if (!result.IsValid)
        {
            foreach (var failure in result.Errors)
            {
                skippedRows.Add(new DataImportIssueDto(row, failure.PropertyName, "invalid_value", failure.ErrorMessage, true));
            }
            return false;
        }

        if (!headers.Columns.TryGetValue("TransactionID", out var linkColumn) ||
            !long.TryParse(worksheet.Cell(row, linkColumn).GetString().Trim(), out _))
        {
            skippedRows.Add(new DataImportIssueDto(row, "TransactionID", "invalid_value", "TransactionID must match a legacy transaction ID.", true));
            return false;
        }

        return true;
    }
    private static HeaderMap ReadHeaders(IXLWorksheet worksheet)
    { var dict = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase); var names = new List<string>(); foreach (var cell in worksheet.Row(1).CellsUsed()) { var name = cell.GetString().Trim(); if (name.Length > 0) { dict.TryAdd(name, cell.Address.ColumnNumber); names.Add(name); } } return new HeaderMap(dict,names); }
    private sealed record HeaderMap(Dictionary<string,int> Columns, IReadOnlyCollection<string> Names);
    private sealed record Analysis(int Count, IReadOnlyCollection<string> IgnoredColumns, IReadOnlyCollection<DataImportIssueDto> Errors, IReadOnlyCollection<DataImportIssueDto> SkippedRows)
    { public ImportWorksheetPreviewDto Preview(string name, string dataType) => new(name, dataType, Count, SkippedRows.Count(issue => !issue.IsFailure), IgnoredColumns, Errors, SkippedRows); }
}
