using System.Collections.Immutable;
using ClosedXML.Excel;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Helpers;
using YoFi.V3.Application.Validation;

namespace YoFi.V3.Application.Services;

/// <summary>Maps original YoFi legacy transaction worksheet rows to append-only transaction imports.</summary>
/// <param name="dataImportService">Original transaction persistence service.</param>
/// <param name="timeProvider">Provider used to validate transaction dates.</param>
public sealed class OriginalYoFiTransactionWorksheetHandler(DataImportService dataImportService, TimeProvider timeProvider) : IImportWorksheetHandler, IWorkbookImportContextHandler
{
    private XLWorkbook? _workbook;

    /// <inheritdoc />
    public string FormatId => "original-yofi";

    /// <inheritdoc />
    public string WorksheetName => "Transaction";

    /// <inheritdoc />
    public string DataType => "Transactions";

    /// <inheritdoc />
    public int DependencyOrder => 200;

    /// <inheritdoc />
    public IReadOnlyCollection<string> RequiresWorksheetNames => [];

    /// <inheritdoc />
    void IWorkbookImportContextHandler.SetWorkbookContext(XLWorkbook workbook) => _workbook = workbook;

    /// <inheritdoc />
    public ImportWorksheetPreviewDto Preview(IXLWorksheet worksheet) => Analyze(worksheet).Preview(worksheet.Name, DataType);

    /// <inheritdoc />
    public async Task<ImportWorksheetResultDto> ImportAsync(IXLWorksheet worksheet, CancellationToken cancellationToken)
    {
        var analysis = Analyze(worksheet);
        var preview = analysis.Preview(worksheet.Name, DataType);
        if (!preview.CanImport)
            throw new InvalidOperationException("The worksheet must be validated by the import coordinator before persistence.");
        var created = await dataImportService.CreateOriginalTransactionsAsync(analysis.Transactions, cancellationToken);
        return new ImportWorksheetResultDto(
            worksheet.Name,
            DataType,
            created,
            analysis.SkippedRows.Count(issue => !issue.IsFailure),
            0,
            analysis.SkippedRows.Count(issue => issue.IsFailure));
    }

