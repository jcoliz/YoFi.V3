using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using YoFi.V3.Application.Features;
using YoFi.V3.Application.Services;
using YoFi.V3.Entities.Models;
using YoFi.V3.Entities.Tenancy.Models;
using YoFi.V3.Entities.Tenancy.Providers;
using YoFi.V3.Tests.Integration.Application.TestHelpers;

namespace YoFi.V3.Tests.Integration.Application;

[TestFixture]
public class CustomReportImportTests : FeatureTestBase
{
    private MemoryCache _cache = null!;
    private Tenant _targetTenant = null!;
    private Tenant _otherTenant = null!;
    private TenantDataImportFeature _service = null!;

    [SetUp]
    public new async Task SetUp()
    {
        await base.SetUp();
        _targetTenant = new Tenant
        {
            Name = "Custom report target",
            Description = "Custom report target",
            CreatedAt = DateTimeOffset.UtcNow
        };
        _otherTenant = new Tenant
        {
            Name = "Custom report other",
            Description = "Custom report other",
            CreatedAt = DateTimeOffset.UtcNow
        };
        _context.Tenants.AddRange(_targetTenant, _otherTenant);
        await _context.SaveChangesAsync();

        ITenantProvider tenantProvider = new TestTenantProvider
        {
            CurrentTenant = _targetTenant
        };
        _cache = new MemoryCache(new MemoryCacheOptions());
        var dataImport = new DataImportService(
            tenantProvider,
            _dataProvider,
            _cache,
            new RegexValidationService(),
            TimeProvider.System);
        _service = new TenantDataImportFeature(
            [new NativeYoFiV3WorkbookFormatDetector()],
            [new NativeYoFiCustomReportWorksheetHandler(
                dataImport,
                tenantProvider,
                _dataProvider)]);
    }

    [TearDown]
    public void DisposeCache() => _cache.Dispose();

