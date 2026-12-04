using ClosedXML.Excel;

namespace YoFi.V3.Application.Services;

/// <summary>Detects a native YoFi.V3 workbook from an authoritative Metadata Format marker.</summary>
public sealed class NativeYoFiV3WorkbookFormatDetector : IWorkbookImportFormatDetector
{
    /// <inheritdoc />
    public string FormatId => "yofi.v3";

    /// <inheritdoc />
    public bool CanDetect(XLWorkbook workbook)
    {
        var worksheet = FindMetadataWorksheet(workbook);
        if (worksheet is null)
            return false;
        if (!TryGetMarkerColumns(worksheet, out var nameColumn, out var valueColumn))
            return false;

        var markers = ReadFormatMarkers(worksheet, nameColumn, valueColumn);
        return markers.Count == 1 && string.Equals(markers[0], "YoFi.V3", StringComparison.Ordinal);
    }

    private static IXLWorksheet? FindMetadataWorksheet(XLWorkbook workbook)
    {
        return workbook.Worksheets.FirstOrDefault(item =>
            string.Equals(item.Name, "Metadata", StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryGetMarkerColumns(
        IXLWorksheet worksheet,
        out int nameColumn,
        out int valueColumn)
    {
        var headers = worksheet.Row(1).CellsUsed()
            .Select(cell => (Name: cell.GetString().Trim(), Column: cell.Address.ColumnNumber))
            .ToArray();
        var nameColumns = headers
            .Where(header => string.Equals(header.Name, "Name", StringComparison.OrdinalIgnoreCase))
            .Select(header => header.Column)
            .ToArray();
        var valueColumns = headers
            .Where(header => string.Equals(header.Name, "Value", StringComparison.OrdinalIgnoreCase))
            .Select(header => header.Column)
            .ToArray();

        nameColumn = nameColumns.Length == 1 ? nameColumns[0] : 0;
        valueColumn = valueColumns.Length == 1 ? valueColumns[0] : 0;
        return nameColumns.Length == 1 && valueColumns.Length == 1;
    }

    private static IReadOnlyList<string> ReadFormatMarkers(
        IXLWorksheet worksheet,
        int nameColumn,
        int valueColumn)
    {
        var markers = new List<string>();
        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;
        for (var row = 2; row <= lastRow; row++)
        {
            if (worksheet.Row(row).IsEmpty())
                continue;
            if (!string.Equals(
                worksheet.Cell(row, nameColumn).GetString().Trim(),
                "Format",
                StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            markers.Add(worksheet.Cell(row, valueColumn).GetString().Trim());
        }

        return markers;
    }
}
