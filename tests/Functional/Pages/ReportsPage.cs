using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using YoFi.V3.Tests.Functional.Components;

namespace YoFi.V3.Tests.Functional.Pages;

/// <summary>
/// Page model for selecting reports and checking their displayed content.
/// </summary>
public class ReportsPage(IPage page) : BasePage(page)
{
    public WorkspaceSelector WorkspaceSelector => new(Page.Locator("body"));
    private ILocator ReportSelector => Page.GetByTestId("report-selector");
    private ILocator YearSelector => Page.GetByTestId("report-year-selector");
    private ILocator ReportResult => Page.GetByTestId("report-result");
    /// <summary>
    /// Returns the active report table. Summary pages have multiple tables, so summary assertions
    /// scope through the summary section locators; detail routes expose this as the single table.
    /// </summary>
    private ILocator ReportTable => Page.GetByTestId("report-table").First;
    private ILocator SummaryCollection => Page.GetByTestId("report-summary");
    private ILocator SelectedReport => ReportSelector.Locator("option:checked");
    private ILocator ReportHeading => ReportResult.GetByRole(AriaRole.Heading);
    private ILocator CategoryLabels => ReportTable.GetByTestId("report-row").GetByRole(AriaRole.Rowheader);
    private ILocator GrandTotal => ReportTable.GetByTestId("report-grand-total");
    private ILocator ReportChart => Page.GetByTestId("report-chart");
    private ILocator JanuaryHeader => ReportTable.GetByRole(AriaRole.Columnheader, new() { Name = "January", Exact = false });
    private ILocator DecemberHeader => ReportTable.GetByRole(AriaRole.Columnheader, new() { Name = "December", Exact = false });

    private ILocator ReportDisplayControls => Page.GetByTestId("report-display-controls");
    private ILocator ReportPeriodSelector => ReportDisplayControls.GetByTestId("report-period-selector");
    private ILocator ReportDepthSelector => ReportDisplayControls.GetByTestId("report-depth-selector");
    private ILocator ReportStartYearSelector => ReportDisplayControls.GetByTestId("report-start-year-selector");
    private ILocator ReportEndYearSelector => ReportDisplayControls.GetByTestId("report-end-year-selector");
    private ILocator ReportResetButton => ReportDisplayControls.GetByTestId("report-reset");
    private ILocator CategoryRowDrilldowns => ReportTable.GetByTestId("report-row-drilldown");
    private string CategoryMonthDrilldownSelector => "[data-test-id='report-month-drilldown']";
    private ILocator MonthHeadingDrilldowns => ReportTable.GetByTestId("report-month-heading-drilldown");
    private ILocator AnnualGrandTotalDrilldown => ReportTable.GetByTestId("report-grand-total-drilldown");
    private ILocator EditButton => Page.GetByTestId("edit-button");
    private ILocator CustomReportEditor => Page.GetByTestId("custom-report-editor");
    private ILocator CustomReportName => CustomReportEditor.GetByTestId("name");
    private ILocator CustomReportId => CustomReportEditor.GetByTestId("report-id");
    private ILocator CustomReportCategoryScope => CustomReportEditor.GetByTestId("category-scope");
    private ILocator CustomReportCategoryHeader => CustomReportEditor.GetByTestId("category-header");
    private ILocator CustomReportPreviewButton => CustomReportEditor.GetByTestId("preview-button");
    private ILocator CustomReportSaveButton => CustomReportEditor.GetByTestId("save-button");
    private ILocator CustomReportPreviewMarker => Page.GetByTestId("preview-marker");

    /// <summary>
    /// Navigates directly to the annual financial summary route and waits for it to load.
    /// </summary>
    public async Task NavigateSummaryAsync()
    {
        await Page.GotoAsync("/reports");
        await Page.GetByTestId("reports-page").WaitForAsync(new()
            { State = WaitForSelectorState.Visible });
        await ReportSelector.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await YearSelector.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await ReportResult.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await SummaryCollection.WaitForAsync(new() { State = WaitForSelectorState.Visible });
    }

    /// <summary>
    /// Reloads the page and waits for the restored report to finish loading.
    /// </summary>
    public async Task ReloadAsync()
    {
        await Page.ReloadAsync();
        await ReportTable.WaitForAsync(new() { State = WaitForSelectorState.Visible });
    }

