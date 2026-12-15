using System.Collections.Immutable;
using ClosedXML.Excel;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Helpers;
using YoFi.V3.Application.Validation;

namespace YoFi.V3.Application.Services;

/// <summary>Maps native YoFi.V3 split worksheet rows to native split import DTOs.</summary>
/// <param name="dataImportService">Native split persistence service.</param>
public sealed class NativeYoFiSplitWorksheetHandler(DataImportService dataImportService) : IImportWorksheetHandler, IWorkbookImportContextHandler
{
    private XLWorkbook? _workbook;

    /// <inheritdoc />
    public string FormatId => "yofi.v3";

    /// <inheritdoc />
    public string WorksheetName => "Splits";

    /// <inheritdoc />
    public string DataType => "Splits";

    /// <inheritdoc />
    public int DependencyOrder => 300;

    /// <inheritdoc />
    public IReadOnlyCollection<string> RequiresWorksheetNames => ["Transactions"];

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
        var counts = await dataImportService.UpsertNativeSplitsAsync(analysis.Splits, cancellationToken);
        return new ImportWorksheetResultDto(
            worksheet.Name,
            DataType,
            counts.CreatedSplits,
            analysis.SkippedRows.Count(issue => !issue.IsFailure),
            counts.UpdatedSplits,
            analysis.SkippedRows.Count(issue => issue.IsFailure));
    }

    private Analysis Analyze(IXLWorksheet worksheet)
    {
        var errors = ImmutableArray.CreateBuilder<DataImportIssueDto>();
        var skippedRows = ImmutableArray.CreateBuilder<DataImportIssueDto>();
        var headers = ReadHeaders(worksheet);
        var required = new[] { "Key", "TransactionKey", "Amount", "Category", "Memo", "Order" };
        var ignored = headers.Names
            .Where(name => !required.Contains(name, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        ValidateHeaders(headers, errors);
        var splits = errors.Count == 0
            ? ParseSplits(worksheet, headers, skippedRows)
            : [];
        ValidateSplitTotals(splits, skippedRows);
        ValidateTransactionReferences(splits, skippedRows);
        splits = FilterValidSplitGraphs(splits);

        return new Analysis(splits, ignored, errors.ToImmutable(), skippedRows.ToImmutable());
    }

    private static void ValidateHeaders(HeaderMap headers, ImmutableArray<DataImportIssueDto>.Builder errors)
    {
        foreach (var name in new[] { "TransactionKey", "Amount", "Category", "Memo", "Order" })
        {
            if (!headers.Columns.ContainsKey(name))
                errors.Add(new DataImportIssueDto(1, name, "missing_header", $"The required {name} column is missing."));
        }

        if (headers.Duplicate("Key") || headers.Duplicate("TransactionKey"))
            errors.Add(new DataImportIssueDto(1, "Key", "duplicate_header", "Key and TransactionKey columns must appear at most once."));
    }

    private static IReadOnlyCollection<NativeSplitImportDto> ParseSplits(
        IXLWorksheet worksheet,
        HeaderMap headers,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        var validator = new SplitEditDtoValidator();
        var seenKeys = new HashSet<Guid>();
        var seenOrders = new Dictionary<Guid, HashSet<int>>();
        var splits = ImmutableArray.CreateBuilder<NativeSplitImportDto>();
        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;

        for (var row = 2; row <= lastRow; row++)
        {
            if (worksheet.Row(row).IsEmpty())
                continue;

            var split = ParseRow(worksheet, headers, row, seenKeys, seenOrders, validator, skippedRows);
            if (split is not null)
                splits.Add(split);
        }

        return splits.ToImmutable();
    }

    private static NativeSplitImportDto? ParseRow(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        HashSet<Guid> seenKeys,
        Dictionary<Guid, HashSet<int>> seenOrders,
        SplitEditDtoValidator validator,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        if (!TryReadSplitFields(
            worksheet,
            headers,
            row,
            seenKeys,
            skippedRows,
            out var key,
            out var transactionKey,
            out var amount,
            out var order))
        {
            return null;
        }

        if (!TryAddUniqueOrder(seenOrders, transactionKey, order, row, skippedRows))
            return null;

        var category = ReadCategory(worksheet, headers, row);
        var memo = ReadMemo(worksheet, headers, row);
        var split = new SplitEditDto(amount, category, string.IsNullOrWhiteSpace(memo) ? null : memo);
        var result = validator.Validate(split);
        if (!result.IsValid)
        {
            AddValidationErrors(skippedRows, row, result.Errors);
            return null;
        }

        return new NativeSplitImportDto(key, transactionKey, amount, category,
            string.IsNullOrWhiteSpace(memo) ? null : memo, order);
    }

    private static bool TryReadSplitFields(
        IXLWorksheet worksheet,
        HeaderMap headers,
        int row,
        HashSet<Guid> seenKeys,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows,
        out Guid? key,
        out Guid transactionKey,
        out decimal amount,
        out int order)
    {
        key = null;
        transactionKey = Guid.Empty;
        amount = 0;
        order = 0;

        if (!TryReadKey(worksheet, headers, row, seenKeys, out key, skippedRows))
            return false;
        if (!TryReadTransactionKey(worksheet, headers, row, out transactionKey, skippedRows))
            return false;
        if (!TryReadAmount(worksheet, headers, row, out amount, skippedRows))
            return false;
        return TryReadOrder(worksheet, headers, row, out order, skippedRows);
    }

    private static bool TryAddUniqueOrder(
        Dictionary<Guid, HashSet<int>> seenOrders,
        Guid transactionKey,
        int order,
        int row,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        var orders = seenOrders.GetOrAdd(transactionKey);
        if (orders.Add(order))
            return true;

        skippedRows.Add(new DataImportIssueDto(row, "Order", "duplicate_order",
            "Order must be unique within a transaction.", true));
        return false;
    }

    private static void AddValidationErrors(
        ImmutableArray<DataImportIssueDto>.Builder skippedRows,
        int row,
        IEnumerable<FluentValidation.Results.ValidationFailure> failures)
    {
        foreach (var failure in failures)
        {
            skippedRows.Add(new DataImportIssueDto(row, failure.PropertyName, "invalid_value",
                failure.ErrorMessage, true));
        }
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

        var text = worksheet.Cell(row, keyColumn).GetString().Trim();
        if (text.Length == 0)
            return true;
        if (!Guid.TryParse(text, out var parsed) || parsed == Guid.Empty || !seenKeys.Add(parsed))
        {
            skippedRows.Add(new DataImportIssueDto(row, "Key", "invalid_or_duplicate_key", "Key must be a unique valid GUID.", true));
            return false;
        }
        key = parsed;
        return true;
    }

    private static bool TryReadTransactionKey(IXLWorksheet worksheet, HeaderMap headers, int row,
        out Guid transactionKey, ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        transactionKey = Guid.Empty;
        if (!headers.Columns.TryGetValue("TransactionKey", out var column)
            || !Guid.TryParse(worksheet.Cell(row, column).GetString().Trim(), out transactionKey))
        {
            skippedRows.Add(new DataImportIssueDto(row, "TransactionKey", "invalid_guid", "TransactionKey must be a valid GUID.", true));
            return false;
        }
        return true;
    }

    private static bool TryReadAmount(IXLWorksheet worksheet, HeaderMap headers, int row,
        out decimal amount, ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        amount = 0;
        if (!headers.Columns.TryGetValue("Amount", out var column)
            || !worksheet.Cell(row, column).TryGetValue(out amount))
        {
            skippedRows.Add(new DataImportIssueDto(row, "Amount", "invalid_value", "Amount must be decimal.", true));
            return false;
        }
        return true;
    }

    private static bool TryReadOrder(IXLWorksheet worksheet, HeaderMap headers, int row,
        out int order, ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        order = 0;
        if (!headers.Columns.TryGetValue("Order", out var column)
            || !int.TryParse(worksheet.Cell(row, column).GetString().Trim(), out order)
            || order < 0)
        {
            skippedRows.Add(new DataImportIssueDto(row, "Order", "invalid_value", "Order must be a nonnegative integer.", true));
            return false;
        }
        return true;
    }

    private static string ReadCategory(IXLWorksheet worksheet, HeaderMap headers, int row) =>
        CategoryHelper.SanitizeCategory(headers.Columns.TryGetValue("Category", out var column)
            ? worksheet.Cell(row, column).GetString()
            : string.Empty);

    private static string ReadMemo(IXLWorksheet worksheet, HeaderMap headers, int row) =>
        headers.Columns.TryGetValue("Memo", out var column)
            ? worksheet.Cell(row, column).GetString().Trim()
            : string.Empty;

    private IReadOnlyCollection<NativeSplitImportDto> FilterValidSplitGraphs(
        IReadOnlyCollection<NativeSplitImportDto> splits)
    {
        if (_workbook is null || !_workbook.TryGetWorksheet("Transactions", out var transactionsWorksheet))
            return splits;

        var headers = ReadHeaders(transactionsWorksheet);
        if (!TryGetSplitTotalColumns(headers, out var keyColumn, out var amountColumn, out var categoryColumn))
            return splits;

        var validKeys = new HashSet<Guid>();
        var lastRow = transactionsWorksheet.LastRowUsed()?.RowNumber() ?? 1;
        for (var row = 2; row <= lastRow; row++)
        {
            if (TryGetSplitTransaction(
                    transactionsWorksheet,
                    row,
                    keyColumn,
                    amountColumn,
                    categoryColumn,
                    out var key,
                    out var amount)
                && splits.Where(split => split.TransactionKey == key).Sum(split => split.Amount) == amount)
            {
                validKeys.Add(key);
            }
        }

        return splits.Where(split => validKeys.Contains(split.TransactionKey)).ToArray();
    }

    private static bool TryGetSplitTransaction(
        IXLWorksheet worksheet,
        int row,
        int keyColumn,
        int amountColumn,
        int categoryColumn,
        out Guid key,
        out decimal amount)
    {
        key = Guid.Empty;
        amount = 0;
        if (!Guid.TryParse(worksheet.Cell(row, keyColumn).GetString().Trim(), out key)
            || !worksheet.Cell(row, amountColumn).TryGetValue(out amount))
            return false;

        var category = worksheet.Cell(row, categoryColumn).GetString().Trim();
        return string.Equals(category, "SPLIT", StringComparison.OrdinalIgnoreCase);
    }

    private void ValidateSplitTotals(IReadOnlyCollection<NativeSplitImportDto> splits,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        if (_workbook is null || !_workbook.TryGetWorksheet("Transactions", out var transactionsWorksheet))
            return;

        var headers = ReadHeaders(transactionsWorksheet);
        if (!TryGetSplitTotalColumns(headers, out var keyColumn, out var amountColumn, out var categoryColumn))
            return;

        var lastRow = transactionsWorksheet.LastRowUsed()?.RowNumber() ?? 1;
        for (var row = 2; row <= lastRow; row++)
        {
            ValidateSplitTotalRow(
                transactionsWorksheet,
                splits,
                row,
                keyColumn,
                amountColumn,
                categoryColumn,
                skippedRows);
        }
    }

    private static bool TryGetSplitTotalColumns(
        HeaderMap headers,
        out int keyColumn,
        out int amountColumn,
        out int categoryColumn)
    {
        keyColumn = 0;
        amountColumn = 0;
        categoryColumn = 0;
        return headers.Columns.TryGetValue("Key", out keyColumn)
            && headers.Columns.TryGetValue("Amount", out amountColumn)
            && headers.Columns.TryGetValue("Category", out categoryColumn);
    }

    private static void ValidateSplitTotalRow(
        IXLWorksheet worksheet,
        IReadOnlyCollection<NativeSplitImportDto> splits,
        int row,
        int keyColumn,
        int amountColumn,
        int categoryColumn,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        if (!Guid.TryParse(worksheet.Cell(row, keyColumn).GetString().Trim(), out var transactionKey)
            || !worksheet.Cell(row, amountColumn).TryGetValue(out decimal transactionAmount))
        {
            return;
        }

        var category = worksheet.Cell(row, categoryColumn).GetString().Trim();
        if (!string.Equals(category, "SPLIT", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var splitTotal = splits
            .Where(split => split.TransactionKey == transactionKey)
            .Sum(split => split.Amount);
        if (splitTotal != transactionAmount)
        {
            skippedRows.Add(new DataImportIssueDto(row, "Amount", "split_sum_mismatch",
                "Split amounts must sum to the transaction amount.", true));
        }
    }

    private void ValidateTransactionReferences(IReadOnlyCollection<NativeSplitImportDto> splits,
        ImmutableArray<DataImportIssueDto>.Builder skippedRows)
    {
        if (_workbook is null || !_workbook.TryGetWorksheet("Transactions", out var transactionsWorksheet))
            return;

        var headers = ReadHeaders(transactionsWorksheet);
        var validTransactionKeys = GetValidTransactionKeys(transactionsWorksheet, headers);
        foreach (var split in splits)
        {
            if (!validTransactionKeys.Contains(split.TransactionKey))
                skippedRows.Add(new DataImportIssueDto(2, "TransactionKey", "transaction_key_mismatch",
                    "TransactionKey must reference a row in Transactions.", true));

            if (IsReferencedTransactionNonSplit(transactionsWorksheet, headers, split.TransactionKey))
                skippedRows.Add(new DataImportIssueDto(2, "TransactionKey", "non_split_transaction",
                    "Split rows may only reference transactions marked SPLIT.", true));
        }
    }

    private static HashSet<Guid> GetValidTransactionKeys(IXLWorksheet worksheet, HeaderMap headers)
    {
        var keys = new HashSet<Guid>();
        if (!headers.Columns.TryGetValue("Key", out var keyColumn))
            return keys;

        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;
        for (var row = 2; row <= lastRow; row++)
        {
            if (Guid.TryParse(worksheet.Cell(row, keyColumn).GetString().Trim(), out var key))
                keys.Add(key);
        }
        return keys;
    }

    private static bool IsReferencedTransactionNonSplit(IXLWorksheet worksheet, HeaderMap headers, Guid transactionKey)
    {
        if (!headers.Columns.TryGetValue("Key", out var keyColumn)
            || !headers.Columns.TryGetValue("Category", out var categoryColumn))
            return false;

        foreach (var row in worksheet.RowsUsed().Skip(1))
        {
            if (Guid.TryParse(row.Cell(keyColumn).GetString().Trim(), out var key)
                && key == transactionKey)
                return !string.Equals(row.Cell(categoryColumn).GetString().Trim(), "SPLIT", StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    private static HeaderMap ReadHeaders(IXLWorksheet worksheet)
    {
        var dict = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase); var names = new List<string>();
        foreach (var cell in worksheet.Row(1).CellsUsed()) { var name = cell.GetString().Trim(); if (name.Length > 0) { dict.TryAdd(name, cell.Address.ColumnNumber); names.Add(name); } }
        return new HeaderMap(dict, names);
    }
    private sealed record HeaderMap(Dictionary<string,int> Columns, IReadOnlyCollection<string> Names)
    { public bool Duplicate(string name) => Names.Count(value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase)) > 1; }
    private sealed record Analysis(IReadOnlyCollection<NativeSplitImportDto> Splits, IReadOnlyCollection<string> IgnoredColumns,
        IReadOnlyCollection<DataImportIssueDto> Errors, IReadOnlyCollection<DataImportIssueDto> SkippedRows)
    { public ImportWorksheetPreviewDto Preview(string name, string dataType) => new(name, dataType, Splits.Count, SkippedRows.Count(issue => !issue.IsFailure), IgnoredColumns, Errors, SkippedRows); }
}

internal static class SplitDictionaryExtensions
{
    public static HashSet<TValue> GetOrAdd<TKey, TValue>(this Dictionary<TKey, HashSet<TValue>> dictionary, TKey key)
        where TKey : notnull
    { if (!dictionary.TryGetValue(key, out var value)) { value = []; dictionary.Add(key, value); } return value; }
}
