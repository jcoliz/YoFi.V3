using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using YoFi.V3.Application.Dto;
using YoFi.V3.Data;
using YoFi.V3.Entities.Models;
using YoFi.V3.Entities.Tenancy.Models;
using YoFi.V3.Tests.Integration.Controller.TestHelpers;

namespace YoFi.V3.Tests.Integration.Controller;

[TestFixture]
public class ReportsControllerTests : AuthenticatedTestBase
{
    [TestCase(TenantRole.Viewer)]
    [TestCase(TenantRole.Editor)]
    [TestCase(TenantRole.Owner)]
    public async Task GetAvailableYears_WithTenantAccess_ReturnsYearDiscoveryContract(TenantRole role)
    {
        var tenantKey = await CreateTestTenantAsync("Report years contract");
        using var client = CreateMultiTenantClient((tenantKey, role));
        var yearBeforeRequest = DateTimeOffset.UtcNow.Year;

        var response = await client.GetAsync($"/api/tenant/{tenantKey}/reports/years");
        var content = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(content);
        var result = JsonSerializer.Deserialize<ReportYearsDto>(content, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
            Assert.That(document.RootElement.EnumerateObject().Select(property => property.Name),
                Is.EquivalentTo(new[] { "years", "defaultYear" }));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.DefaultYear, Is.InRange(yearBeforeRequest, DateTimeOffset.UtcNow.Year));
            Assert.That(result.Years, Is.EqualTo(new[] { result.DefaultYear }));
        }
    }

    [Test]
    public async Task GetAvailableYears_WithoutAuthentication_ReturnsUnauthorized()
    {
        using var factory = new BaseTestWebApplicationFactory(useTestAuthentication: false);
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/tenant/{_testTenantKey}/reports/years");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task GetAvailableYears_WithoutTenantAccess_ReturnsForbidden()
    {
        var unrelatedTenantKey = await CreateTestTenantAsync("Unrelated years tenant");
        using var client = CreateMultiTenantClient((unrelatedTenantKey, TenantRole.Viewer));

        var response = await client.GetAsync($"/api/tenant/{_testTenantKey}/reports/years");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task GetAvailableYears_WithTransactions_ReturnsRangeSeparateFromDefaultYear()
    {
        var tenantKey = await CreateTestTenantAsync("Report year bounds contract");
        using var client = CreateMultiTenantClient((tenantKey, TenantRole.Viewer));
        await AddReportSplitAsync(2032, "Income:Salary", 100m, tenantKey);
        await AddReportSplitAsync(2035, "Income:Salary", 200m, tenantKey);

        var response = await client.GetAsync($"/api/tenant/{tenantKey}/reports/years");
        var result = await response.Content.ReadFromJsonAsync<ReportYearsDto>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.FirstTransactionYear, Is.EqualTo(2032));
            Assert.That(result!.LastTransactionYear, Is.EqualTo(2035));
            Assert.That(result.Years, Is.EqualTo(result.Years.OrderDescending()));
            Assert.That(result.Years, Does.Contain(2032));
            Assert.That(result.Years, Does.Contain(2035));
            Assert.That(result.Years, Does.Contain(result.DefaultYear));
        }
    }

    [Test]
    public async Task GetAvailableReports_AsViewer_ReturnsBuiltInCatalog()
    {
        SwitchToViewer();

        var response = await _client.GetAsync($"/api/tenant/{_testTenantKey}/reports/available");
        var reports = await response.Content.ReadFromJsonAsync<ReportDefinitionDto[]>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(reports, Has.Length.EqualTo(11));
            Assert.That(reports!.Select(report => report.Id), Does.Contain("income"));
            Assert.That(reports!.Select(report => report.Id), Does.Contain("all-detail"));
        }
    }

    [Test]
    public async Task GetSummary_AsViewer_ReturnsOrderedAnnualSections()
    {
        var tenantKey = await CreateTestTenantAsync("Report summary controller tenant");
        using var client = CreateMultiTenantClient((tenantKey, TenantRole.Viewer));
        await AddReportSplitAsync(2034, "Income:Salary", 1000m, tenantKey);
        await AddReportSplitAsync(2034, "Taxes:Federal", -250m, tenantKey);
        await AddReportSplitAsync(2034, "Food:Groceries", -600m, tenantKey);
        await AddReportSplitAsync(2034, "Savings:Emergency", -200m, tenantKey);

        var response = await client.GetAsync(
            $"/api/tenant/{tenantKey}/reports/summary?year=2034");
        var summary = await response.Content.ReadFromJsonAsync<ReportSummaryResultDto>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(summary, Is.Not.Null);
            Assert.That(summary!.Year, Is.EqualTo(2034));
            Assert.That(summary.LeftSections.Select(section => section.Id),
                Is.EqualTo(new[] { "income", "taxes", "net-income" }));
            Assert.That(summary.RightSections.Select(section => section.Id),
                Is.EqualTo(new[] { "expenses", "savings", "net-savings" }));
            Assert.That(summary.LeftSections.Select(section => section.DetailReportId),
                Is.EqualTo(new[] { "income-detail", "taxes-detail", null }));
            Assert.That(summary.RightSections.Select(section => section.DetailReportId),
                Is.EqualTo(new[] { "expenses-detail", "savings-detail", null }));
            Assert.That(summary.LeftSections.Select(section => section.PercentageLabel),
                Is.EqualTo(new[] { "% Total", "% Total", "% of Income" }));
            Assert.That(summary.RightSections.Select(section => section.PercentageLabel),
                Is.EqualTo(new[] { "% Total", "% Total", "% of Net Income" }));
            Assert.That(summary.LeftSections.Select(section => section.Report.Totals.AnnualTotal),
                Is.EqualTo(new[] { 1000m, -250m, 750m }));
            Assert.That(summary.RightSections.Select(section => section.Report.Totals.AnnualTotal),
                Is.EqualTo(new[] { -600m, -200m, 150m }));
            Assert.That(summary.LeftSections.Concat(summary.RightSections)
                .SelectMany(section => section.Report.Rows)
                .All(row => row.MonthlyAmounts is null),
                Is.True);
            Assert.That(summary.LeftSections.Concat(summary.RightSections)
                .All(section => section.Report.Totals.MonthlyAmounts is null),
                Is.True);
        }
    }

    [Test]
    public async Task GetSummary_WithoutAuthentication_ReturnsUnauthorized()
    {
        using var factory = new BaseTestWebApplicationFactory(useTestAuthentication: false);
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/tenant/{_testTenantKey}/reports/summary");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task GetSummary_WithoutTenantAccess_ReturnsForbidden()
    {
        var unrelatedTenantKey = await CreateTestTenantAsync("Unrelated summary tenant");
        using var client = CreateMultiTenantClient((unrelatedTenantKey, TenantRole.Viewer));

        var response = await client.GetAsync($"/api/tenant/{_testTenantKey}/reports/summary");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [TestCase("year=0")]
    [TestCase("year=not-a-year")]
    public async Task GetSummary_InvalidYear_Returns400ProblemDetails(string query)
    {
        SwitchToViewer();

        var response = await _client.GetAsync(
            $"/api/tenant/{_testTenantKey}/reports/summary?{query}");
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Extensions.ContainsKey("traceId"), Is.True);
        }
    }

    [Test]
    public async Task GetReport_AsViewer_ReturnsTypedReportForRequestedYear()
    {
        SwitchToViewer();
        await AddIncomeSplitAsync(2034, "Controller Test Income", 125.50m);

        var response = await _client.GetAsync(
            $"/api/tenant/{_testTenantKey}/reports/income-detail?year=2034");
        var report = await response.Content.ReadFromJsonAsync<ReportResultDto>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(report, Is.Not.Null);
            Assert.That(report!.Id, Is.EqualTo("income-detail"));
            Assert.That(report.CategoryRoot, Is.EqualTo("Income"));
            Assert.That(report.Year, Is.EqualTo(2034));
            Assert.That(report.HasMonthColumns, Is.True);
            Assert.That(report.Rows.Single(row => row.CategoryPath == "Income:Controller Test Income").AnnualTotal,
                Is.EqualTo(126m));
            Assert.That(report.Rows.Single(row => row.CategoryPath == "Income:Controller Test Income").CategoryName,
                Is.EqualTo("Controller Test Income"));
            Assert.That(report.Totals.AnnualTotal, Is.EqualTo(126m));
        }
    }

    [Test]
    public async Task GetReport_AsViewer_AppliesDisplayOverrides()
    {
        var tenantKey = await CreateTestTenantAsync("Report display override tenant");
        using var client = CreateMultiTenantClient((tenantKey, TenantRole.Viewer));
        await AddIncomeSplitAsync(2034, "Controller Override", 125.50m, tenantKey);

        // Given: A Viewer can read reports and data exists in the selected tenant
        // When: Requesting effective depth and annual-only display settings
        var response = await client.GetAsync(
            $"/api/tenant/{tenantKey}/reports/income-detail?year=2034&displayDepth=1&showMonths=false");
        var report = await response.Content.ReadFromJsonAsync<ReportResultDto>();

        // Then: The controller forwards both overrides and the effective response is returned
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(report, Is.Not.Null);
            Assert.That(report!.DisplayDepth, Is.EqualTo(1));
            Assert.That(report.HasMonthColumns, Is.False);
            Assert.That(report.Rows.Select(row => row.CategoryPath),
                Is.EqualTo(new[] { "Income:Controller Override" }));
            Assert.That(report.Rows.All(row => row.MonthlyAmounts is null), Is.True);
            Assert.That(report.Totals.MonthlyAmounts, Is.Null);
            Assert.That(report.Totals.AnnualTotal, Is.EqualTo(126m));
            Assert.That(report.PeriodMode, Is.EqualTo(ReportPeriodMode.Annual));
        }
    }

    [Test]
    public async Task GetReport_AsViewer_ReturnsMultiYearColumnsAndRangeTotals()
    {
        var tenantKey = await CreateTestTenantAsync("Multi-year report controller tenant");
        using var client = CreateMultiTenantClient((tenantKey, TenantRole.Viewer));
        await AddReportSplitAsync(2034, "Home:Food", 10m, tenantKey);
        await AddReportSplitAsync(2036, "Income:Salary", 20m, tenantKey);

        var response = await client.GetAsync(
            $"/api/tenant/{tenantKey}/reports/all-detail" +
            "?periodMode=multiYear&startYear=2034&endYear=2036&displayDepth=2");
        var report = await response.Content.ReadFromJsonAsync<ReportResultDto>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(report, Is.Not.Null);
            Assert.That(report!.PeriodMode, Is.EqualTo(ReportPeriodMode.MultiYear));
            Assert.That(report.StartYear, Is.EqualTo(2034));
            Assert.That(report.EndYear, Is.EqualTo(2036));
            Assert.That(report.Year, Is.EqualTo(2036));
            Assert.That(report.YearColumns, Is.EqualTo(new[] { 2034, 2035, 2036 }));
            Assert.That(report.HasMonthColumns, Is.False);
            Assert.That(report.Rows.All(row => row.MonthlyAmounts is null), Is.True);
            Assert.That(report.Totals.MonthlyAmounts, Is.Null);
            Assert.That(report.Totals.YearlyAmounts,
                Is.EqualTo(new[] { 10m, 0m, 20m }));
            Assert.That(report.Totals.AnnualTotal, Is.EqualTo(30m));
        }
    }

    [Test]
    public async Task GetReport_WithoutRangeDefaultsToTenantTransactionBounds()
    {
        var tenantKey = await CreateTestTenantAsync("Default multi-year range tenant");
        using var client = CreateMultiTenantClient((tenantKey, TenantRole.Viewer));
        await AddReportSplitAsync(2032, "Income:Salary", 100m, tenantKey);
        await AddReportSplitAsync(2035, "Income:Salary", 200m, tenantKey);

        var response = await client.GetAsync(
            $"/api/tenant/{tenantKey}/reports/income" +
            "?periodMode=multiYear");
        var report = await response.Content.ReadFromJsonAsync<ReportResultDto>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(report, Is.Not.Null);
            Assert.That(report!.StartYear, Is.EqualTo(2032));
            Assert.That(report.EndYear, Is.EqualTo(2035));
            Assert.That(report.YearColumns,
                Is.EqualTo(new[] { 2032, 2033, 2034, 2035 }));
            Assert.That(report.Totals.YearlyAmounts,
                Is.EqualTo(new[] { 100m, 0m, 0m, 200m }));
            Assert.That(report.Totals.AnnualTotal, Is.EqualTo(300m));
        }
    }

    [TestCase("periodMode=quarterly")]
    [TestCase("startYear=2024&endYear=2023&periodMode=multiYear")]
    [TestCase("startYear=0&endYear=2024&periodMode=multiYear")]
    [TestCase("startYear=2024&periodMode=months")]
    [TestCase("periodMode=annual&showMonths=true")]
    [TestCase("periodMode=months&showMonths=false")]
    public async Task GetReport_InvalidMultiYearRange_Returns400ProblemDetails(string query)
    {
        SwitchToViewer();

        var response = await _client.GetAsync(
            $"/api/tenant/{_testTenantKey}/reports/all?{query}");
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Errors, Is.Not.Empty);
        }
    }

    [Test]
    public async Task GetReport_UnsupportedPeriodMode_Returns400ProblemDetails()
    {
        SwitchToViewer();

        var response = await _client.GetAsync(
            $"/api/tenant/{_testTenantKey}/reports/all?periodMode=quarterly");
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Errors, Does.ContainKey("periodMode"));
        }
    }

    [Test]
    public async Task GetReport_LegacyShowMonthsRequest_RemainsCompatible()
    {
        var tenantKey = await CreateTestTenantAsync("Legacy report request tenant");
        using var client = CreateMultiTenantClient((tenantKey, TenantRole.Viewer));
        await AddIncomeSplitAsync(2034, "Controller Legacy", 125.50m, tenantKey);

        var response = await client.GetAsync(
            $"/api/tenant/{tenantKey}/reports/income-detail" +
            "?year=2034&displayDepth=2&showMonths=true");
        var report = await response.Content.ReadFromJsonAsync<ReportResultDto>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(report, Is.Not.Null);
            Assert.That(report!.PeriodMode, Is.EqualTo(ReportPeriodMode.Months));
            Assert.That(report.HasMonthColumns, Is.True);
            Assert.That(report.Totals.MonthlyAmounts, Has.Length.EqualTo(12));
            Assert.That(report.Totals.YearlyAmounts, Is.Null);
        }
    }

    [Test]
    public async Task GetReport_DisplayDepthBelowOne_Returns400ProblemDetails()
    {
        SwitchToViewer();

        // Given: A valid report request
        // When: Supplying an invalid display depth
        var response = await _client.GetAsync(
            $"/api/tenant/{_testTenantKey}/reports/all?displayDepth=0");
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();

        // Then: Validation is returned through the application's existing ProblemDetails mapping
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Errors, Does.ContainKey("displayDepth"));
        }
    }

    [TestCase("displayDepth=not-a-depth")]
    [TestCase("showMonths=not-a-bool")]
    public async Task GetReport_NonNumericDisplayParameter_Returns400ProblemDetails(string query)
    {
        SwitchToViewer();

        // Given: A valid report route
        // When: Model binding cannot convert the display parameter
        var response = await _client.GetAsync(
            $"/api/tenant/{_testTenantKey}/reports/all?{query}");
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();

        // Then: MVC model-binding validation returns 400 with the parameter in the errors
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Errors, Is.Not.Empty);
            Assert.That(problem.Detail, Is.Null);
            Assert.That(problem.Extensions.ContainsKey("traceId"), Is.True);
        }
    }

    [Test]
    public async Task GetReport_WithoutAuthentication_ReturnsUnauthorized()
    {
        using var factory = new BaseTestWebApplicationFactory(useTestAuthentication: false);
        using var client = factory.CreateClient();

        // Given: An unauthenticated request
        // When: Reading a report
        var response = await client.GetAsync($"/api/tenant/{_testTenantKey}/reports/all");

        // Then: Authentication rejects the request
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task GetReport_WithoutTenantAccess_ReturnsForbidden()
    {
        var unrelatedTenantKey = await CreateTestTenantAsync("Unrelated report tenant");
        using var client = CreateMultiTenantClient((unrelatedTenantKey, TenantRole.Viewer));

        // Given: A viewer with access only to another tenant
        // When: Reading the test tenant's report
        var response = await client.GetAsync($"/api/tenant/{_testTenantKey}/reports/all");

        // Then: Tenant authorization returns forbidden
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task GetAvailableReports_WithoutTenantAccess_ReturnsForbidden()
    {
        var unrelatedTenantKey = await CreateTestTenantAsync("Unrelated tenant");
        using var client = CreateMultiTenantClient((unrelatedTenantKey, TenantRole.Viewer));

        var response = await client.GetAsync($"/api/tenant/{_testTenantKey}/reports/available");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task GetReport_UnknownReportId_Returns404ProblemDetails()
    {
        var response = await _client.GetAsync(
            $"/api/tenant/{_testTenantKey}/reports/not-a-built-in-report");
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Status, Is.EqualTo((int)HttpStatusCode.NotFound));
        }
    }

    [Test]
    public async Task GetReport_YearOutsideCalendarRange_Returns400ProblemDetails()
    {
        var response = await _client.GetAsync(
            $"/api/tenant/{_testTenantKey}/reports/all?year=10000");
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Status, Is.EqualTo((int)HttpStatusCode.BadRequest));
        }
    }

    [Test]
    public async Task GetReport_NonNumericYear_Returns400ProblemDetails()
    {
        var response = await _client.GetAsync(
            $"/api/tenant/{_testTenantKey}/reports/all?year=not-a-year");
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Errors, Does.ContainKey("year"));
        }
    }

    private async Task AddIncomeSplitAsync(
        int year,
        string category,
        decimal amount,
        Guid? tenantKey = null)
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tenant = await dbContext.Tenants.SingleAsync(item => item.Key == (tenantKey ?? _testTenantKey));
        dbContext.Transactions.Add(new Transaction
        {
            TenantId = tenant.Id,
            Date = new DateOnly(year, 6, 15),
            Payee = "Report controller integration test",
            Amount = amount,
            Splits =
            [
                new Split { Amount = amount, Category = $"Income:{category}", Order = 0 }
            ]
        });
        await dbContext.SaveChangesAsync();
    }

    private async Task AddReportSplitAsync(
        int year,
        string category,
        decimal amount,
        Guid? tenantKey = null)
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tenant = await dbContext.Tenants.SingleAsync(item => item.Key == (tenantKey ?? _testTenantKey));
        dbContext.Transactions.Add(new Transaction
        {
            TenantId = tenant.Id,
            Date = new DateOnly(year, 6, 15),
            Payee = "Report summary controller integration test",
            Amount = amount,
            Splits =
            [
                new Split { Amount = amount, Category = category, Order = 0 }
            ]
        });
        await dbContext.SaveChangesAsync();
    }
}