    /// <summary>
    /// Persists the selected workspace and reloads Reports with its tenant context.
    /// </summary>
    public async Task PersistAndReloadWorkspaceAsync(Guid workspaceKey, string workspaceName)
    {
        await Page.EvaluateAsync(
            "(tenant) => localStorage.setItem('userPreferences:tenant', JSON.stringify(tenant))",
            new { key = workspaceKey, name = workspaceName, role = "Owner" });
        await Page.ReloadAsync();
        await ReportSelector.WaitForAsync(new()
            { State = WaitForSelectorState.Visible, Timeout = 10000 });
    }

    /// <summary>
    /// Selects a report by its displayed name and waits for its result.
    /// </summary>
    public async Task SelectReportAsync(string name)
    {
        await SelectReportOptionAsync(new SelectOptionValue { Label = name });
    }

    /// <summary>
    /// Selects a report by its option value and waits for its result.
    /// </summary>
    public async Task SelectReportByIdAsync(string id)
    {
        await SelectReportOptionAsync(new SelectOptionValue { Value = id });
    }

    private async Task SelectReportOptionAsync(SelectOptionValue option)
    {
        await ReportSelector.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await ReportSelector.SelectOptionAsync(option);
        var reportId = await ReportSelector.InputValueAsync();
        await Page.WaitForURLAsync(reportId.Length == 0
            ? new Regex(@"/reports(?:\?|$)")
            : new Regex($@"/reports/{Regex.Escape(reportId)}(?:\?|$)", RegexOptions.IgnoreCase));

        var reportName = await SelectedReport.TextContentAsync();
        await ExpectDisplayedReportAsync(
            reportName?.Trim()
            ?? throw new InvalidOperationException("The selected report option has no name."));
    }

    /// <summary>
    /// Selects a calendar year and waits for the matching report result.
    /// </summary>
    public async Task SelectYearAsync(int year)
    {
        var isSummary = new Uri(Page.Url).AbsolutePath == "/reports";
        if (isSummary)
        {
            await YearSelector.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        }
        else
        {
            await ReportTable.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        }

        await YearSelector.SelectOptionAsync(year.ToString(CultureInfo.InvariantCulture));
        await ExpectYearAsync(year);
    }

    /// <summary>
    /// Selects the report display period and waits for the report to update.
    /// </summary>
    /// <param name="periodMode">One of annual, months, or multiYear.</param>
    /// <returns></returns>
    public async Task SelectReportPeriodAsync(string periodMode)
    {
        if (periodMode is not ("annual" or "months" or "multiYear"))
        {
            throw new ArgumentException(
                $"Unsupported report period mode '{periodMode}'.",
                nameof(periodMode));
        }

        await ReportPeriodSelector.WaitForAsync(new()
            { State = WaitForSelectorState.Visible });
        await Assertions.Expect(ReportPeriodSelector).ToBeEnabledAsync();
        await ReportPeriodSelector.SelectOptionAsync(periodMode);
        await Assertions.Expect(ReportPeriodSelector).ToHaveValueAsync(periodMode);
        await Assertions.Expect(ReportTable).ToBeVisibleAsync();
        await Assertions.Expect(ReportPeriodSelector).ToBeEnabledAsync();
    }

    /// <summary>
    /// Selects an inclusive multi-year range and waits for the report result to update.
    /// </summary>
    public async Task SelectReportRangeAsync(int startYear, int endYear)
    {
        await ReportStartYearSelector.WaitForAsync(new()
            { State = WaitForSelectorState.Visible });
        await Assertions.Expect(ReportStartYearSelector).ToBeEnabledAsync();
        await ReportStartYearSelector.SelectOptionAsync(startYear.ToString(CultureInfo.InvariantCulture));
        await Assertions.Expect(ReportStartYearSelector).ToHaveValueAsync(
            startYear.ToString(CultureInfo.InvariantCulture));

        await Assertions.Expect(ReportEndYearSelector).ToBeEnabledAsync();
        await ReportEndYearSelector.SelectOptionAsync(endYear.ToString(CultureInfo.InvariantCulture));
        await Assertions.Expect(ReportEndYearSelector).ToHaveValueAsync(
            endYear.ToString(CultureInfo.InvariantCulture));
        await Assertions.Expect(ReportTable).ToBeVisibleAsync();
        await Assertions.Expect(ReportPeriodSelector).ToBeEnabledAsync();
    }

