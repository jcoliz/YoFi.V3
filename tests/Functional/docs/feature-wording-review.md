# Functional feature step wording review

## Scope and approach

Reviewed the nine `.feature` files directly in [`Features`](../Features/), not its
subdirectories. These are recommendations, not changes to the scenarios.

The goal is to make the scenarios easier to read as product behavior, not to
enforce one phrase for every equivalent action. Keep contextual variations where
they read naturally. In particular, keep exact UI labels, error text, data-table
headers, and meaningful distinctions between steps.

The proposed wording is illustrative: it is **not necessarily bound** to an
existing step definition. Before adopting a change, check the current binding and
its behavior, update or add an appropriate binding, and verify all affected
scenarios. Do not assume similar-looking steps are interchangeable.

## Recommended changes

### Authentication

1. [X] **Use the verb “log in” and normal sentence capitalization.**
   In [Authentication.feature](../Features/Authentication.feature#L55), change
   `When I login with my credentials` to `When I log in with my credentials`.
   In the [registration success scenario](../Features/Authentication.feature#L20),
   change `Then My registration request should be acknowledged` to
   `Then my registration request should be acknowledged`.
   “Login” remains appropriate as a noun in “login page” and “login button.”

2. [X] **Distinguish navigation that does not require success.**
   In [Authentication.feature](../Features/Authentication.feature#L100), replace
   `When I try to navigate directly to the login page, expecting it to fail` with
   `When I navigate directly to the login page without expecting success`.
   This distinguishes the attempt from normal navigation, which expects the page
   to load successfully, without requiring the attempt to fail. Preserve the
   existing non-success-assuming binding; the subsequent steps verify the redirect
   and absence of the form.

3. **Consider hiding validation mechanics behind the action wording.**
   In [registration](../Features/Authentication.feature#L33), both submission
   phrases could read `I submit the registration form`; similarly, in
   [login](../Features/Authentication.feature#L70), both button-click phrases
   could read `I click the login button`. The current validation-specific bindings
   deliberately use different waits, so this is not a simple text replacement:
   only unify them if one implementation can safely handle both paths. Otherwise,
   keep a distinguishing phrase rather than weaken reliability.

4. **Separate the post-login action from its assertion.**
   In [Authentication.feature](../Features/Authentication.feature#L109),
   `And after logging in, I should be redirected to the originally requested page`
   combines an action and an outcome. Consider a separate scenario for returning
   to the requested page, with `When I log in` followed by
   `Then I should be redirected to the originally requested page`. Retain the
   existing redirect-to-login and message checks in their own scenario; moving the
   login action ahead of them would change what is observed.

### Bank import

5. [X] **Add articles and consistent sentence case.**
   In [BankImport.feature](../Features/BankImport.feature#L22), use
   `Then the page should display 15 transactions` instead of
   `Then page should display 15 transactions`. At [line 28](../Features/BankImport.feature#L28),
   use `Given there are 15 transactions ready for import review, with 12 selected`.
   At [line 33](../Features/BankImport.feature#L33), use
   `And the import review queue should be empty` instead of
   `And import review queue should be completely cleared`; the latter also
   appears as “empty” elsewhere.

6. [X] **Make navigation an action rather than a state.**
   In the [new-transaction](../Features/BankImport.feature#L88) and
   [exact-duplicate](../Features/BankImport.feature#L109) scenarios, replace
   `When I am on the Import Review page` with
   `When I navigate to the import review page`. Confirm the binding performs
   navigation before adopting this wording; do not merely move it to `Given`,
   since that would remove the stated action.

7. [X] **Use present-tense confirmation wording.**
   In [BankImport.feature](../Features/BankImport.feature#L118), consider
   `Then I should see a confirmation message indicating 10 transactions were accepted`
   instead of `Then I should have seen ...`. Check whether the implementation
   observes a transient message before navigation; if it does, keep the past
   tense or describe that timing explicitly.

### Payee rules

8. [X] **Fix the repeated grammatical error.**
   In [PayeeRules.feature](../Features/PayeeRules.feature#L258), change
   `When I apply matching rules to the that transaction` to
   `When I apply matching rules to that transaction`. Make the same correction
   in the [uncategorized](../Features/PayeeRules.feature#L272) and
   [no-match](../Features/PayeeRules.feature#L293) scenarios, preserving
   `try to` in the latter if it helps signal the unsuccessful attempt.

9. **Make the expected rules visible to the reader.**
   In [PayeeRules.feature](../Features/PayeeRules.feature#L55), replace the vague
   `Then I should see the expected rules` with a table-based assertion such as
   `Then the following rules should be shown:` and list the expected rules.
   Check whether the current assertion checks exact contents, ordering, and regex
   status; preserve those checks rather than assuming it is the same as the
   search-result assertion.

> Overall, I disagree with the genre of feedback seen in #9. From a DRY perspective, the test
> knows what it seeded, so it can know what to expect.

### Reports

10. [X] **Use a consistent point of view for the principal actor.**
    Step bodies should use first person for the scenario's principal actor:
    `When I visit the "Reports" page`, `And I selected the "Expenses" report`,
    and `Then I should see ...`. Reserve third-person or named actors for
    genuinely different participants, such as `"bob" can edit data...` or
    `a new user "david" registers and logs in`.

    Scenario titles and feature descriptions may remain third person. In setup
    or navigation steps, use past tense consistently where the action is already
    complete, such as `And I visited the "Reports" page`, then use present tense
    for an action performed now, such as `When I visit the "Reports" page`.

11. [X] **Make the heading assertion read naturally.**
    In [Reports.feature](../Features/Reports.feature#L33), use
    `Then the page heading should be "Reports"` instead of
    `Then page heading is "Reports"`.

12. **Name the settings actually checked.**
    In [the reload scenario](../Features/Reports.feature#L172), replace
    `And the report configuration should match what I set earlier` with a more
    specific assertion, for example `And the report depth and display period should
    match my earlier selections`, retaining the separate year assertion if needed.
    The current binding checks depth and granularity and, for single-year
    reports, year; it does not claim to verify every configuration setting.
    Review the [multi-year use](../Features/Reports.feature#L405) separately:
    its year range already has its own assertion.

> Overall, I disagree with the genre of feedback seen in #12. From a DRY perspective, the test
> knows what it seeded, so it can know what to expect.

13. **Avoid implying that a report was created in the current scenario.**
    In [the existing-custom-report scenario](../Features/Reports.feature#L581),
    consider `When I select the "Household" report`, followed by
    `Then the "Household" report should be selected` and
    `And the "Household" report should be displayed`. The existing
    “created report” wording is clearer in the creation scenario, so it need
    not be removed there. Confirm how the report is identified by the binding.

### Workspace management

14. [X] **Make the new user's ownership explicit.**
    In [Tenancy.feature](../Features/Tenancy.feature#L20), change
    `Then user should have a workspace ready to use` to
    `Then the new user should have a workspace ready to use`.

15. [X] **Do not imply independence from a selector-only check.**
    In [Tenancy.feature](../Features/Tenancy.feature#L37), consider
    `And at least 2 workspaces should be available in the workspace selector`
    instead of `And I can work with either workspace independently`.
    The existing binding checks the number of selector options, not independent
    work in both workspaces. If independence is the intended claim, add a
    separate behavior check rather than relabeling this one as stronger.

16. [X] **Describe what the owner-permission assertion checks.**
    In [Tenancy.feature](../Features/Tenancy.feature#L165), the step
    `Then I can add, edit, and delete transactions` claims more than its binding
    currently verifies: the delete check is disabled and the active checks
    concern the availability of add and edit controls. Consider
    `Then the add and edit transaction actions should be available`. Preserve
    the separate workspace-setting checks, and restore an actual delete check
    separately if that coverage is desired.

17. [X] **Keep action and outcome phases together.**
    The [viewer](../Features/Tenancy.feature#L139) and
    [editor](../Features/Tenancy.feature#L149) permission scenarios alternate
    `When` and `Then`. Consider splitting each into focused scenarios, or
    restructuring only where the same intermediate behavior remains observable.
    Do not simply move an assertion past a later action if that changes what it
    verifies.

> Yes, this is already flagged as problematic. That needs to be fixes.

### Transaction filtering

18. [X] **Use a plural setup phrase for multiple rows.**
    In [TransactionFiltering.feature](../Features/TransactionFiltering.feature#L22),
    and the other quick-search scenarios with multiple transaction rows, prefer
    `Given I have a workspace with the following transactions:` over
    `Given I have a workspace with a transaction:`. The plural phrase already
    appears in this feature; verify that its binding has equivalent setup and
    shared-state behavior before replacing the singular one.

19. [X] **Name the behavior, not the historical failure, in the scenario title.**
    In [TransactionFiltering.feature](../Features/TransactionFiltering.feature#L74),
    consider `Scenario: Date filters include transactions within the selected range`
    instead of `Scenario: Bug 2271 Transactions date filter can never pass validation`.
    Keep the existing bug category tag for traceability. The new title describes
    the intended outcome rather than suggesting the bug is still present.

### Transaction records

20. **Say what “expected” means where practical.**
    In [TransactionRecord.feature](../Features/TransactionRecord.feature#L24),
    consider `And the fields should show the transaction's current values` instead
    of `And the fields match the expected values`. Likewise, in the
    [creation scenario](../Features/TransactionRecord.feature#L133), replace
    `And it contains the expected list fields` with a statement naming the
    fields and values actually checked, ideally a table if the binding supports
    it. First confirm the assertions' exact scope; do not imply that fields
    omitted from the list are checked.

> Overall, I disagree with the genre of feedback seen in #20. From a DRY perspective, the test
> knows what it seeded, so it can know what to expect.

21. [X] **Describe only the fields edited.**
    In [TransactionRecord.feature](../Features/TransactionRecord.feature#L75),
    rename `Scenario: User edits all fields on transaction details page` to
    `Scenario: User edits source and external ID on the transaction details page`.
    The active steps edit those two fields, not every field. The assertions are
    currently commented out; restoring them is separate test work, not a wording fix.

### Transaction splits

22. [X] **Use the same natural name for the details page.**
    In [TransactionSplits.feature](../Features/TransactionSplits.feature#L25)
    and its repeated uses, change
    `And I am on the transactions detail page for that transaction` to
    `And I am on the transaction details page for that transaction`. This
    matches the terminology already used in transaction-record scenarios.

23. [X] **Clarify the balance invariant.**
    In [TransactionSplits.feature](../Features/TransactionSplits.feature#L34)
    and similar assertions, consider
    `And the total of the splits should match the transaction amount` instead of
    `And the splits total matches the transaction amount`. Keep the separate
    transaction-amount assertion: it also establishes that the original total
    did not change.

24. [X] **Use a less mechanical split-creation phrase.**
    In [TransactionSplits.feature](../Features/TransactionSplits.feature#L37),
    consider `Given I have a transaction for payee "Super Duper Mart" with these splits:`
    instead of `Given I have a workspace with a transaction for payee "Super Duper Mart" having these splits:`.
    Keep “in my workspace” if workspace ownership matters in a particular
    scenario; verify the binding still sets the current transaction and workspace.

### Workspace data

25. [X] **Correct subject–verb agreement and sentence case.**
    In [WorkspaceData.feature](../Features/WorkspaceData.feature#L30), use
    `And the transaction list for "My Finances" is empty` instead of
    `And the transactions for "My Finances" is empty`.
    At [lines 45–46](../Features/WorkspaceData.feature#L45), use
    `And all transactions on the first page are selected` and
    `And all transactions on the first page have been categorized`.
    Also change `Given My workspace ...` to `Given my workspace ...` at
    [line 34](../Features/WorkspaceData.feature#L34) and
    [lines 97 and 105](../Features/WorkspaceData.feature#L97).

26. [X] **Clarify the sample-download range.**
    In [WorkspaceData.feature](../Features/WorkspaceData.feature#L42), check
    whether `default data range` means the default **date** range. If so, use
    `When I download sample OFX data with the default date range`; otherwise,
    name the actual range or simply say `When I download the sample OFX data`
    if the default is not relevant to the behavior.

27. [X] **Use workspace terminology for workspace operations.**
    In [WorkspaceData.feature](../Features/WorkspaceData.feature#L50), consider
    `Rule: Delete workspace data` instead of `Rule: Delete all tenant data`.
    The scenario and feature already speak in terms of workspace data; confirm
    the operation's real scope before changing terminology.

## Adoption order

Start with grammar and obvious typos (1, 5, 8, 14, 22, 25), updating their
bindings together. Next address misleading or opaque claims (9, 12, 15, 16,
20, 21). Treat action/assertion restructuring and binding consolidation (3, 4,
6, 7, 17, 18) as separate, deliberately reviewed changes because they can alter
test execution or coverage. Other suggestions are optional readability
improvements, not a requirement to standardize all wording.
