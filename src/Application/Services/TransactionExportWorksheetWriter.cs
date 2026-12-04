using ClosedXML.Excel;
using DotNetNuxt.Abstractions;
using YoFi.V3.Application.Dto;
using YoFi.V3.Entities.Models;

namespace YoFi.V3.Application.Services;

/// <summary>Writes tenant transactions and their splits to related workbook worksheets.</summary>
/// <param name="dataProvider">Tenant-scoped persistence provider.</param>
public sealed class TransactionExportWorksheetWriter(IDataProvider dataProvider) : IExportWorksheetWriter
{
    /// <inheritdoc />
    public string DataType => "Transactions";

    /// <inheritdoc />
    public string WorksheetName => "Transactions";

    /// <inheritdoc />
    public string FileNamePart => "transactions";

    /// <inheritdoc />
    public bool SupportsDateFilter => true;

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<TenantDataExportCountDto>> WriteAsync(
        XLWorkbook workbook,
        long tenantId,
        DateOnly? startDate,
        DateOnly? endDate,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var transactions = await ReadTransactionsAsync(
            tenantId,
            startDate,
            endDate,
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var transactionKeysById = transactions.ToDictionary(transaction => transaction.Id, transaction => transaction.Key);
        var splitsByTransactionId = await ReadSplitsAsync(
            transactionKeysById.Keys,
            cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        WriteTransactionWorksheet(workbook, transactions, splitsByTransactionId);
        var exportedSplits = WriteSplitsWorksheet(workbook, transactionKeysById, splitsByTransactionId);

        return
        [
            new TenantDataExportCountDto(DataType, transactions.Count),
            new TenantDataExportCountDto("Splits", exportedSplits.Length)
        ];
    }

    private async Task<IReadOnlyCollection<TransactionExportRow>> ReadTransactionsAsync(
        long tenantId,
        DateOnly? startDate,
        DateOnly? endDate,
        CancellationToken cancellationToken)
    {
        var transactionQuery = dataProvider.Get<Transaction>()
            .Where(transaction => transaction.TenantId == tenantId);

        if (startDate is { } from)
        {
            transactionQuery = transactionQuery.Where(transaction => transaction.Date >= from);
        }

        if (endDate is { } to)
        {
            transactionQuery = transactionQuery.Where(transaction => transaction.Date <= to);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return await dataProvider.ToListNoTrackingAsync(transactionQuery
            .OrderBy(transaction => transaction.Date)
            .ThenBy(transaction => transaction.Key)
            .Select(transaction => new TransactionExportRow(
                transaction.Id,
                transaction.Key,
                transaction.Date,
                transaction.Payee,
                transaction.Amount,
                transaction.Source,
                transaction.ExternalId,
                transaction.Memo)));
    }

    private async Task<IReadOnlyDictionary<int, IReadOnlyCollection<SplitExportRow>>> ReadSplitsAsync(
        IEnumerable<int> transactionIds,
        CancellationToken cancellationToken)
    {
        var ids = transactionIds.ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<int, IReadOnlyCollection<SplitExportRow>>();
        }

        cancellationToken.ThrowIfCancellationRequested();
        var splits = await dataProvider.ToListNoTrackingAsync(dataProvider.Get<Split>()
            .Where(split => ids.Contains(split.TransactionId))
            .OrderBy(split => split.TransactionId)
            .ThenBy(split => split.Order)
            .ThenBy(split => split.Key)
            .Select(split => new SplitExportRow(
                split.Key,
                split.TransactionId,
                split.Amount,
                split.Category,
                split.Memo,
                split.Order)));

        return splits
            .GroupBy(split => split.TransactionId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyCollection<SplitExportRow>)group.ToArray());
    }

    private void WriteTransactionWorksheet(
        XLWorkbook workbook,
        IReadOnlyCollection<TransactionExportRow> transactions,
        IReadOnlyDictionary<int, IReadOnlyCollection<SplitExportRow>> splitsByTransactionId)
    {
        var worksheet = workbook.Worksheets.Add(WorksheetName);
        SetHeaders(worksheet, "Key", "Date", "Payee", "Amount", "Source", "ExternalId", "Memo", "Category");
        for (var index = 0; index < transactions.Count; index++)
        {
            var transaction = transactions.ElementAt(index);
            var splits = splitsByTransactionId.GetValueOrDefault(transaction.Id, []);
            WriteTransactionRow(worksheet, index + 2, transaction, splits);
        }
    }

    private static void WriteTransactionRow(
        IXLWorksheet worksheet,
        int row,
        TransactionExportRow transaction,
        IReadOnlyCollection<SplitExportRow> splits)
    {
        worksheet.Cell(row, 1).Value = transaction.Key.ToString("D");
        worksheet.Cell(row, 2).Value = transaction.Date.ToDateTime(TimeOnly.MinValue);
        worksheet.Cell(row, 3).Value = transaction.Payee;
        worksheet.Cell(row, 4).Value = transaction.Amount;
        worksheet.Cell(row, 5).Value = transaction.Source ?? string.Empty;
        worksheet.Cell(row, 6).Value = transaction.ExternalId ?? string.Empty;
        worksheet.Cell(row, 7).Value = transaction.Memo ?? string.Empty;
        worksheet.Cell(row, 8).Value = splits.Count switch
        {
            0 => string.Empty,
            1 => splits.Single().Category,
            _ => "SPLIT"
        };
    }

    private static SplitExportRow[] WriteSplitsWorksheet(
        XLWorkbook workbook,
        IReadOnlyDictionary<int, Guid> transactionKeysById,
        IReadOnlyDictionary<int, IReadOnlyCollection<SplitExportRow>> splitsByTransactionId)
    {
        var worksheet = workbook.Worksheets.Add("Splits");
        SetHeaders(worksheet, "Key", "TransactionKey", "Amount", "Category", "Memo", "Order");
        var exportedSplits = splitsByTransactionId.Values
            .Where(splits => splits.Count > 1)
            .SelectMany(splits => splits)
            .ToArray();

        for (var index = 0; index < exportedSplits.Length; index++)
        {
            var row = index + 2;
            var split = exportedSplits[index];
            worksheet.Cell(row, 1).Value = split.Key.ToString("D");
            worksheet.Cell(row, 2).Value = transactionKeysById[split.TransactionId].ToString("D");
            worksheet.Cell(row, 3).Value = split.Amount;
            worksheet.Cell(row, 4).Value = split.Category;
            worksheet.Cell(row, 5).Value = split.Memo ?? string.Empty;
            worksheet.Cell(row, 6).Value = split.Order;
        }

        return exportedSplits;
    }

    private static void SetHeaders(IXLWorksheet worksheet, params string[] headers)
    {
        for (var index = 0; index < headers.Length; index++)
        {
            worksheet.Cell(1, index + 1).Value = headers[index];
        }
    }

    internal sealed record TransactionExportRow(
        int Id,
        Guid Key,
        DateOnly Date,
        string Payee,
        decimal Amount,
        string? Source,
        string? ExternalId,
        string? Memo);

    internal sealed record SplitExportRow(
        Guid Key,
        int TransactionId,
        decimal Amount,
        string Category,
        string? Memo,
        int Order);
}