    /// <summary>
    /// Resets report-specific display settings and waits for the report to update.
    /// </summary>
    public async Task ResetReportDisplayAsync()
    {
        await ReportResetButton.WaitForAsync(new()
            { State = WaitForSelectorState.Visible });
        await Assertions.Expect(ReportResetButton).ToBeEnabledAsync();
        await ReportResetButton.ClickAsync();
        await Assertions.Expect(ReportTable).ToBeVisibleAsync();
        await Assertions.Expect(ReportResetButton).ToBeEnabledAsync();
    }

    /// <summary>
    /// Selects the report depth and waits for the report to update.
    /// </summary>
    /// <param name="depth">The desired report depth, from 1-4</param>
    /// <returns></returns>
    public async Task SelectReportDepthAsync(int depth)
    {
        await ReportDepthSelector.SelectOptionAsync(depth.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Opens the editor for the currently selected report.
    /// </summary>
    public async Task EditCurrentReportAsync()
    {
        await Assertions.Expect(EditButton).ToBeEnabledAsync();
        await EditButton.ClickAsync();
        await Assertions.Expect(CustomReportEditor).ToBeVisibleAsync();
    }

    /// <summary>
    /// Sets the custom report fields required by a test scenario.
    /// </summary>
    public async Task SetCustomReportDefinitionAsync(IReadOnlyDictionary<string, string> values)
    {
        await Assertions.Expect(CustomReportEditor).ToBeVisibleAsync();

        await CustomReportName.FillAsync(values["Name"]);
        await CustomReportId.FillAsync(values["ID"]);
        await CustomReportCategoryScope.FillAsync(values["Category Scope"]);
        await CustomReportCategoryHeader.FillAsync(values["Category Column Header"]);
    }

    /// <summary>
    /// Previews the unsaved custom report definition and waits for the preview result.
    /// </summary>
    public async Task PreviewCustomReportAsync()
    {
        await Assertions.Expect(CustomReportPreviewButton).ToBeEnabledAsync();
        await CustomReportPreviewButton.ClickAsync();
        await Assertions.Expect(CustomReportPreviewMarker).ToBeVisibleAsync();
        await Assertions.Expect(ReportTable).ToBeVisibleAsync();
    }

    /// <summary>
    /// Verifies an unsaved custom report preview is active.
    /// </summary>
    public async Task ExpectUnsavedCustomReportPreviewAsync()
    {
        await Assertions.Expect(CustomReportPreviewMarker).ToBeVisibleAsync();
        await Assertions.Expect(CustomReportEditor).ToBeVisibleAsync();
    }

    /// <summary>
    /// Verifies a Viewer cannot persist the custom report draft.
    /// </summary>
    public async Task ExpectCustomReportSaveUnavailableAsync()
    {
        await Assertions.Expect(CustomReportSaveButton).ToHaveCountAsync(0);
    }

    /// <summary>
    /// Verifies a report name was not added to the report picker.
    /// </summary>
    public async Task ExpectReportNotAvailableAsync(string name)
    {
        await Assertions.Expect(ReportSelector.Locator("option", new() { HasText = name }))
            .ToHaveCountAsync(0);
    }

    /// <summary>
    /// Saves the custom report definition and waits for the saved report route.
    /// </summary>
    public async Task SaveCustomReportAsync()
    {
        await Assertions.Expect(CustomReportSaveButton).ToBeEnabledAsync();
        await CustomReportSaveButton.ClickAsync();
        await Assertions.Expect(CustomReportEditor).ToBeHiddenAsync();
        await Assertions.Expect(ReportResult).ToBeVisibleAsync();
        await Assertions.Expect(ReportTable).ToBeVisibleAsync();
    }

    /// <summary>
    /// Verifies the selected year and the loaded report's year.
    /// </summary>
    public async Task ExpectYearAsync(int year)
    {
        await Assertions.Expect(YearSelector).ToHaveValueAsync(year.ToString(CultureInfo.InvariantCulture));
        if (new Uri(Page.Url).AbsolutePath == "/reports")
        {
            await ReportResult.WaitForAsync(new() { State = WaitForSelectorState.Visible });
            await SummaryCollection.WaitForAsync(new() { State = WaitForSelectorState.Visible });
            return;
        }

        await Assertions.Expect(ReportHeading).ToHaveTextAsync(new Regex($@"\u2014\s+{year}$"));
        await Assertions.Expect(ReportTable).ToBeVisibleAsync();
    }

    /// <summary>
    /// Verifies the inclusive start/end year controls and loaded report heading.
    /// </summary>
    public async Task ExpectReportRangeAsync(int startYear, int endYear)
    {
        await Assertions.Expect(ReportStartYearSelector).ToHaveValueAsync(
            startYear.ToString(CultureInfo.InvariantCulture));
        await Assertions.Expect(ReportEndYearSelector).ToHaveValueAsync(
            endYear.ToString(CultureInfo.InvariantCulture));
        await Assertions.Expect(ReportHeading).ToHaveTextAsync(
            new Regex($@"\u2014\s+{startYear}\u2013{endYear}$"));
        await Assertions.Expect(ReportTable).ToBeVisibleAsync();
    }

    /// <summary>
    /// Verifies the exact ordered year-column headings.
    /// </summary>
    public async Task ExpectYearColumnsAsync(IReadOnlyCollection<string> years)
    {
        var headings = ReportTable.GetByTestId("report-year-heading-drilldown");
        await Assertions.Expect(headings).ToHaveCountAsync(years.Count);

        var index = 0;
        foreach (var year in years)
        {
            await Assertions.Expect(headings.Nth(index)).ToHaveTextAsync(year);
            index++;
        }
    }

    /// <summary>
    /// Reads an exact annual total from one financial summary section.
    /// </summary>
    public async Task<decimal> GetSummarySectionTotalAsync(string sectionName)
    {
        var sectionId = sectionName switch
        {
            "Income" => "income",
            "Taxes" => "taxes",
            "Net Income" => "net-income",
            "Expenses" => "expenses",
            "Savings" => "savings",
            "Net Savings" => "net-savings",
            _ => throw new ArgumentException($"Unsupported financial summary section '{sectionName}'.", nameof(sectionName))
        };

        var section = SummaryCollection.GetByTestId(sectionId);
        await Assertions.Expect(section).ToBeVisibleAsync();
        var total = section.GetByTestId("report-grand-total");
        await Assertions.Expect(total).ToBeVisibleAsync();
        var text = await total.InnerTextAsync();
        return decimal.Parse(text, NumberStyles.Currency, CultureInfo.GetCultureInfo("en-US"));
    }

    /// <summary>
    /// Reads an exact annual percentage from one calculated financial summary section.
    /// </summary>
    public async Task<decimal> GetSummarySectionPercentageAsync(string sectionName)
    {
        var sectionId = sectionName switch
        {
            "Net Income" => "net-income",
            "Net Savings" => "net-savings",
            _ => throw new ArgumentException(
                $"Unsupported calculated financial summary section '{sectionName}'.",
                nameof(sectionName))
        };

        var section = SummaryCollection.GetByTestId(sectionId);
        await Assertions.Expect(section).ToBeVisibleAsync();
        var percentage = section.GetByTestId("report-table").GetByTestId("report-grand-percentage");
        await Assertions.Expect(percentage).ToBeVisibleAsync();
        var text = await percentage.InnerTextAsync();
        return decimal.Parse(text.Trim().TrimEnd('%'), NumberStyles.AllowDecimalPoint, CultureInfo.GetCultureInfo("en-US"));
    }

    /// <summary>
    /// Verifies that a calculated financial summary percentage is unavailable.
    /// </summary>
    public async Task ExpectSummarySectionPercentageUnavailableAsync(string sectionName)
    {
        var sectionId = sectionName switch
        {
            "Net Income" => "net-income",
            "Net Savings" => "net-savings",
            _ => throw new ArgumentException(
                $"Unsupported calculated financial summary section '{sectionName}'.",
                nameof(sectionName))
        };

        var percentage = SummaryCollection
            .GetByTestId(sectionId)
            .GetByTestId("report-table")
            .GetByTestId("report-grand-percentage");
        await Assertions.Expect(percentage).ToHaveTextAsync("\u2014");
    }

    /// <summary>
    /// Opens the detailed report behind a report-backed financial summary section.
    /// </summary>
    public async Task OpenSummaryDetailsAsync(string sectionName)
    {
        var sectionId = sectionName switch
        {
            "Income" => "income",
            _ => throw new ArgumentException(
                $"Unsupported financial summary details section '{sectionName}'.",
                nameof(sectionName))
        };

        var details = SummaryCollection
            .GetByTestId(sectionId)
            .GetByTestId("details");
        await Assertions.Expect(details).ToBeVisibleAsync();
        await details.ClickAsync();
        await Page.WaitForURLAsync(
            new Regex(@"/reports/income-detail(?:\?|$)",
                RegexOptions.IgnoreCase));
        await ReportTable.WaitForAsync(new()
            { State = WaitForSelectorState.Visible });
    }

    /// <summary>
    /// Verifies the selected option after the initial report has loaded.
    /// </summary>
    public async Task ExpectSelectedReportAsync(string name)
    {
        await ReportTable.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await Assertions.Expect(SelectedReport).ToHaveTextAsync(name);
    }

    /// <summary>
    /// Waits for the requested report heading and its loaded table.
    /// </summary>
    public async Task ExpectDisplayedReportAsync(string name)
    {
        await Assertions.Expect(ReportHeading)
            .ToHaveTextAsync(new Regex(
                $@"^{Regex.Escape(name)}\s+\u2014\s+\d{{4}}(?:\u2013\d{{4}})?$"));
        await Assertions.Expect(ReportTable).ToBeVisibleAsync();
    }

    /// <summary>
    /// Verifies an exact category label among the displayed report rows.
    /// </summary>
    public Task ExpectCategoryAsync(string category) =>
        Assertions.Expect(CategoryLabels.Filter(new()
            { HasTextRegex = new Regex($@"^\s*{Regex.Escape(category)}\s*$") }).First)
            .ToBeVisibleAsync();

    /// <summary>
    /// Verifies an exact category label among the displayed report rows.
    /// </summary>
    public Task ExpectNotCategoryAsync(string category) =>
        Assertions.Expect(CategoryLabels.Filter(new()
            { HasTextRegex = new Regex($@"^\s*{Regex.Escape(category)}\s*$") }).First)
            .ToHaveCountAsync(0);

    /// <summary>
    /// Reads the explicit annual grand total as a number, independent of currency decoration.
    /// </summary>
    public async Task<decimal> GetGrandTotalAsync()
    {
        var text = await GrandTotal.InnerTextAsync();
        return decimal.Parse(text, NumberStyles.Currency, CultureInfo.GetCultureInfo("en-US"));
    }

    /// <summary>
    /// Verifies that the loaded report displays the requested chart type.
    /// </summary>
    public async Task ExpectChartTypeAsync(string chartType)
    {
        await Assertions.Expect(ReportChart).ToBeVisibleAsync();
        await Assertions.Expect(ReportChart).ToHaveAttributeAsync(
            "data-chart-type",
            chartType);
    }

    /// <summary>
    /// Verifies that the report table remains visible beside or below the chart.
    /// </summary>
    public async Task ExpectReportTableVisibleAsync() =>
        await Assertions.Expect(ReportTable).ToBeVisibleAsync();

    /// <summary>
    /// Verifies whether the loaded report includes monthly amount columns.
    /// </summary>
    public async Task ExpectMonthlyAmountsAsync(bool visible)
    {
        foreach (var header in new[] { JanuaryHeader, DecemberHeader })
        {
            if (visible)
            {
                await Assertions.Expect(header).ToBeVisibleAsync();
            }
            else
            {
                await Assertions.Expect(header).ToHaveCountAsync(0);
            }
        }
    }

    /// <summary>
    /// Verifies the report's period columns and excludes unsupported month/year matrices.
    /// </summary>
    public async Task ExpectReportPeriodAsync(string periodMode)
    {
        await ReportPeriodSelector.WaitForAsync(new()
            { State = WaitForSelectorState.Visible });

        if (periodMode == "annual")
        {
            await Assertions.Expect(ReportPeriodSelector).ToHaveValueAsync("annual");
            await Assertions.Expect(JanuaryHeader).ToHaveCountAsync(0);
            await Assertions.Expect(DecemberHeader).ToHaveCountAsync(0);
            return;
        }

        if (periodMode == "monthly")
        {
            await Assertions.Expect(ReportPeriodSelector).ToHaveValueAsync("months");
            await ExpectMonthlyAmountsAsync(true);
            return;
        }

        if (periodMode == "multi-year")
        {
            await Assertions.Expect(ReportPeriodSelector).ToHaveValueAsync("multiYear");
            await Assertions.Expect(JanuaryHeader).ToHaveCountAsync(0);
            await Assertions.Expect(DecemberHeader).ToHaveCountAsync(0);
            await Assertions.Expect(ReportTable.GetByTestId("report-year-heading-drilldown").First)
                .ToBeVisibleAsync();
            return;
        }

        throw new ArgumentException(
            $"Unsupported report period '{periodMode}'.",
            nameof(periodMode));
    }

    /// <summary>
    /// Verifies that the report depth selector has the expected value.
    /// </summary>
    /// <param name="expectedReportDepth">The expected value of the report depth selector (1-4)</param>
    /// <returns></returns>
    public async Task ExpectDepthAsync(int expectedReportDepth)
    {
        await Assertions.Expect(ReportDepthSelector).ToHaveValueAsync(expectedReportDepth.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Opens the annual drilldown for a report category in a new browser tab.
    /// </summary>
    public Task OpenCategoryDrilldownAsync(string category) =>
        OpenDrilldownAsync(GetCategoryDrilldown(category));

    /// <summary>
    /// Opens the monthly drilldown for a report category in a new browser tab.
    /// </summary>
    public async Task OpenCategoryMonthDrilldownAsync(string category, string month)
    {
        var monthIndex = GetMonthIndex(month);
        var row = GetCategoryDrilldown(category).Locator("xpath=ancestor::tr");
        await OpenDrilldownAsync(row.Locator(CategoryMonthDrilldownSelector).Nth(monthIndex));
    }

    /// <summary>
    /// Opens a report-wide monthly drilldown from a column heading, in a new tab
    /// </summary>
    public Task OpenMonthDrilldownAsync(string month) =>
        OpenDrilldownAsync(MonthHeadingDrilldowns
            .Filter(new() { HasTextRegex = new Regex($@"^\s*{Regex.Escape(month)}\s*$") }));

    /// <summary>
    /// Opens the report-wide annual drilldown from the grand-total amount, in a new tab
    /// </summary>
    public Task OpenAnnualTotalDrilldownAsync() =>
        OpenDrilldownAsync(AnnualGrandTotalDrilldown);

    private ILocator GetCategoryDrilldown(string category) =>
        CategoryRowDrilldowns
            .Filter(new() { HasTextRegex = new Regex($@"^\s*{Regex.Escape(category)}\s*$") });

    private static int GetMonthIndex(string month)
    {
        if (!DateTime.TryParseExact(month, "MMMM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw new ArgumentException($"Unsupported report month '{month}'.", nameof(month));
        }

        return date.Month - 1;
    }

    private async Task OpenDrilldownAsync(ILocator drilldown)
    {
        await Assertions.Expect(drilldown).ToHaveCountAsync(1);
        var drilldownPage = await Page.RunAndWaitForPopupAsync(() => drilldown.ClickAsync());

        Assert.That(drilldownPage, Is.Not.SameAs(Page), "The report drilldown should open a new tab.");

        var transactionsPage = new TransactionsPage(drilldownPage);
        await transactionsPage.WaitForPageReadyAsync();
        await transactionsPage.WaitForLoadingCompleteAsync();
        Assert.That(new Uri(drilldownPage.Url).AbsolutePath, Is.EqualTo("/transactions"));

        var drilldownUrl = drilldownPage.Url;
        await drilldownPage.CloseAsync();
        await Page.GotoAsync(drilldownUrl);

        transactionsPage = new TransactionsPage(Page);
        await transactionsPage.WaitForPageReadyAsync();
        await transactionsPage.WaitForLoadingCompleteAsync();
    }
}
