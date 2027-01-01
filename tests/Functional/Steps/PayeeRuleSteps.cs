using System.Net;
using YoFi.V3.Tests.Functional.Infrastructure;
using YoFi.V3.Tests.Functional.Infrastructure.TestControl;
using YoFi.V3.Tests.Functional.Pages;

namespace YoFi.V3.Tests.Functional.Steps;

/// <summary>
/// Step definitions for payee rule operations.
/// </summary>
/// <param name="_context">The test context providing access to test infrastructure.</param>
/// <remarks>
/// </remarks>
public class PayeeRuleSteps(ITestContext _context)
{
    #region GIVEN

    /// <summary>
    /// Given I have the following payee rules:
    /// </summary>
    /// <remarks>
    /// The table should have columns "Payee" and "Category", and optionally "IsRegex".
    /// Each row specifies the payee and the category for the rule to be created.
    /// This step will use the test control API to directly create the payee rules in the system.
    /// </remarks>
    [Given("I have a payee rule:")]
    [Given("I have the following payee rules:")]
    [Requires(ObjectStoreKeys.TestControlUser)]
    [Requires(ObjectStoreKeys.CurrentWorkspace)]
    [Provides(ObjectStoreKeys.ExpectedPayeeRules)]
    [Provides(ObjectStoreKeys.PayeeRuleCategory)]
    public Task IHaveTheFollowingPayeeRules(DataTable table) =>
        SeedPayeeRulesAsync(table, forceRegex: false);

    /// <summary>
    /// Given I have some existing payee matching rules in my workspace.
    /// </summary>
    /// <remarks>
    /// Synthetically creates payee rules, just to meet the desired count.
    /// </remarks>
    /// <param name="count">The number of payee matching rules to create.</param>
    [Given("I have {count} payee matching rules in my workspace")]
    [Given("I have {count} payee matching rule in my workspace")]
    [Requires(ObjectStoreKeys.TestControlUser)]
    [Requires(ObjectStoreKeys.CurrentWorkspace)]
    [Provides(ObjectStoreKeys.ExpectedPayeeRules)]
    public Task IHaveSomeExistingPayeeMatchingRulesInMyWorkspace(int count) =>
        SeedPayeeRulesAsync(GeneratePayeeRulesTable(count), forceRegex: false);

    private DataTable GeneratePayeeRulesTable(int count)
    {
        var headers = new[] { "Payee", "Category", "IsRegex" };
        var data = Enumerable.Range(0, count).Select(i => new string[] { $"Payee{i}", $"Category{i}", "false" }).ToArray();
        var table = new DataTable(headers, data);

        return table;
    }

    /// <summary>
    /// Seeds rules with regex matching enabled for every supplied row.
    /// </summary>
    [Given("I have a regex payee rule:")]
    [Requires(ObjectStoreKeys.TestControlUser)]
    [Requires(ObjectStoreKeys.CurrentWorkspace)]
    [Provides(ObjectStoreKeys.ExpectedPayeeRules)]
    [Provides(ObjectStoreKeys.PayeeRuleCategory)]
    public Task IHaveARegexPayeeRule(DataTable table) =>
        SeedPayeeRulesAsync(table, forceRegex: true);

    private async Task SeedPayeeRulesAsync(DataTable table, bool forceRegex)
    {
        var items = table.Rows.Select(row => new PayeeMatchingRuleEditDto()
        {
            PayeePattern = row.GetRequired("Payee"),
            PayeeIsRegex = forceRegex || (row.GetOptional<bool>("IsRegex") ?? false),
            Category = row.GetRequired("Category")
        }).ToList();

        Assert.That(items, Is.Not.Empty, "At least one payee rule row is required.");

        // And: Get workspace context
        var workspaceName = _context.ObjectStore.Get<string>(ObjectStoreKeys.CurrentWorkspace);
        var workspaceKey = _context.GetWorkspaceKey(workspaceName);

        // And: Get Test Control setup user
        var loggedInUser = _context.ObjectStore.Get<string>(ObjectStoreKeys.TestControlUser);

        ICollection<PayeeMatchingRuleResultDto>? seeded = null;
        try
        {
            seeded = await _context.TestControlClient.TestControl_SeedPayeeRulesAsync(
                loggedInUser,
                workspaceKey,
                new CollectionRequestOfPayeeMatchingRuleEditDto()
                {
                    Items = items
                }
            );
        }
        catch (ApiException<ProblemDetails> ex)
        {
            Assert.Fail("Failed to seed payee rules via Test Control API: " + ex.Result.Detail);
        }

        Assert.That(seeded, Has.Count.EqualTo(items.Count),
            $"Expected to seed {items.Count} payee rules but seeded {seeded!.Count}");

        _context.ObjectStore.Add(ObjectStoreKeys.ExpectedPayeeRules, seeded);
        _context.ObjectStore.Add(ObjectStoreKeys.PayeeRuleCategory, seeded.First().Category);
    }

