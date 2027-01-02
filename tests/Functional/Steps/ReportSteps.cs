using System.Globalization;
using System.Net;
using ClosedXML.Excel;
using YoFi.V3.Tests.Functional.Infrastructure;
using YoFi.V3.Tests.Functional.Infrastructure.TestControl;
using YoFi.V3.Tests.Functional.Pages;

namespace YoFi.V3.Tests.Functional.Steps;

/// <summary>
/// Step definitions for reports.
/// </summary>
/// <param name="_context">The test context providing access to test infrastructure.</param>
/// <remarks>
/// </remarks>
public class ReportSteps(ITestContext _context)
{
    #region WHEN

    /// <summary>
    /// When I select the {Report} report
    /// </summary>
    [When("I select the {Report} report")]
    [Given("I selected the {Report} report")]
    [Provides(ObjectStoreKeys.SelectedReport)]
    public async Task ISelectTheReport(string Report)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.SelectReportAsync(Report);
        _context.ObjectStore.Add(ObjectStoreKeys.SelectedReport, Report);
    }

    /// <summary>
    /// When I select the created report
    /// </summary>
    [When("I select the created report")]
    [Requires(ObjectStoreKeys.CreatedReport)]
    [Provides(ObjectStoreKeys.SelectedReport)]
    public async Task ISelectTheCreatedReport()
    {
        var report = _context.ObjectStore.Get<string>(ObjectStoreKeys.CreatedReport);
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.SelectReportAsync(report);
        _context.ObjectStore.Add(ObjectStoreKeys.SelectedReport, report);
    }

    /// <summary>
    /// When I select the {WorkspaceName} workspace
    /// </summary>
    [When("I select the {WorkspaceName} workspace")]
    [Given("I selected the {WorkspaceName} workspace")]
    public async Task ISelectTheWorkspace(string WorkspaceName)
    {
        var fullWorkspaceName = _context.ObjectStore.Get<string>(ObjectStoreKeys.CurrentWorkspace);
        Assert.That(fullWorkspaceName, Does.EndWith(WorkspaceName));
        var workspaceKey = _context.GetWorkspaceKey(fullWorkspaceName);
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.WorkspaceSelector.SelectWorkspaceAsync(fullWorkspaceName);
        await page.PersistAndReloadWorkspaceAsync(
            workspaceKey,
            fullWorkspaceName);
    }

    /// <summary>
    /// When I select report year {Year}
    /// </summary>
    [When("I select report year {Year}")]
    [Given("I selected report year {Year}")]
    [Provides(ObjectStoreKeys.SelectedReportYear)]
    public async Task ISelectReportYear(int Year)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.SelectYearAsync(Year);
        _context.ObjectStore.Add(ObjectStoreKeys.SelectedReportYear, Year.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// When I reload the reports page
    /// </summary>
    [When("I reload the reports page")]
    public async Task IReloadTheReportsPage()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ReloadAsync();
    }

    /// <summary>
    /// When I select annual-only report display
    /// </summary>
    [When("I select annual-only report display")]
    [Provides(ObjectStoreKeys.SelectedReportGranularity)]
    public async Task ISelectAnnualOnlyReportDisplay()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.SelectReportPeriodAsync("annual");
        _context.ObjectStore.Add(ObjectStoreKeys.SelectedReportGranularity, "annual");
    }

    /// <summary>
    /// When I select monthly report display
    /// </summary>
    [When("I select monthly report display")]
    [Provides(ObjectStoreKeys.SelectedReportGranularity)]
    public async Task ISelectMonthlyReportDisplay()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.SelectReportPeriodAsync("months");
        _context.ObjectStore.Add(ObjectStoreKeys.SelectedReportGranularity, "monthly");
    }

    /// <summary>
    /// When I select multi-year report display
    /// </summary>
    [When("I select multi-year report display")]
    [Provides(ObjectStoreKeys.SelectedReportGranularity)]
    public async Task ISelectMultiYearReportDisplay()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.SelectReportPeriodAsync("multiYear");
        _context.ObjectStore.Add(ObjectStoreKeys.SelectedReportGranularity, "multi-year");
    }

    /// <summary>
    /// When I select report year range {StartYear} through {EndYear}
    /// </summary>
    [When("I select report year range {StartYear} through {EndYear}")]
    [Provides(ObjectStoreKeys.SelectedReportGranularity)]
    public async Task ISelectReportYearRange(int StartYear, int EndYear)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.SelectReportRangeAsync(StartYear, EndYear);
        _context.ObjectStore.Add(ObjectStoreKeys.SelectedReportGranularity, "multi-year");
    }

    /// <summary>
    /// When I reset the report display settings
    /// </summary>
    [When("I reset the report display settings")]
    public async Task IResetTheReportDisplaySettings()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ResetReportDisplayAsync();
    }

    /// <summary>
    /// When I select report depth {value1}
    /// </summary>
    [When("I select report depth {value1}")]
    [Provides(ObjectStoreKeys.SelectedReportDepth)]
    public async Task ISelectReportDepth(int value1)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.SelectReportDepthAsync(value1);
        _context.ObjectStore.Add(ObjectStoreKeys.SelectedReportDepth, value1.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Opens an annual category drilldown and verifies that it opens on the Transactions page in a new tab.
    /// </summary>
    [When("I open the {Category} row drilldown in a new Transactions tab")]
    public async Task IOpenTheCategoryRowDrilldown(string Category) =>
        await _context.GetOrCreatePage<ReportsPage>().OpenCategoryDrilldownAsync(Category);

    /// <summary>
    /// Opens the detailed report behind a financial summary section.
    /// </summary>
    [When("I open the {Section} summary details")]
    [Provides(ObjectStoreKeys.SelectedReport)]
    public async Task IOpenTheSummaryDetails(string Section)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.OpenSummaryDetailsAsync(Section);
        _context.ObjectStore.Add(ObjectStoreKeys.SelectedReport, $"{Section} Detail");
    }

    /// <summary>
    /// Opens a monthly category drilldown and verifies that it opens on the Transactions page in a new tab.
    /// </summary>
    [When("I open the {Month} amount for {Category} in a new Transactions tab")]
    public async Task IOpenTheMonthAmountForCategory(string Month, string Category) =>
        await _context.GetOrCreatePage<ReportsPage>().OpenCategoryMonthDrilldownAsync(Category, Month);

    /// <summary>
    /// Opens a report-wide monthly drilldown and verifies that it opens on the Transactions page in a new tab.
    /// </summary>
    [When("I open the {Month} column total in a new Transactions tab")]
    public async Task IOpenTheMonthColumnTotal(string Month) =>
        await _context.GetOrCreatePage<ReportsPage>().OpenMonthDrilldownAsync(Month);

    /// <summary>
    /// Opens the report-wide annual drilldown and verifies that it opens on the Transactions page in a new tab.
    /// </summary>
    [When("I open the annual report total in a new Transactions tab")]
    public async Task IOpenTheAnnualReportTotal() =>
        await _context.GetOrCreatePage<ReportsPage>().OpenAnnualTotalDrilldownAsync();

    #endregion

    #region THEN

    /// <summary>
    /// Then the report year should be {Year}
    /// </summary>
    [Then("the report year should be {Year}")]
    public async Task TheReportYearShouldBe(int Year)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ExpectYearAsync(Year);
    }

    /// <summary>
    /// Then the report year range should be {StartYear} through {EndYear}
    /// </summary>
    [Then("the report year range should be {StartYear} through {EndYear}")]
    public async Task TheReportYearRangeShouldBe(int StartYear, int EndYear)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ExpectReportRangeAsync(StartYear, EndYear);
    }

    /// <summary>
    /// Then the selected report should be {string1}
    /// </summary>
    [Then("the selected report should be {string1}")]
    public async Task TheSelectedReportShouldBe(string string1)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ExpectSelectedReportAsync(string1);
    }

    /// <summary>
    /// Then the created report should be selected
    /// </summary>
    [Then("the created report should be selected")]
    [Requires(ObjectStoreKeys.CreatedReport)]
    public async Task TheExpectedReportShouldBeSelected()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        var expectedReport = _context.ObjectStore.Get<string>(ObjectStoreKeys.CreatedReport);
        await page.ExpectSelectedReportAsync(expectedReport);
    }

    /// <summary>
    /// Then the displayed report should be {Report}
    /// </summary>
    [Then("the displayed report should be {Report}")]
    public async Task TheDisplayedReportShouldBe(string Report)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ExpectDisplayedReportAsync(Report);
    }

    /// <summary>
    /// Then the created report should be displayed
    /// </summary>
    [Then("the created report should be displayed")]
    [Requires(ObjectStoreKeys.CreatedReport)]
    public async Task TheCreatedReportShouldBeDisplayed()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        var expectedReport = _context.ObjectStore.Get<string>(ObjectStoreKeys.CreatedReport);
        await page.ExpectDisplayedReportAsync(expectedReport);
    }

    /// <summary>
    /// Then the report should include the category {Category}
    /// </summary>
    [Then("the report should include the category {Category}")]
    [Requires(ObjectStoreKeys.SelectedReport)]
    public async Task TheReportShouldIncludeTheCategory(string Category)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();

        // Make sure the report is fully loaded first
        var selectedReport = _context.ObjectStore.Get<string>(ObjectStoreKeys.SelectedReport);
        await TheDisplayedReportShouldBe(selectedReport);

        await page.ExpectCategoryAsync(Category);
    }

    /// <summary>
    /// Then the report should not include the category {Category}
    /// </summary>
    [Then("the report should not include the category {Category}")]
    [Requires(ObjectStoreKeys.SelectedReport)]
    public async Task TheReportShouldNotIncludeTheCategory(string Category)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();

        // Make sure the report is fully loaded first
        var selectedReport = _context.ObjectStore.Get<string>(ObjectStoreKeys.SelectedReport);
        await TheDisplayedReportShouldBe(selectedReport);

        await page.ExpectNotCategoryAsync(Category);
    }

    /// <summary>
    /// Then the report grand total should be {Total}
    /// </summary>
    /// <remarks>
    /// Note that this value must be a string because the value sometimes comes from the scenario outline.
    /// </remarks>
    /// <param name="Total">The expected grand total of the report, as a stringified decimal value</param>
    [Then("the report grand total should be {Total}")]
    public async Task TheReportGrandTotalShouldBe(string Total)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        var actual = await page.GetGrandTotalAsync();
        Assert.That(actual, Is.EqualTo(decimal.Parse(Total, CultureInfo.InvariantCulture)),
            "The report grand total should match the seeded transactions.");
    }

    /// <summary>
    /// Then the report should display a {ChartType} chart
    /// </summary>
    [Then("the report should display a {string1} chart")]
    public async Task TheReportShouldDisplayAChart(string ChartType)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ExpectChartTypeAsync(ChartType);
    }

    /// <summary>
    /// Then the report table should remain visible
    /// </summary>
    [Then("the report table should remain visible")]
    public async Task TheReportTableShouldRemainVisible()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ExpectReportTableVisibleAsync();
    }

    /// <summary>
    /// Verifies an annual total from one financial summary section.
    /// </summary>
    [Then("the {Section} summary total should be {Total}")]
    public async Task TheSummarySectionTotalShouldBe(string Section, string Total)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        var actual = await page.GetSummarySectionTotalAsync(Section);
        Assert.That(actual, Is.EqualTo(decimal.Parse(Total, CultureInfo.InvariantCulture)),
            "The financial summary section total should match the seeded transactions.");
    }

    /// <summary>
    /// Verifies an exact percentage from a calculated financial summary section.
    /// </summary>
    [Then("the {Section} summary percentage should be {Percentage}")]
    public async Task TheSummarySectionPercentageShouldBe(string Section, string Percentage)
    {
        if (string.Equals(Percentage, "unavailable", StringComparison.OrdinalIgnoreCase))
        {
            await TheSummarySectionPercentageShouldBeUnavailable(Section);
            return;
        }

        var page = _context.GetOrCreatePage<ReportsPage>();
        var actual = await page.GetSummarySectionPercentageAsync(Section);
        var expected = decimal.Parse(
            Percentage.TrimEnd('%'),
            NumberStyles.AllowDecimalPoint,
            CultureInfo.GetCultureInfo("en-US"));
        Assert.That(actual, Is.EqualTo(expected),
            "The financial summary section percentage should match the signed calculation.");
    }

    /// <summary>
    /// Verifies that a calculated financial summary percentage is unavailable.
    /// </summary>
    [Then("the {Section} summary percentage should be unavailable")]
    public async Task TheSummarySectionPercentageShouldBeUnavailable(string Section)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ExpectSummarySectionPercentageUnavailableAsync(Section);
    }


    /// <summary>
    /// Then the report should show {Periods} amounts
    /// </summary>
    [Then("the report should show {Periods} amounts")]
    public async Task TheReportShouldShowAmounts(string Periods)
    {
        Assert.That(
            Periods,
            Is.AnyOf("annual", "monthly", "multi-year"),
            "Unsupported report period.");
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ExpectReportPeriodAsync(Periods);
    }

    /// <summary>
    /// Then the report should include these categories:
    /// </summary>
    [Then("the report should include these categories:")]
    public async Task TheReportShouldIncludeTheseCategories(DataTable table)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        foreach (var row in table.Rows)
        {
            await page.ExpectCategoryAsync(row.GetRequired("Category"));
        }
    }

    /// <summary>
    /// Then the report should show year columns:
    /// </summary>
    [Then("the report should show year columns:")]
    public async Task TheReportShouldShowYearColumns(DataTable table)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        var years = table.Rows
            .Select(row => row.GetRequired("Year"))
            .ToArray();
        await page.ExpectYearColumnsAsync(years);
    }

    /// <summary>
    /// Then the report should show monthly amounts
    /// </summary>
    [Then("the report should show monthly amounts")]
    public Task TheReportShouldShowMonthlyAmounts() =>
        TheReportShouldShowAmounts("monthly");

    #endregion

    /// <summary>
    /// Then the report configuration should match what I set earlier
    /// </summary>
    [Then("the report configuration should match what I set earlier")]
    [Requires(ObjectStoreKeys.SelectedReportDepth)]
    [Requires(ObjectStoreKeys.SelectedReportGranularity)]
    public async Task TheReportConfigurationShouldMatchWhatISetEarlier()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();

        var selectedReportDepth = int.Parse(_context.ObjectStore.Get<string>(ObjectStoreKeys.SelectedReportDepth), CultureInfo.InvariantCulture);
        await page.ExpectDepthAsync(selectedReportDepth);

        var selectedReportGranularity = _context.ObjectStore.Get<string>(ObjectStoreKeys.SelectedReportGranularity);
        Assert.That(selectedReportGranularity, Is.AnyOf("annual", "monthly", "multi-year"), "Unsupported report granularity.");

        if (selectedReportGranularity == "multi-year")
        {
            await page.ExpectReportPeriodAsync(selectedReportGranularity);
            return;
        }

        await page.ExpectMonthlyAmountsAsync(selectedReportGranularity == "monthly");

        var selectedReportYear = int.Parse(_context.ObjectStore.Get<string>(ObjectStoreKeys.SelectedReportYear), CultureInfo.InvariantCulture);
        await page.ExpectYearAsync(selectedReportYear);
    }

    #region Custom Reports

    /// <summary>
    /// Given the workspace has a custom report:
    /// </summary>
    /// <remarks>
    /// Supports the following columns:
    ///     | ID            | Name            | Category Scope |
    ///     | c-personal-1  | Personal Detail | Home           |
    /// </remarks>
    [Given("the workspace has a custom report:")]
    [Requires(ObjectStoreKeys.CurrentWorkspace)]
    [Requires(ObjectStoreKeys.TestControlUser)]
    [Provides(ObjectStoreKeys.CreatedReport)]
    public async Task TheWorkspaceHasACustomReport(DataTable table)
    {
        var workspaceName = _context.ObjectStore.Get<string>(ObjectStoreKeys.CurrentWorkspace);
        var workspaceKey = _context.GetWorkspaceKey(workspaceName);
        var username = _context.ObjectStore.Get<string>(ObjectStoreKeys.TestControlUser);

        var items = table.Rows.Select(row =>
        {
            var scope = row.GetRequired("Category Scope");
            var categoryHeader = row.GetOptional("Category Column Header")
                ?? (scope == "*" ? "Category" : scope);

            return new CustomReportDefinitionEditDto
            {
                Id = row.GetRequired("ID"),
                Name = row.GetRequired("Name"),
                CategoryScope = scope,
                CategoryColumnHeader = categoryHeader,
                DefaultDepth = row.GetOptional<int>("Default Depth") ?? 1,
                HasMonthColumns = row.GetOptional<bool>("Monthly Columns") ?? false,
                IncludesUncategorized = row.GetOptional<bool>("Include Uncategorized") ?? false,
                SortDescending = row.GetOptional<bool>("Sort Descending") ?? false
            };
        }).ToList();

        Assert.That(items, Is.Not.Empty, "At least one custom report row is required.");

        _context.ObjectStore.Add(ObjectStoreKeys.CreatedReport, items.First().Name);

        ICollection<ReportDefinitionDto>? seeded = null;
        try
        {
            seeded = await _context.TestControlClient.TestControl_SeedCustomReportsAsync(
                username,
                workspaceKey,
                new CollectionRequestOfCustomReportDefinitionEditDto { Items = items });
        }
        catch (ApiException<ProblemDetails> ex)
        {
            Assert.Fail("Failed to seed custom report via Test Control API: " + ex.Result.Detail);
        }

        Assert.That(seeded, Has.Count.EqualTo(items.Count),
            $"Expected to seed {items.Count} custom reports but seeded {seeded!.Count}");

        foreach (var report in seeded)
        {
            Assert.That(report.Key, Is.Not.Null.And.Not.EqualTo(Guid.Empty));
            Assert.That(report.Id, Is.EqualTo(items.First(item => item.Name == report.Name).Id));
        }
    }

    /// <summary>
    /// When I edit the current report as a custom report
    /// </summary>
    [When("I edit the current report as a custom report")]
    public async Task IEditTheCurrentReportAsACustomReport()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.EditCurrentReportAsync();
    }

    /// <summary>
    /// When I set the custom report definition:
    /// </summary>
    [When("I set the custom report definition:")]
    [Provides(ObjectStoreKeys.SelectedReport)]
    [Provides(ObjectStoreKeys.CreatedReport)]
    public async Task ISetTheCustomReportDefinition(DataTable table)
    {
        var values = table.Rows.ToDictionary(
            row => row.GetRequired("Field"),
            row => row.GetRequired("Value"));

        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.SetCustomReportDefinitionAsync(values);

        _context.ObjectStore.Add(ObjectStoreKeys.SelectedReport, values["Name"]);
        _context.ObjectStore.Add(ObjectStoreKeys.CreatedReport, values["Name"]);
    }

    /// <summary>
    /// When I preview the custom report definition
    /// </summary>
    [When("I preview the custom report definition")]
    public async Task IPreviewTheCustomReportDefinition()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.PreviewCustomReportAsync();
    }

    /// <summary>
    /// Then I see an unsaved custom report preview
    /// </summary>
    [Then("I see an unsaved custom report preview")]
    public async Task ISeeAnUnsavedCustomReportPreview()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ExpectUnsavedCustomReportPreviewAsync();
    }

    /// <summary>
    /// Then the custom report save action is unavailable
    /// </summary>
    [Then("the custom report save action is unavailable")]
    public async Task TheCustomReportSaveActionIsUnavailable()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ExpectCustomReportSaveUnavailableAsync();
    }

    /// <summary>
    /// Then the report picker does not contain a report
    /// </summary>
    [Then("the report picker does not contain {string1}")]
    public async Task TheReportPickerDoesNotContain(string report)
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.ExpectReportNotAvailableAsync(report);
    }

    /// <summary>
    /// When I save the custom report definition
    /// </summary>
    [When("I save the custom report definition")]
    public async Task ISaveTheCustomReportDefinition()
    {
        var page = _context.GetOrCreatePage<ReportsPage>();
        await page.SaveCustomReportAsync();
    }

    /// <summary>
    /// Then the exported file should include the created custom report
    /// </summary>
    [Then("the exported file should include the created custom report")]
    [Requires(ObjectStoreKeys.CreatedReport)]
    [Requires(ObjectStoreKeys.WorkbookFilePath)]
    public async Task TheExportedFileShouldIncludeTheCreatedCustomReport()
    {
        var filePath = _context.ObjectStore.Get<string>(ObjectStoreKeys.WorkbookFilePath);
        var expectedReport = _context.ObjectStore.Get<string>(ObjectStoreKeys.CreatedReport);

        Assert.That(filePath, Is.Not.Null.And.Not.Empty);
        Assert.That(File.Exists(filePath), Is.True, $"Export workbook was not created at '{filePath}'");

        using var workbook = new XLWorkbook(filePath);
        Assert.That(workbook.TryGetWorksheet("CustomReports", out var customReports),
            Is.True, "Export workbook should contain a 'CustomReports' worksheet.");

        var reportNames = customReports.CellsUsed()
            .Select(cell => cell.GetString())
            .ToArray();
        Assert.That(reportNames, Does.Contain(expectedReport),
            $"Export should contain custom report '{expectedReport}'.");
    }

    #endregion

}
