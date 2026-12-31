using ClosedXML.Excel;
using DotNetNuxt.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using YoFi.V3.Application.Services;
using YoFi.V3.Entities.Models;
using YoFi.V3.Tests.Unit.TestHelpers;

namespace YoFi.V3.Tests.Unit.Application.TenantDataAdmin;

[TestFixture]
public class NativeYoFiCustomReportWorksheetHandlerTests
{
    private Mock<IDataProvider> _data = null!;
    private MemoryCache _cache = null!;
    private NativeYoFiCustomReportWorksheetHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _data = new Mock<IDataProvider>();
        _cache = new MemoryCache(new MemoryCacheOptions());
        var tenant = new TestTenantProvider();
        tenant.CurrentTenant.Id = 42;
        var service = new DataImportService(
            tenant,
            _data.Object,
            _cache,
            new RegexValidationService(),
            TimeProvider.System);
        _handler = new NativeYoFiCustomReportWorksheetHandler(
            service,
            tenant,
            _data.Object);
    }

    [TearDown]
    public void TearDown() => _cache.Dispose();

    [Test]
    public void Metadata_IdentifiesNativeCustomReportWorksheet()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_handler.FormatId, Is.EqualTo("yofi.v3"));
            Assert.That(_handler.WorksheetName, Is.EqualTo("CustomReports"));
            Assert.That(_handler.DataType, Is.EqualTo("CustomReports"));
            Assert.That(_handler.DependencyOrder, Is.EqualTo(100));
            Assert.That(_handler.RequiresWorksheetNames, Is.Empty);
        }
    }

    [Test]
    public void Preview_ValidRowsMapAllDefinitionFields()
    {
        using var workbook = Workbook(
            ["Key", "ReportId", "Name", "CategoryScope", "CategoryColumnHeader",
             "DefaultDepth", "HasMonthColumns", "IncludesUncategorized",
             "SortDescending", "Extra"],
            [
                [Guid.NewGuid().ToString(), "c-expenses-1", "Household",
                 " home ", "Household", 2, true, true, true, "ignored"]
            ]);

        var preview = _handler.Preview(workbook.Worksheet("CustomReports"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.ValidRecordCount, Is.EqualTo(1));
            Assert.That(preview.Errors, Is.Empty);
            Assert.That(preview.IgnoredColumns, Is.EqualTo(["Extra"]));
            Assert.That(preview.CanImport, Is.True);
        }
    }

    [Test]
    public void Preview_InvalidNamespaceAndDepthReportRowFailures()
    {
        using var workbook = Workbook(
            ["ReportId", "Name", "CategoryScope", "CategoryColumnHeader",
             "DefaultDepth", "HasMonthColumns", "IncludesUncategorized",
             "SortDescending"],
            [
                ["expenses-1", "", "", "", 5, true, false, false],
                ["c-valid-1", "Valid", "*", "Category", 1, false, true, false]
            ]);

        var preview = _handler.Preview(workbook.Worksheet("CustomReports"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.ValidRecordCount, Is.EqualTo(1));
            Assert.That(preview.FailedRecordCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(preview.SkippedRows.Any(issue =>
                issue.Field == nameof(YoFi.V3.Application.Dto.CustomReportDefinitionEditDto.Id)), Is.True);
        }
    }

    [Test]
    public void Preview_DuplicateKeyAndFormulaKeyReportRowFailures()
    {
        var key = Guid.Parse("11111111-1111-1111-1111-111111111111");
        using var workbook = Workbook(
            ["Key", "ReportId", "Name", "CategoryScope", "CategoryColumnHeader",
             "DefaultDepth", "HasMonthColumns", "IncludesUncategorized",
             "SortDescending"],
            [
                [key.ToString(), "c-one-1", "One", "*", "Category", 1, false, true, false],
                [key.ToString(), "c-two-1", "Two", "*", "Category", 1, false, true, false]
            ]);
        workbook.Worksheet("CustomReports").Cell(4, 1).Value = "unused";
        workbook.Worksheet("CustomReports").Cell(2, 1).FormulaA1 = "\"formula\"";

        var preview = _handler.Preview(workbook.Worksheet("CustomReports"));

        Assert.That(preview.SkippedRows.Any(issue =>
            issue.Code == "formula_not_allowed" || issue.Code == "duplicate_key"), Is.True);
    }

    [Test]
    public void Preview_MissingAndDuplicateHeadersReportSchemaErrors()
    {
        using var workbook = Workbook(
            ["ReportId", "ReportId", "Name", "CategoryScope", "CategoryColumnHeader",
             "DefaultDepth", "HasMonthColumns", "IncludesUncategorized"],
            []);

        var preview = _handler.Preview(workbook.Worksheet("CustomReports"));

        Assert.That(preview.Errors.Any(issue =>
            issue.Field == "ReportId" && issue.Code == "missing_or_duplicate_header"), Is.True);
        Assert.That(preview.Errors.Any(issue =>
            issue.Field == "SortDescending" && issue.Code == "missing_or_duplicate_header"), Is.True);
    }

    [Test]
    public void Preview_InvalidKeysAndDuplicateReportIdsReportRowFailures()
    {
        var key = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var secondKey = Guid.Parse("22222222-2222-2222-2222-222222222222");
        using var workbook = Workbook(
            ["Key", "ReportId", "Name", "CategoryScope", "CategoryColumnHeader",
             "DefaultDepth", "HasMonthColumns", "IncludesUncategorized",
             "SortDescending"],
            [
                ["not-a-guid", "c-invalid-key-1", "Invalid key", "*", "Category", 1, false, true, false],
                [key.ToString(), "c-same-1", "First", "*", "Category", 1, false, true, false],
                [secondKey.ToString(), "c-same-1", "Duplicate", "*", "Category", 1, false, true, false],
                [key.ToString(), "c-dup-key-1", "Duplicate key", "*", "Category", 1, false, true, false]
            ]);

        var preview = _handler.Preview(workbook.Worksheet("CustomReports"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.SkippedRows.Any(issue =>
                issue.Field == "Key" && issue.Code == "invalid_guid"), Is.True);
            Assert.That(preview.SkippedRows.Any(issue =>
                issue.Field == "Key" && issue.Code == "duplicate_key"), Is.True);
            Assert.That(preview.SkippedRows.Any(issue =>
                issue.Field == "ReportId" && issue.Code == "duplicate_report_id"), Is.True);
        }
    }

    [Test]
    public void Preview_FormulasAndInvalidFieldTypesReportRowFailures()
    {
        using var workbook = Workbook(
            ["ReportId", "Name", "CategoryScope", "CategoryColumnHeader",
             "DefaultDepth", "HasMonthColumns", "IncludesUncategorized",
             "SortDescending"],
            [
                [123, "Numeric ID", "*", "Category", 1, false, true, false],
                ["c-formula-1", "Formula scope", "*", "Category", 1, false, true, false],
                ["c-depth-1", "Formula depth", "*", "Category", 1, false, true, false],
                ["c-bool-1", "Formula bool", "*", "Category", 1, false, true, false],
                ["c-invalid-bool-1", "Invalid bool", "*", "Category", 1, "maybe", true, false]
            ]);
        var worksheet = workbook.Worksheet("CustomReports");
        worksheet.Cell(3, 3).FormulaA1 = "\"*\"";
        worksheet.Cell(4, 5).FormulaA1 = "1";
        worksheet.Cell(5, 6).FormulaA1 = "FALSE";

        var preview = _handler.Preview(worksheet);

        Assert.That(preview.SkippedRows.Any(issue =>
            issue.Code == "invalid_value"), Is.True);
        Assert.That(preview.FailedRecordCount, Is.GreaterThanOrEqualTo(3));
    }

    [Test]
    public async Task Import_BlankKeyCreatesValidReportAndNoExistingKeyQuery()
    {
        _data.Setup(data => data.Get<CustomReport>())
            .Returns(Array.Empty<CustomReport>().AsQueryable());
        _data.Setup(data => data.ToListAsync(It.IsAny<IQueryable<Guid>>()))
            .Returns((IQueryable<Guid> query) => Task.FromResult(query.ToList()));
        _data.Setup(data => data.ToListAsync(It.IsAny<IQueryable<string>>()))
            .Returns((IQueryable<string> query) => Task.FromResult(query.ToList()));
        _data.Setup(data => data.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        using var workbook = Workbook(
            ["Key", "ReportId", "Name", "CategoryScope", "CategoryColumnHeader",
             "DefaultDepth", "HasMonthColumns", "IncludesUncategorized",
             "SortDescending"],
            [
                ["", "c-expenses-1", "Expenses", "expenses", "Expenses",
                 1, "FALSE", "TRUE", "TRUE"]
            ]);

        var result = await _handler.ImportAsync(
            workbook.Worksheet("CustomReports"),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Created, Is.EqualTo(1));
            Assert.That(result.Failed, Is.Zero);
            _data.Verify(data => data.AddRange(It.IsAny<IReadOnlyCollection<IModel>>()),
                Times.Once);
        }
    }

    [Test]
    public async Task Import_CollisionRowsAreSkippedAndValidRowIsCreated()
    {
        var existingKey = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var existing = new CustomReport
        {
            TenantId = 42,
            Key = existingKey,
            ReportId = "c-existing-1",
            Name = "Existing",
            CategoryScope = "Expenses",
            CategoryColumnHeader = "Expenses",
            DefaultDepth = 1
        };
        _data.Setup(data => data.Get<CustomReport>())
            .Returns(new[] { existing }.AsQueryable());
        _data.Setup(data => data.ToListAsync(It.IsAny<IQueryable<Guid>>()))
            .Returns((IQueryable<Guid> query) => Task.FromResult(query.ToList()));
        _data.Setup(data => data.ToListAsync(It.IsAny<IQueryable<string>>()))
            .Returns((IQueryable<string> query) => Task.FromResult(query.ToList()));
        _data.Setup(data => data.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        using var workbook = Workbook(
            ["Key", "ReportId", "Name", "CategoryScope", "CategoryColumnHeader",
             "DefaultDepth", "HasMonthColumns", "IncludesUncategorized",
             "SortDescending"],
            [
                [existingKey.ToString(), "c-new-1", "Key Collision",
                 "*", "Category", 1, false, true, false],
                ["", "c-existing-1", "Id Collision",
                 "Expenses", "Expenses", 1, false, true, false],
                ["", "c-valid-1", "Valid",
                 "Home", "Household", 2, true, false, true]
            ]);

        var result = await _handler.ImportAsync(
            workbook.Worksheet("CustomReports"),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Created, Is.EqualTo(1));
            Assert.That(result.Failed, Is.EqualTo(2));
            var issues = result.Issues ?? [];
            Assert.That(issues.Count(issue => issue.IsFailure), Is.EqualTo(2));
            Assert.That(issues.Any(issue => issue.Code == "existing_key"), Is.True);
            Assert.That(issues.Any(issue => issue.Code == "existing_report_id"), Is.True);
        }
    }

    [Test]
    public async Task Import_InvalidWorksheetThrowsBeforePersistence()
    {
        using var workbook = Workbook(
            ["ReportId", "Name"],
            [["c-expenses-1", "Household"]]);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _handler.ImportAsync(
                workbook.Worksheet("CustomReports"),
                CancellationToken.None));
        _data.Verify(data =>
            data.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static XLWorkbook Workbook(
        IReadOnlyCollection<object> headers,
        IReadOnlyCollection<IReadOnlyCollection<object>> rows)
    {
        var workbook = new XLWorkbook();
        var worksheet = workbook.AddWorksheet("CustomReports");
        var headerIndex = 1;
        foreach (var header in headers)
        {
            worksheet.Cell(1, headerIndex++).Value = header.ToString();
        }
        var rowIndex = 2;
        foreach (var row in rows)
        {
            var columnIndex = 1;
            foreach (var value in row)
            {
                switch (value)
                {
                    case string text:
                        worksheet.Cell(rowIndex, columnIndex).Value = text;
                        break;
                    case bool boolean:
                        worksheet.Cell(rowIndex, columnIndex).Value = boolean;
                        break;
                    case int integer:
                        worksheet.Cell(rowIndex, columnIndex).Value = integer;
                        break;
                    default:
                        worksheet.Cell(rowIndex, columnIndex).Value = value?.ToString() ?? string.Empty;
                        break;
                }
                columnIndex++;
            }
            rowIndex++;
        }
        return workbook;
    }
}