    #endregion

    #region WHEN

    [Given("I open the rule {surface}")]
    [When("I open the rule {surface}")]
    public async Task WhenIOpenTheSurface(string surface)
    {
        var surfaceNormalized = surface.Trim().ToLower();
        var payee = _context.ObjectStore.Get<string>(ObjectStoreKeys.TransactionPayee);

        if (surfaceNormalized == "edit rule")
        {
            var page = _context.GetOrCreatePage<PayeeRulesPage>();
            await page.OpenEditModalAsync();
        }
        else if (surfaceNormalized == "add rule")
        {
            var page = _context.GetOrCreatePage<PayeeRulesPage>();
            await page.OpenCreateDialogAsync();
        }
        else
        {
            throw new ArgumentException($"Unknown surface: {surface}");
        }
    }

    /// <summary>
    /// Creates a rule using the Transactions page's source transaction and application checkbox.
    /// </summary>
    [When("I create a rule from transaction {payee}:")]
    public async Task ICreateARuleFromTransaction(string payee, DataTable table)
    {
        var row = table.Rows.Single();
        var page = _context.GetOrCreatePage<TransactionsPage>();
        await page.CreateRuleFromTransactionAsync(
            payee, row.GetRequired("Payee"), row.GetRequired("Category"),
            row.GetOptional<bool>("ApplyNow") ?? true);
    }

    /// <summary>
    /// When I create a payee rule:
    /// </summary>
    /// <remarks>
    /// The table should have columns "Payee" and "Category".
    /// Each row specifies the payee and the category for the rule to be created.
    /// </remarks>
    [When("I create a payee rule:")]
    public async Task ICreateAPayeeRule(DataTable table)
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        await page.NavigateAsync();

