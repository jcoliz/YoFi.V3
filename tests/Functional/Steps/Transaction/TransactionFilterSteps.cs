using YoFi.V3.Tests.Functional.Infrastructure;
using YoFi.V3.Tests.Functional.Pages;

namespace YoFi.V3.Tests.Functional.Steps.Transaction;

/// <summary>
/// Step definitions for transaction list viewing and navigation operations.
/// </summary>
/// <param name="context">Test context providing access to test infrastructure.</param>
public class TransactionFilterSteps(ITestContext context) : TransactionStepsBase(context)
{
    private readonly TransactionListSteps _listSteps = new(context);

    #region Steps: GIVEN and WHEN

    /// <summary>
    /// Given the transaction filter panel is expanded
    /// </summary>
    [Given("the transaction filter panel is expanded")]
    public async Task TheTransactionFilterPanelIsExpanded()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        await EnsureTransactionsPageAsync(page);
        await page.ExpandFiltersAsync();
    }

    /// <summary>
    /// When I filter transactions by:
    /// </summary>
    [When("I filter transactions by:")]
    [Given("my transaction filters are applied:")]
    [Provides(ObjectStoreKeys.AppliedTransactionFilters)]
    public async Task IFilterTransactionsBy(DataTable table)
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        await EnsureTransactionsPageAsync(page);

        foreach (var row in table.Rows)
        {
            var filter = row.GetRequired("Filter");
            var value = row.GetOptional("Value") ?? string.Empty;

            switch (filter)
            {
                case "Search":
                    await page.SearchAsync(value);
                    break;
                case "Payee":
                    await page.SetPayeeFilterAsync(value);
                    break;
                case "Category":
                    await page.SetCategoryFilterAsync(value);
                    break;
                case "Memo":
                    await page.SetMemoFilterAsync(value);
                    break;
                case "Amount":
                    await page.SetAmountFilterAsync(value);
                    break;
                case "From Date":
                    await page.SetFromDateAsync(value);
                    break;
                case "To Date":
                    await page.SetToDateAsync(value);
                    break;
                default:
                    throw new ArgumentException($"Unsupported transaction filter '{filter}'.", nameof(table));
            }
        }
        _context.ObjectStore.Add(ObjectStoreKeys.AppliedTransactionFilters, table);
    }

    /// <summary>
    /// When I filter transactions to show uncategorized only
    /// </summary>
    [When("I filter transactions to show uncategorized only")]
    [Requires(ObjectStoreKeys.CurrentWorkspace)]
    public async Task IFilterTransactionsToShowUncategorizedOnly()
    {
        await _listSteps.IAmOnTheTransactionsPage();

        var page = _context.GetOrCreatePage<TransactionsPage>();
        await page.SetUncategorizedOnlyAsync();
    }

    /// <summary>
    /// When I choose the {string1} date filter preset
    /// </summary>
    [When("I choose the {string1} date filter preset")]
    public async Task IChooseTheDateFilterPreset(string string1)
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        await EnsureTransactionsPageAsync(page);
        await page.SetDatePresetAsync(string1);
    }

    /// <summary>
    /// When I clear all transaction filters
    /// </summary>
    [When("I clear the transaction filters")]
    public async Task IClickClearAllInTheTransactionFilters()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        await page.ClearAllAsync();
    }

    /// <summary>
    /// Changes an existing drilldown category filter after verifying its visible value.
    /// </summary>
    [When("I change the Category filter from {expectedValue} to {newValue}")]
    public async Task IChangeTheCategoryFilter(string expectedValue, string newValue)
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        await page.ReplaceCategoryFilterAsync(expectedValue, newValue);
    }

    #endregion

    #region Steps: THEN

    /// <summary>
    /// Then the transaction filter panel should remain open
    /// </summary>
    [Then("the transaction filter panel should remain open")]
    public async Task TheTransactionFilterPanelShouldRemainOpen()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        await page.ExpectFiltersExpandedAsync();
    }

    /// <summary>
    /// Then the search and advanced filter fields should be empty
    /// </summary>
    [Then("the search and advanced filter fields should be empty")]
    public async Task TheSearchAndAdvancedFilterFieldsShouldBeEmpty()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        await page.ExpectSearchAndFiltersEmptyAsync();
    }

    /// <summary>
    /// Verifies applied values and expects unspecified filter fields to be empty.
    /// </summary>
    [Then("the search and advanced filter fields should retain their applied values")]
    [Requires(ObjectStoreKeys.AppliedTransactionFilters)]
    public async Task TheSearchAndAdvancedFilterFieldsShouldRetainTheirAppliedValues()
    {
        var table = _context.ObjectStore.Get<DataTable>(ObjectStoreKeys.AppliedTransactionFilters);
        var page = _context.GetOrCreatePage<TransactionsPage>();
        var expectedFilters = new Dictionary<string, string>();

        foreach (var row in table.Rows)
        {
            expectedFilters[row.GetRequired("Filter")] = row.GetRequired("Value");
        }

        await page.ExpectSearchAndFiltersAsync(expectedFilters);
    }

    /// <summary>
    /// Verifies the visible transaction filters, including the uncategorized-only checkbox.
    /// </summary>
    [Then("the transaction filters should be:")]
    public async Task TheTransactionFiltersShouldBe(DataTable table)
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        await page.ExpandFiltersAsync();

        var expectedFilters = new Dictionary<string, string>();
        var uncategorizedOnly = false;
        foreach (var row in table.Rows)
        {
            var filter = row.GetRequired("Filter");
            var value = row.GetOptional("Value") ?? string.Empty;
            if (filter == "Uncategorized Only")
            {
                uncategorizedOnly = bool.Parse(value);
            }
            else
            {
                expectedFilters[filter] = value;
            }
        }

        await page.ExpectSearchAndFiltersAsync(expectedFilters, uncategorizedOnly);
    }

    #endregion

    private async Task EnsureTransactionsPageAsync(TransactionsPage page)
    {
        if (!page.IsOnTransactionsPage)
        {
            await _listSteps.IAmOnTheTransactionsPage();
        }
    }
}
