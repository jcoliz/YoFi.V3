using ClosedXML.Excel;
using DotNetNuxt.Abstractions;
using Moq;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Services;
using YoFi.V3.Entities.Models;

namespace YoFi.V3.Tests.Unit.Application.TenantDataAdmin;

[TestFixture]
public class CustomReportExportWorksheetWriterTests
{
    [Test]
    public void PropertiesDescribeNativeWorksheet()
    {
        var writer = new CustomReportExportWorksheetWriter(Mock.Of<IDataProvider>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(writer.DataType, Is.EqualTo("CustomReports"));
            Assert.That(writer.WorksheetName, Is.EqualTo("CustomReports"));
            Assert.That(writer.FileNamePart, Is.EqualTo("custom-reports"));
            Assert.That(writer.SupportsDateFilter, Is.False);
        }
    }

    [Test]
    public async Task WriteAsync_WritesTenantReportsAndCount()
    {
        var reports = new[]
        {
            new CustomReport
            {
                TenantId = 42,
                Key = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                ReportId = "c-expenses-1",
                Name = "Household",
                CategoryScope = "Expenses",
                CategoryColumnHeader = "Expenses",
                DefaultDepth = 2,
                HasMonthColumns = true,
                IncludesUncategorized = true,
                SortDescending = true,
                CreatedAt = new DateTimeOffset(2025, 1, 1, 1, 2, 3, TimeSpan.Zero),
                ModifiedAt = new DateTimeOffset(2025, 1, 2, 4, 5, 6, TimeSpan.Zero)
            }
        };
        var data = new Mock<IDataProvider>();
        data.Setup(item => item.Get<CustomReport>())
            .Returns(reports.AsQueryable());
        data.Setup(item => item.ToListNoTrackingAsync(It.IsAny<IQueryable<CustomReport>>()))
            .Returns((IQueryable<CustomReport> query) => Task.FromResult(query.ToList()));
        var writer = new CustomReportExportWorksheetWriter(data.Object);
        using var workbook = new XLWorkbook();

        var counts = await writer.WriteAsync(workbook, 42, null, null, CancellationToken.None);

        var worksheet = workbook.Worksheet("CustomReports");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(counts, Is.EqualTo(new[] { new TenantDataExportCountDto("CustomReports", 1) }));
            Assert.That(worksheet.Cell(2, 1).GetString(),
                Is.EqualTo("11111111-1111-1111-1111-111111111111"));
            Assert.That(worksheet.Cell(2, 2).GetString(), Is.EqualTo("c-expenses-1"));
            Assert.That(worksheet.Cell(2, 3).GetString(), Is.EqualTo("Household"));
            Assert.That(worksheet.Cell(2, 6).GetValue<int>(), Is.EqualTo(2));
            Assert.That(worksheet.Cell(2, 7).GetString(), Is.EqualTo("TRUE"));
            Assert.That(worksheet.Cell(2, 8).GetString(), Is.EqualTo("TRUE"));
            Assert.That(worksheet.Cell(2, 9).GetString(), Is.EqualTo("TRUE"));
        }
    }

    [Test]
    public async Task WriteAsync_CancelledThrowsBeforeQuery()
    {
        var data = new Mock<IDataProvider>();
        var writer = new CustomReportExportWorksheetWriter(data.Object);
        using var workbook = new XLWorkbook();
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => writer.WriteAsync(workbook, 42, null, null, source.Token));
        data.Verify(item => item.Get<CustomReport>(), Times.Never);
    }
}