        foreach (var row in table.Rows)
        {
            await page.CreateRuleAsync(row["Payee"], row["Category"]);
        }
    }

    /// <summary>
    /// When I edit the rule to:
    /// </summary>
    /// <remarks>
    /// The table should have columns "Payee" and "Category".
    /// Exactly one row specifies the new values for the only rule in the list.
    /// </remarks>
    [When("I edit the rule to:")]
    public async Task IEditTheRuleTo(DataTable table)
    {
        // Navigate to the payee rules page before attempting to edit a rule.
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        await page.NavigateAsync();

        // When we say "the" rule, we are assuming there is exactly one rule to be edited, which should correspond to the single row in the provided table.
        if (table.Rows.Count != 1)
        {
            throw new ArgumentException("Expected exactly one payee rule row.", nameof(table));
        }
        // In the future, if we support picking one rule out of a list, we'll need a way
        // of identifying which rule to edit. For now, we assume there is only one rule and it corresponds to the single row in the table.

        var row = table.Rows.Single();
        await page.EditRuleAsync(
            row.GetRequired("Payee"),
            row.GetRequired("Category"));
    }

    /// <summary>
    /// When I view my payee rules
    /// </summary>
    [Given("I am viewing my payee rules")]
    [When("I view my payee rules")]
    public async Task IViewMyPayeeRules()
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        await page.NavigateAsync();
    }

    /// <summary>
    /// When I attempt to create a payee rule:
    /// </summary>
    /// <remarks>
    /// The table must contain exactly one row with "Payee" and "Category" columns.
    /// </remarks>
    [When("I attempt to create a payee rule:")]
    public async Task IAttemptToCreateAPayeeRule(DataTable table)
    {
        if (table.Rows.Count != 1)
        {
            throw new ArgumentException("Expected exactly one payee rule row.", nameof(table));
        }

        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        await page.NavigateAsync();

        var row = table.Rows.Single();
        await page.AttemptCreateRuleAsync(row["Payee"], row["Category"]);
    }

    /// <summary>
    /// When I delete the rule for {string1}
    /// </summary>
    [When("I delete the rule for {payee}")]
    [Provides(ObjectStoreKeys.DeletedPayee)]
    public async Task IDeleteTheRuleFor(string payee)
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        await page.NavigateAsync();
        await page.DeleteRuleAsync(payee);
        _context.ObjectStore.Add(ObjectStoreKeys.DeletedPayee, payee);
    }

    /// <summary>
    /// When I search for rules matching {term}
    /// </summary>
    [When("I search for rules matching {term}")]
    public async Task ISearchForRulesMatching(string term)
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        await page.NavigateAsync();

        await page.SearchAsync(term);
    }

    #endregion

    #region THEN

    /// <summary>
    /// Checks the success indicator without depending on its wording.
    /// </summary>
    [Then("the rule should be created successfully")]
    public Task TheRuleShouldBeCreatedSuccessfully()
        => _context.GetOrCreatePage<TransactionsPage>().ExpectRuleCreationSuccessAsync();

    [Then("the additional categorized transaction count should be {count}")]
    public Task TheRuleShouldReportAdditionalTransactionsCategorized(int count)
        => _context.GetOrCreatePage<TransactionsPage>().ExpectRuleApplicationCountAsync(count);

    /// <summary>
    /// Then the following rules should be shown:
    /// </summary>
    /// <remarks>
    /// The table should contain the expected rules with "Payee" column.
    /// </remarks>
    [Then("the following rules should be shown:")]
    public async Task TheFollowingRulesShouldBeShown(DataTable table)
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();

        var expectedRules = table.Rows.Select(r => r.GetRequired("Payee")).ToList();

        await page.ExpectRuleCountAsync(expectedRules.Count);

        foreach (var expectedPayee in expectedRules)
        {
            await page.ExpectRuleForAsync(expectedPayee);
        }
    }

    /// <summary>
    /// Then the rule should no longer exist
    /// </summary>
    [Then("the rule should no longer exist")]
    [Requires(ObjectStoreKeys.DeletedPayee)]
    public async Task TheRuleShouldNoLongerExist()
    {
        var deletedPayee = _context.ObjectStore.Get<string>(ObjectStoreKeys.DeletedPayee);
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        await page.ExpectNoRuleForAsync(deletedPayee);
    }

    /// <summary>
    /// Then I should see the rule for {string1} with category {string2}
    /// </summary>
    [Then("I should see the rule for {payee} with category {category}")]
    public async Task IShouldSeeTheRuleForWithCategory(string payee, string category)
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        var actualCategory = await page.GetRuleCategoryAsync(payee);
        Assert.That(actualCategory, Is.EqualTo(category),
            $"Rule for '{payee}' should have category '{category}'");
    }

    /// <summary>
    /// Then the rule should not be created
    /// </summary>
    [Then("the rule should not be created")]
    public async Task TheRuleShouldNotBeCreated()
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        await page.NavigateAsync();
        Assert.That(await page.IsEmptyAsync(), Is.True,
            "The workspace should still have no rules after the rejected creation");
    }

    /// <summary>
    /// Then I should see exactly the expected rules
    /// </summary>
    [Then("I should see the expected rules")]
    [Then("I should see exactly the expected rules")]
    [Requires(ObjectStoreKeys.ExpectedPayeeRules)]
    public async Task IShouldSeeExactlyTheExpectedRules()
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        var expectedRules = _context.ObjectStore.Get<ICollection<PayeeMatchingRuleResultDto>>(ObjectStoreKeys.ExpectedPayeeRules);

        await page.ExpectRuleCountAsync(expectedRules.Count);

        foreach (var expectedRule in expectedRules)
        {
            var actualCategory = await page.GetRuleCategoryAsync(expectedRule.PayeePattern, expectedRule.PayeeIsRegex);
            Assert.That(actualCategory, Is.EqualTo(expectedRule.Category),
                $"Rule for '{expectedRule.PayeePattern}' should have category '{expectedRule.Category}'");
            Assert.That(await page.IsRegexRuleAsync(expectedRule.PayeePattern, expectedRule.PayeeIsRegex),
                Is.EqualTo(expectedRule.PayeeIsRegex),
                $"Rule for '{expectedRule.PayeePattern}' should have regex status '{expectedRule.PayeeIsRegex}'");
        }
    }

    /// <summary>
    /// Then I should see the expected rules included
    /// </summary>
    /// <remarks>
    /// Assumes we're already on the payee rules page.
    /// </remarks>
    [Then("I should see the expected rules included")]
    [Requires(ObjectStoreKeys.ExpectedPayeeRules)]
    public async Task IShouldSeeTheExpectedRulesIncluded()
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        var expectedRules = _context.ObjectStore.Get<ICollection<PayeeMatchingRuleResultDto>>(ObjectStoreKeys.ExpectedPayeeRules);

        foreach (var expectedRule in expectedRules)
        {
            var actualCategory = await page.GetRuleCategoryAsync(expectedRule.PayeePattern, expectedRule.PayeeIsRegex);
            Assert.That(actualCategory, Is.EqualTo(expectedRule.Category),
                $"Rule for '{expectedRule.PayeePattern}' should have category '{expectedRule.Category}'");
            Assert.That(await page.IsRegexRuleAsync(expectedRule.PayeePattern, expectedRule.PayeeIsRegex),
                Is.EqualTo(expectedRule.PayeeIsRegex),
                $"Rule for '{expectedRule.PayeePattern}' should have regex status '{expectedRule.PayeeIsRegex}'");
        }
    }

    /// <summary>
    /// Then I can see many payee matching rules
    /// </summary>
    [Then("I can see many payee matching rules")]
    public async Task ICanSeeManyPayeeMatchingRules()
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        await page.NavigateAsync();

        var totalItems = await page.GetTotalItemsAsync();
        Assert.That(totalItems, Is.GreaterThan(10),
            "Expected to see many rules, but total items count is not greater than 10");
    }

    /// <summary>
    /// Then I can see {count} payee matching rules on the rules page
    /// </summary>
    [Then("I should see {count} payee matching rules on the rules page")]
    public async Task IShouldSeePayeeMatchingRulesOnTheRulesPage(int count)
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        await page.NavigateAsync();

        // TODO: Move to an Expect assertion
        var totalItems = await page.GetTotalItemsAsync();
        Assert.That(totalItems, Is.EqualTo(count),
            $"Expected to see {count} payee matching rules, but found {totalItems}");
    }

    [Then("the payee matching rules are empty")]
    public async Task ThePayeeMatchingRulesAreIsEmpty()
    {
        var page = _context.GetOrCreatePage<PayeeRulesPage>();
        await page.NavigateAsync();

        await page.ExpectEmptyStateAsync();
    }

    #endregion

    #region Manual matching rules

    /// <summary>
    /// When I apply matching rules to that transaction
    /// </summary>
    [When("I apply matching rules to that transaction")]
    [When("I apply matching rules to the that transaction")]
    [Requires(ObjectStoreKeys.TransactionPayee)]
    [Requires(ObjectStoreKeys.PayeeRuleCategory)]
    [Provides(ObjectStoreKeys.TransactionCategory)]
    public async Task IApplyMatchingRulesToTheThatTransaction()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        var payeeName = _context.ObjectStore.Get<string>(ObjectStoreKeys.TransactionPayee);
        await page.ApplyRuleAsync(payeeName);

        // Update the expected category to that of the current payee rule
        var newCategory = _context.ObjectStore.Get<string>(ObjectStoreKeys.PayeeRuleCategory);
        _context.ObjectStore.Add(ObjectStoreKeys.TransactionCategory, newCategory);
    }

    /// <summary>
    /// When I try to apply matching rules to that transaction
    /// </summary>
    /// <remarks>
    /// This variant does not expect to succeed, so doesn't try to copy over the category from the payee rule
    /// </remarks>
    [When("I try to apply matching rules to that transaction")]
    [When("I try to apply matching rules to the that transaction")]
    [Requires(ObjectStoreKeys.TransactionPayee)]
    [Provides(ObjectStoreKeys.TransactionCategory)]
    public async Task ITryToApplyMatchingRulesToTheThatTransaction()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        var payeeName = _context.ObjectStore.Get<string>(ObjectStoreKeys.TransactionPayee);
        await page.ApplyRuleAsync(payeeName);

    }

    /// <summary>
    /// Then the rule should be applied successfully
    /// </summary>
    [Then("the rule should be applied successfully")]
    public async Task TheRuleShouldBeAppliedSuccessfully()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();

        await page.ExpectRuleAppliedSuccessfullyAsync();
    }

    /// <summary>
    /// Then I should be informed that the category was overwritten
    /// </summary>
    [Then("I should be informed that the category was overwritten")]
    public async Task IShouldBeInformedThatTheCategoryWasOverwritten()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();

        await page.ExpectRuleOverwrittenAsync();
    }

    /// <summary>
    /// Then I should be informed that the category was applied normally
    /// </summary>
    [Then("I should be informed that the category was applied normally")]
    public async Task IShouldBeInformedThatTheCategoryWasAppliedNormally()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();

        await page.ExpectRuleAppliedNormallyAsync();
    }

    /// <summary>
    /// When I open the transaction actions for that transaction
    /// </summary>
    [When("I open the transaction actions for that transaction")]
    [Requires(ObjectStoreKeys.TransactionPayee)]
    public async Task IOpenTheTransactionActionsForThatTransaction()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        var payeeName = _context.ObjectStore.Get<string>(ObjectStoreKeys.TransactionPayee);
        await page.OpenActionsAsync(payeeName);
    }

    /// <summary>
    /// Then I should not see an option to apply matching rules
    /// </summary>
    [Then("I should not see an option to apply matching rules")]
    [Requires(ObjectStoreKeys.TransactionPayee)]
    public async Task IShouldNotSeeAnOptionToApplyMatchingRules()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();
        var payeeName = _context.ObjectStore.Get<string>(ObjectStoreKeys.TransactionPayee);
        await page.ExpectNoApplyMatchingRulesOptionAsync(payeeName);
    }

    /// <summary>
    /// Then I should be informed that no matching rule was found
    /// </summary>
    [Then("I should be informed that no matching rule was found")]
    public async Task IShouldBeInformedThatNoMatchingRuleWasFound()
    {
        var page = _context.GetOrCreatePage<TransactionsPage>();

        await page.ExpectNoRuleAppliedAsync();
    }

    #endregion
}
