using System.Collections.Immutable;
using ClosedXML.Excel;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Helpers;
using YoFi.V3.Application.Validation;

namespace YoFi.V3.Application.Services;

/// <summary>Maps native YoFi.V3 transaction worksheet rows to transaction import DTOs.</summary>
/// <param name="dataImportService">Native transaction persistence service.</param>
/// <param name="timeProvider">Provider used to validate transaction dates.</param>
public sealed class NativeYoFiTransactionWorksheetHandler(DataImportService dataImportService, TimeProvider timeProvider) : IImportWorksheetHandler, IWorkbookImportContextHandler
{
    private XLWorkbook? _workbook;

    /// <inheritdoc />
    public string FormatId => "yofi.v3";

    /// <inheritdoc />
    public string WorksheetName => "Transactions";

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
        var counts = await dataImportService.UpsertNativeTransactionsAsync(analysis.Transactions, [], cancellationToken);
        return new ImportWorksheetResultDto(worksheet.Name, DataType, counts.CreatedTransactions,
            counts.SkippedTransactions, counts.UpdatedTransactions,
            analysis.SkippedRows.Count(issue => issue.IsFailure));
    }

    private Analysis Analyze(IXLWorksheet worksheet)
    {
        var errors = ImmutableArray.CreateBuilder<DataImportIssueDto>();
        var skippedRows = ImmutableArray.CreateBuilder<DataImportIssueDto>();
        var headers = ReadHeaders(worksheet);
        var required = new[] { "Key", "Date", "Payee", "Amount", "Source", "ExternalId", "Memo", "Category" };
        var ignored = headers.Names
            .Where(name => !required.Contains(name, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        ValidateHeaders(headers, errors);
        var transactions = errors.Count == 0
            ? ParseTransactions(worksheet, headers, skippedRows)
            : ImmutableArray<NativeTransactionImportDto>.Empty;

        return new Analysis(transactions, ignored, errors.ToImmutable(), skippedRows.ToImmutable());
    }

    private static void ValidateHeaders(HeaderMap headers, ImmutableArray<DataImportIssueDto>.Builder errors)
    {
        foreach (var name in new[] { "Date", "Payee", "Amount" })
        {
            if (!headers.Columns.ContainsKey(name))
                errors.Add(new DataImportIssueDto(1, name, "missing_header", $"The required {name} column is missing."));
        }
        if (headers.Duplicate("Key"))
            errors.Add(new DataImportIssueDto(1, "Key", "duplicate_header", "The Key column must appear at most once."));
    }

    private ImmutableArray<NativeTransactionImportDto> ParseTransactions(
        IXLWorksheet worksheet,
        HeaderMap headers,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        var transactions = ImmutableArray.CreateBuilder<NativeTransactionImportDto>();
        var seenKeys = new HashSet<Guid>();
        var validator = new TransactionEditDtoValidator(timeProvider);
        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;

        for (var row = 2; row <= lastRow; row++)
        {
            if (worksheet.Row(row).IsEmpty())
                continue;

            var transaction = ParseTransaction(worksheet, headers, row, seenKeys, validator, skippedRows);
            if (transaction is not null)
                transactions.Add(transaction);
        }

        return transactions.ToImmutable();
    }

    private NativeTransactionImportDto? ParseTransaction(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        HashSet<Guid> seenKeys,
        TransactionEditDtoValidator validator,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        if (!TryReadKey(worksheet, headers, row, seenKeys, out var key, skippedRows))
            return null;
        if (!TryReadRequiredTransactionFields(
                worksheet,
                headers,
                row,
                skippedRows,
                out var date,
                out var payee,
                out var amount))
            return null;

        TryText(worksheet, headers, row, "Source", out var source);
        TryText(worksheet, headers, row, "ExternalId", out var externalId);
        TryText(worksheet, headers, row, "Memo", out var memo);
        TryText(worksheet, headers, row, "Category", out var rawCategory);
        var category = ParseCategory(rawCategory);
        if (!TryValidateSplitGraph(key, category, amount, row, skippedRows))
            return null;
        var dto = new TransactionEditDto(date, amount, payee.Trim(), Blank(memo), Blank(source), Blank(externalId), category);
        if (!TryValidateTransaction(dto, validator, row, skippedRows))
            return null;

        return new NativeTransactionImportDto(key, date, amount, payee.Trim(), Blank(memo), Blank(source), Blank(externalId), category);
    }

    private bool TryValidateSplitGraph(
        Guid? key,
        string? category,
        decimal amount,
        int row,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        if (!string.Equals(category, "SPLIT", StringComparison.OrdinalIgnoreCase)
            || !key.HasValue
            || HasValidNativeSplitGraph(key.Value, amount))
            return true;

        skippedRows.Add(new DataImportIssueDto(row, "Category", "split_sum_mismatch",
            "Split amounts must sum to the transaction amount.", true));
        return false;
    }

    private static bool TryReadRequiredTransactionFields(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows,
        out DateOnly date,
        out string payee,
        out decimal amount)
    {
        date = default;
        payee = string.Empty;
        amount = 0;
        if (!TryDate(worksheet, headers, row, out date))
        {
            skippedRows.Add(new DataImportIssueDto(row, "Date", "invalid_value", "Date must be a valid date.", true));
            return false;
        }
        if (!TryText(worksheet, headers, row, "Payee", out payee))
        {
            skippedRows.Add(new DataImportIssueDto(row, "Payee", "invalid_value", "Payee must be text.", true));
            return false;
        }
        if (!TryDecimal(worksheet, headers, row, "Amount", out amount))
        {
            skippedRows.Add(new DataImportIssueDto(row, "Amount", "invalid_value", "Amount must be decimal.", true));
            return false;
        }
        return true;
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
            skippedRows.Add(new DataImportIssueDto(row, failure.PropertyName, "invalid_value", failure.ErrorMessage, true));
        return false;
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
            return true;

        var keyText = worksheet.Cell(row, keyColumn).GetString().Trim();
        if (keyText.Length == 0)
            return true;
        if (!Guid.TryParse(keyText, out var parsed) || parsed == Guid.Empty)
        {
            skippedRows.Add(new DataImportIssueDto(row, "Key", "invalid_guid", "Key must be a valid GUID.", true));
            return false;
        }
        if (!seenKeys.Add(parsed))
        {
            skippedRows.Add(new DataImportIssueDto(row, "Key", "duplicate_key", "Duplicate nonblank Keys are not allowed.", true));
            return false;
        }

        key = parsed;
        return true;
    }

    private static string? ParseCategory(string rawCategory)
    {
        if (string.IsNullOrWhiteSpace(rawCategory))
            return null;
        return string.Equals(rawCategory.Trim(), "SPLIT", StringComparison.OrdinalIgnoreCase)
            ? "SPLIT"
            : CategoryHelper.SanitizeCategory(rawCategory);
    }

    private bool HasValidNativeSplitGraph(Guid transactionKey, decimal transactionAmount)
    {
        if (_workbook is null || !_workbook.TryGetWorksheet("Splits", out var splitsWorksheet))
            return false;

        var headers = ReadHeaders(splitsWorksheet);
        if (!headers.Columns.TryGetValue("TransactionKey", out var transactionKeyColumn)
            || !headers.Columns.TryGetValue("Amount", out var amountColumn))
            return false;

        var matchingAmounts = splitsWorksheet.RowsUsed()
            .Skip(1)
            .Select(row => TryReadNativeSplitAmount(
                row,
                transactionKey,
                transactionKeyColumn,
                amountColumn))
            .Where(amount => amount.HasValue)
            .Select(amount => amount!.Value)
            .ToArray();
        return matchingAmounts.Length > 0
            && matchingAmounts.Sum() == transactionAmount;
    }

    private static decimal? TryReadNativeSplitAmount(
        IXLRow row,
        Guid transactionKey,
        int transactionKeyColumn,
        int amountColumn)
    {
        var keyText = row.Cell(transactionKeyColumn).GetString().Trim();
        if (!Guid.TryParse(keyText, out var key) || key != transactionKey)
            return null;
        return row.Cell(amountColumn).TryGetValue(out decimal amount)
            ? amount
            : null;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool TryText(IXLWorksheet worksheet, HeaderMap headers, int row, string name, out string value)
    { value = string.Empty; return headers.Columns.TryGetValue(name, out var col) && !worksheet.Cell(row, col).HasFormula && (value = worksheet.Cell(row, col).GetString()).Length >= 0; }
    private static bool TryDecimal(IXLWorksheet worksheet, HeaderMap headers, int row, string name, out decimal value)
    { value = 0; return headers.Columns.TryGetValue(name, out var col)
        && !worksheet.Cell(row, col).HasFormula
        && worksheet.Cell(row, col).TryGetValue(out value); }
    private static bool TryDate(IXLWorksheet worksheet, HeaderMap headers, int row, out DateOnly value)
    {
        value = default;
        if (!headers.Columns.TryGetValue("Date", out var col)) return false;
        var cell = worksheet.Cell(row, col);
        if (cell.HasFormula) return false;
        if (cell.DataType == XLDataType.DateTime && cell.TryGetValue(out DateTime dateTime)) { value = DateOnly.FromDateTime(dateTime); return true; }
        return DateOnly.TryParse(cell.GetString().Trim(), out value);
    }
    private static HeaderMap ReadHeaders(IXLWorksheet worksheet)
    {
        var dict = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase); var names = new List<string>();
        foreach (var cell in worksheet.Row(1).CellsUsed()) { var name = cell.GetString().Trim(); if (name.Length > 0) { dict.TryAdd(name, cell.Address.ColumnNumber); names.Add(name); } }
        return new HeaderMap(dict, names);
    }
    private sealed record HeaderMap(Dictionary<string,int> Columns, IReadOnlyCollection<string> Names)
    { public bool Duplicate(string name) => Names.Count(value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase)) > 1; }
    private sealed record Analysis(IReadOnlyCollection<NativeTransactionImportDto> Transactions, IReadOnlyCollection<string> IgnoredColumns,
        IReadOnlyCollection<DataImportIssueDto> Errors, IReadOnlyCollection<DataImportIssueDto> SkippedRows)
    { public ImportWorksheetPreviewDto Preview(string name, string dataType) => new(name, dataType, Transactions.Count, SkippedRows.Count(issue => !issue.IsFailure), IgnoredColumns, Errors, SkippedRows); }
}