    private Analysis Analyze(IXLWorksheet worksheet)
    {
        var errors = ImmutableArray.CreateBuilder<DataImportIssueDto>();
        var skipped = ImmutableArray.CreateBuilder<DataImportIssueDto>();
        var headers = ReadHeaders(worksheet);
        var required = new[] { "Timestamp", "Payee", "Amount" };
        var supported = new[] { "ID", "Category", "Memo", "BankReference", "ReceiptUrl", "Hidden", "Imported", "Selected" };
        var ignored = headers.Names
            .Where(name => !required.Concat(supported).Contains(name, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        ValidateRequiredHeaders(headers, required, errors);
        var transactions = errors.Count == 0
            ? ParseTransactions(worksheet, headers, skipped)
            : ImmutableArray<OriginalTransactionImportDto>.Empty;

        return new Analysis(transactions, ignored, errors.ToImmutable(), skipped.ToImmutable());
    }

    private static void ValidateRequiredHeaders(
        HeaderMap headers,
        IReadOnlyCollection<string> required,
        ImmutableArray<DataImportIssueDto>.Builder errors)
    {
        foreach (var name in required)
        {
            if (!headers.Columns.ContainsKey(name))
                errors.Add(new DataImportIssueDto(1, name, "missing_header", $"The required {name} column is missing."));
        }
    }

    private IReadOnlyCollection<OriginalTransactionImportDto> ParseTransactions(
        IXLWorksheet worksheet,
        HeaderMap headers,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        var validator = new TransactionEditDtoValidator(timeProvider);
        var transactions = ImmutableArray.CreateBuilder<OriginalTransactionImportDto>();
        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;

        for (var row = 2; row <= lastRow; row++)
        {
            if (worksheet.Row(row).IsEmpty())
                continue;

            var transaction = ParseTransaction(worksheet, headers, row, validator, skippedRows);
            if (transaction is not null)
                transactions.Add(transaction);
        }

        return transactions.ToImmutable();
    }

    private OriginalTransactionImportDto? ParseTransaction(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        TransactionEditDtoValidator validator,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        if (!TryDate(worksheet, headers, row, out var date)
            || !TryDecimal(worksheet, headers, row, out var amount)
            || !TryText(worksheet, headers, row, "Payee", out var payee))
        {
            skippedRows.Add(new DataImportIssueDto(row, "Timestamp/Payee/Amount", "invalid_value",
                "Timestamp, Payee, and Amount are required valid values.", true));
            return null;
        }

        TryText(worksheet, headers, row, "Memo", out var memo);
        TryText(worksheet, headers, row, "BankReference", out var bankReference);
        TryText(worksheet, headers, row, "Category", out var rawCategory);
        var externalId = string.IsNullOrWhiteSpace(bankReference)
            ? DataImportService.GenerateLegacyExternalId(payee, amount, date)
            : bankReference.Trim();
        var category = CategoryHelper.SanitizeCategory(rawCategory);
        var dto = new TransactionEditDto(date, amount, payee.Trim(), Blank(memo), null, externalId,
            string.IsNullOrEmpty(category) ? null : category);

        if (!TryValidateTransaction(dto, validator, row, skippedRows))
            return null;

        var splitRows = ReadSplitRows(worksheet, headers, row, amount, category);
        if (!TryValidateSplitTotal(splitRows, amount, row, skippedRows))
        {
            return null;
        }

        return new OriginalTransactionImportDto(date, amount, payee.Trim(), Blank(memo), externalId, splitRows);
    }

    private static bool TryValidateTransaction(
        TransactionEditDto dto,
        TransactionEditDtoValidator validator,
        int row,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        var validation = validator.Validate(dto);
        if (validation.IsValid)
            return true;

        foreach (var failure in validation.Errors)
        {
            skippedRows.Add(new DataImportIssueDto(row, failure.PropertyName, "invalid_value", failure.ErrorMessage, true));
        }
        return false;
    }

    private static bool TryValidateSplitTotal(
        IReadOnlyCollection<OriginalSplitImportDto> splitRows,
        decimal amount,
        int row,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        if (splitRows.Sum(splitRow => splitRow.Amount) == amount)
            return true;

        skippedRows.Add(new DataImportIssueDto(row, "Split", "split_sum_mismatch",
            "Split amounts must sum to the transaction amount.", true));
        return false;
    }

    private IReadOnlyCollection<OriginalSplitImportDto> ReadSplitRows(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int transactionRow,
        decimal transactionAmount,
        string transactionCategory)
    {
        if (!TryReadLegacyId(worksheet, headers, transactionRow, out var legacyId))
            return DefaultSplitRows(transactionAmount, transactionCategory);

        if (_workbook is null || !_workbook.TryGetWorksheet("Split", out var splitWorksheet))
            return DefaultSplitRows(transactionAmount, transactionCategory);

        var splitHeaders = ReadHeaders(splitWorksheet);
        if (!TryGetSplitColumns(splitHeaders, out var splitLinkColumn, out var splitAmountColumn, out var splitCategoryColumn))
            return DefaultSplitRows(transactionAmount, transactionCategory);

        var splitRows = ReadMatchingSplitRows(
            splitWorksheet,
            splitHeaders,
            legacyId,
            splitLinkColumn,
            splitAmountColumn,
            splitCategoryColumn);

        return splitRows.Count == 0
            ? DefaultSplitRows(transactionAmount, transactionCategory)
            : splitRows;
    }

    private static bool TryGetSplitColumns(
        HeaderMap headers,
        out int linkColumn,
        out int amountColumn,
        out int categoryColumn)
    {
        linkColumn = 0;
        amountColumn = 0;
        categoryColumn = 0;
        return headers.Columns.TryGetValue("TransactionID", out linkColumn)
            && headers.Columns.TryGetValue("Amount", out amountColumn)
            && headers.Columns.TryGetValue("Category", out categoryColumn);
    }

    private static IReadOnlyCollection<OriginalSplitImportDto> ReadMatchingSplitRows(
        IXLWorksheet worksheet,
        HeaderMap headers,
        long legacyId,
        int linkColumn,
        int amountColumn,
        int categoryColumn)
    {
        var splitRows = new List<OriginalSplitImportDto>();
        var lastSplitRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;
        for (var splitRow = 2; splitRow <= lastSplitRow; splitRow++)
        {
            if (TryReadSplitRow(
                worksheet,
                headers,
                legacyId,
                splitRow,
                linkColumn,
                amountColumn,
                categoryColumn,
                out var splitRowDto))
            {
                splitRows.Add(splitRowDto);
            }
        }

        return splitRows;
    }

    private static bool TryReadSplitRow(
        IXLWorksheet worksheet,
        HeaderMap headers,
        long legacyId,
        int row,
        int linkColumn,
        int amountColumn,
        int categoryColumn,
        out OriginalSplitImportDto splitRow)
    {
        splitRow = null!;

        if (!long.TryParse(worksheet.Cell(row, linkColumn).GetString().Trim(), out var linkedId)
            || linkedId != legacyId
            || !worksheet.Cell(row, amountColumn).TryGetValue(out decimal splitAmount))
        {
            return false;
        }

        var splitCategory = CategoryHelper.SanitizeCategory(
            worksheet.Cell(row, categoryColumn).GetString());
        var splitMemo = headers.Columns.TryGetValue("Memo", out var splitMemoColumn)
            ? worksheet.Cell(row, splitMemoColumn).GetString().Trim()
            : string.Empty;
        splitRow = new OriginalSplitImportDto(
            splitAmount,
            splitCategory,
            string.IsNullOrWhiteSpace(splitMemo) ? null : splitMemo);
        return true;
    }

    private static bool TryReadLegacyId(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        out long legacyId)
    {
        legacyId = 0;
        return headers.Columns.TryGetValue("ID", out var legacyIdColumn)
            && long.TryParse(worksheet.Cell(row, legacyIdColumn).GetString().Trim(), out legacyId);
    }

    private static IReadOnlyCollection<OriginalSplitImportDto> DefaultSplitRows(
        decimal amount,
        string category) => [new OriginalSplitImportDto(amount, category, null)];

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool TryText(IXLWorksheet worksheet, HeaderMap headers, int row, string name, out string value)
    { value = string.Empty; return headers.Columns.TryGetValue(name, out var col) && !worksheet.Cell(row, col).HasFormula && (value = worksheet.Cell(row, col).GetString()).Length >= 0; }
    private static bool TryDecimal(IXLWorksheet worksheet, HeaderMap headers, int row, out decimal value)
    { value = 0; return headers.Columns.TryGetValue("Amount", out var col)
        && !worksheet.Cell(row, col).HasFormula
        && worksheet.Cell(row, col).TryGetValue(out value); }
    private static bool TryDate(IXLWorksheet worksheet, HeaderMap headers, int row, out DateOnly value)
    {
        value = default;
        if (!headers.Columns.TryGetValue("Timestamp", out var col)) return false;
        var cell = worksheet.Cell(row, col);
        if (cell.HasFormula) return false;
        if (cell.DataType == XLDataType.DateTime && cell.TryGetValue(out DateTime dateTime)) { value = DateOnly.FromDateTime(dateTime); return true; }
        var text = cell.GetString().Trim();
        if (DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AllowWhiteSpaces, out var dateTimeValue))
        { value = DateOnly.FromDateTime(dateTimeValue); return true; }
        return DateOnly.TryParse(text, out value);
    }
    private static HeaderMap ReadHeaders(IXLWorksheet worksheet)
    { var dict = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase); var names = new List<string>(); foreach (var cell in worksheet.Row(1).CellsUsed()) { var name = cell.GetString().Trim(); if (name.Length > 0) { dict.TryAdd(name, cell.Address.ColumnNumber); names.Add(name); } } return new HeaderMap(dict,names); }
    private sealed record HeaderMap(Dictionary<string,int> Columns, IReadOnlyCollection<string> Names);
    private sealed record Analysis(IReadOnlyCollection<OriginalTransactionImportDto> Transactions, IReadOnlyCollection<string> IgnoredColumns,
        IReadOnlyCollection<DataImportIssueDto> Errors, IReadOnlyCollection<DataImportIssueDto> SkippedRows)
    { public ImportWorksheetPreviewDto Preview(string name, string dataType) => new(name, dataType, Transactions.Count, SkippedRows.Count(issue => !issue.IsFailure), IgnoredColumns, Errors, SkippedRows); }
}