    [Test]
    public async Task NativeCustomReportImport_CommitsValidRowsAndReportsCollisions()
    {
        // Given: existing key and report ID collisions plus a valid and invalid namespace row
        var existingKey = Guid.Parse("11111111-1111-1111-1111-111111111111");
        _context.CustomReports.AddRange(
            new CustomReport
            {
                TenantId = _targetTenant.Id,
                Key = existingKey,
                ReportId = "c-existing-1",
                Name = "Existing",
                CategoryScope = "Expenses",
                CategoryColumnHeader = "Expenses",
                DefaultDepth = 1,
                HasMonthColumns = false,
                IncludesUncategorized = true,
                SortDescending = false,
                CreatedAt = DateTimeOffset.UtcNow,
                ModifiedAt = DateTimeOffset.UtcNow
            },
            new CustomReport
            {
                TenantId = _otherTenant.Id,
                ReportId = "c-shared-1",
                Name = "Other tenant",
                CategoryScope = "*",
                CategoryColumnHeader = "Category",
                DefaultDepth = 1,
                HasMonthColumns = false,
                IncludesUncategorized = true,
                SortDescending = false,
                CreatedAt = DateTimeOffset.UtcNow,
                ModifiedAt = DateTimeOffset.UtcNow
            });
        await _context.SaveChangesAsync();

        var file = NamedWorkbook(
            ("CustomReports",
             [
                 "Key", "ReportId", "Name", "CategoryScope",
                 "CategoryColumnHeader", "DefaultDepth", "HasMonthColumns",
                 "IncludesUncategorized", "SortDescending"
             ],
             [
                 [existingKey.ToString("D"), "c-key-collision-1", "Key collision",
                  "*", "Category", 1, false, true, false],
                 ["", "c-existing-1", "ID collision",
                  "Expenses", "Expenses", 1, false, true, false],
                 ["", "c-valid-1", "Valid",
                  "Home", "Household", 2, true, false, true],
                 ["", "expenses-1", "Invalid namespace",
                  "*", "Category", 1, false, true, false]
             ]));

        // When: the native workbook is previewed and imported
        var preview = _service.Preview(file);
        var result = await _service.ImportAsync(file, preview.Sha256);
        _context.ChangeTracker.Clear();

        // Then: valid rows create, collisions and namespace rows are reported
        var targetReports = await _context.CustomReports
            .Where(report => report.TenantId == _targetTenant.Id)
            .OrderBy(report => report.ReportId)
            .ToListAsync();
        var worksheet = result.Worksheets.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.Worksheets.Single().ValidRecordCount, Is.EqualTo(3));
            Assert.That(preview.Worksheets.Single().FailedRecordCount, Is.EqualTo(1));
            Assert.That(worksheet.Created, Is.EqualTo(1));
            Assert.That(worksheet.Updated, Is.Zero);
            Assert.That(worksheet.Failed, Is.EqualTo(3));
            var issues = worksheet.Issues ?? [];
            Assert.That(issues.Count(issue => issue.IsFailure), Is.EqualTo(3));
            Assert.That(issues.Any(issue => issue.Code == "existing_key"), Is.True);
            Assert.That(issues.Any(issue => issue.Code == "existing_report_id"), Is.True);
            Assert.That(issues.Any(issue => issue.Code == "invalid_value"), Is.True);
            Assert.That(targetReports.Select(report => report.ReportId),
                Is.EqualTo(new[] { "c-existing-1", "c-valid-1" }));
            Assert.That(await _context.CustomReports.CountAsync(report =>
                report.TenantId == _otherTenant.Id), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task NativeCustomReportImport_RollsBackUnexpectedPersistenceFailure()
    {
        // Given: a valid custom report workbook and a database insert trigger
        await _context.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION reject_custom_reports() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'Injected custom-report persistence failure';
            END;
            $$;
            CREATE TRIGGER reject_custom_reports BEFORE INSERT ON "CustomReports"
            FOR EACH ROW EXECUTE FUNCTION reject_custom_reports();
            """);
        var file = NamedWorkbook(
            ("CustomReports",
             [
                 "Key", "ReportId", "Name", "CategoryScope",
                 "CategoryColumnHeader", "DefaultDepth", "HasMonthColumns",
                 "IncludesUncategorized", "SortDescending"
             ],
             [
                 ["", "c-valid-1", "Valid",
                  "Home", "Household", 2, true, false, true]
             ]));
        var preview = _service.Preview(file);

        // When/Then: PostgreSQL failure propagates and no report commits
        await Assert.ThrowsAsync<DbUpdateException>(
            () => _service.ImportAsync(file, preview.Sha256));
        _context.ChangeTracker.Clear();
        Assert.That(await _context.CustomReports.CountAsync(), Is.Zero);
    }

    private static byte[] NamedWorkbook(params (string Name, string[] Headers, object[][] Rows)[] worksheets)
    {
        using var workbook = new XLWorkbook();
        foreach (var worksheet in worksheets)
        {
            var sheet = workbook.Worksheets.Add(worksheet.Name);
            SetRow(sheet, 1, worksheet.Headers);
            for (var index = 0; index < worksheet.Rows.Length; index++)
            {
                SetRow(sheet, index + 2, worksheet.Rows[index]);
            }
        }
        var metadata = workbook.Worksheets.Add("Metadata");
        SetRow(metadata, 1, ["Name", "Value"]);
        SetRow(metadata, 2, ["Format", "YoFi.V3"]);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void SetRow(IXLWorksheet worksheet, int rowNumber, object[] values)
    {
        for (var index = 0; index < values.Length; index++)
        {
            var value = values[index];
            switch (value)
            {
                case bool boolean:
                    worksheet.Cell(rowNumber, index + 1).Value = boolean;
                    break;
                case int integer:
                    worksheet.Cell(rowNumber, index + 1).Value = integer;
                    break;
                default:
                    worksheet.Cell(rowNumber, index + 1).Value =
                        value?.ToString() ?? string.Empty;
                    break;
            }
        }
    }

    private sealed class TestTenantProvider : ITenantProvider
    {
        public required Tenant CurrentTenant { get; init; }
    }
}
