@category:feature-2207
@category:reports
Feature: Reports
  As a YoFi user
  I want to view summaries of my financial activity
  So that I can understand my income, expenses, and savings

  Detailed aggregation, filtering, and ordering rules are covered by lower-level tests.
  These scenarios check representative reports and selection persistence end to end.

  Background:
    Given the application is running
    And I am logged in as a user with "Editor" role
    # The existing seeding step dates transactions today, keeping them in the default report year.
    And I have a workspace with a transaction:
      | Payee           | Amount  | Category                |
      | Employer        | 1000.05 | Income:Salary           |
      | Bank            | 50.00   | Income:Interest         |
      | Supermarket     | -59.90  | Food:Groceries          |
      | Restaurant      | -39.90  | Food:Dining             |
      | Utility         | -100.40 | Home:Utilities          |
      | Savings Deposit | -200.50 | Savings:Emergency:Bank  |
      | Retirement      | -300.95 | Savings:Retirement:Fund |

  @category:story-2248
  Rule: Users can run built-in reports

    @pri:1
    @id:1
    @category:smoke
    Scenario Outline: View a representative financial report
      When user visits the "Reports" page
      Then the page heading should be "Reports"
      When I select the <Report> report
      Then the selected report should be <Report>
      Then the displayed report should be <Report>

      # Gherkin.Generator issue #39 to support dynamic category values
      #And the report should include these categories:
      #  | Category   |
      #  | <Category> |

      # Until that's done, we will work around it
      And the report should include the category <Category>

      And the report grand total should be <Total>
      And the report should show <Periods> amounts

      Examples:
        | Report          | Category  | Total   | Periods |
        | Income          | Salary    | 1050 | annual  |
        | Expenses Detail | Groceries | -200 | monthly |
        | Savings Detail  | Bank      | -501 | annual  |

    @pri:1
    @id:2
    Scenario: Remember the selected report after reloading the page
      When user visits the "Reports" page
      And I select the "Expenses Detail" report
      Then the displayed report should be "Expenses Detail"
      When I reload the reports page
      Then the selected report should be "Expenses Detail"
      And the displayed report should be "Expenses Detail"
      And the report should include these categories:
        | Category  |
        | Food      |
        | Groceries |
        | Dining    |
      And the report grand total should be -200

    @pri:1
    @id:3
    Scenario: All Detail includes every category family in the workspace
      When user visits the "Reports" page
      And I select the "All Detail" report
      Then the displayed report should be "All Detail"
      And the report should include these categories:
        | Category   |
        | Income     |
        | Salary     |
        | Interest   |
        | Food       |
        | Groceries  |
        | Dining     |
        | Home       |
        | Utilities  |
        | Savings    |
        | Emergency  |
        | Retirement |
      And the report grand total should be 348
      And the report should show monthly amounts

  @category:story-2249
  Rule: [User Can] Configure report display

    @pri:1
    @id:4
    @category:scenario-2228
    Scenario: Select a historical report year
      Given I have a workspace with the following transactions:
        | Date       | Payee             | Amount | Category      |
        | 2023-12-31 | Previous Employer | 75.10  | Income:Salary |
        | 2024-01-01 | Employer January  | 100.95 | Income:Salary |
        | 2024-12-31 | Employer December | 25.05  | Income:Salary |
      When user visits the "Reports" page
      And I select the "Income" report
      And I select report year 2024
      Then the report year should be 2024
      And the report grand total should be 126

    @pri:2
    @id:5
    @category:scenario-2228
    Scenario: Keep the workspace year when switching reports and reloading
      Given I have a workspace with the following transactions:
        | Date       | Payee             | Amount | Category       |
        | 2023-12-31 | Previous Employer | 75.00  | Income:Salary  |
        | 2024-01-01 | Employer January  | 100.00 | Income:Salary  |
        | 2024-12-31 | Employer December | 25.00  | Income:Salary  |
        | 2024-06-15 | Historical Store  | -10.00 | Food:Groceries |
      When user visits the "Reports" page
      And I select the "Income" report
      And I select report year 2023
      And I select report year 2024
      And I select the "Expenses Detail" report
      And I select the "All Detail" report
      And I reload the reports page
      Then the selected report should be "All Detail"
      And the report year should be 2024
      And the report grand total should be 115

    @id:6
    Scenario: Configure period display and retain the workspace year
      Given I have a workspace with the following transactions:
        | Date       | Payee   | Amount | Category       |
        | 2024-01-15 | Employer | 125.00 | Income:Salary |
        | 2024-02-15 | Grocery  | -40.00 | Food:Groceries |
      When user visits the "Reports" page
      And I select report year 2024
      And I select the "Income Detail" report
      And I select annual-only report display
      Then the report year should be 2024
      And the report should show annual amounts
      And the report grand total should be 125

    @id:7
    Scenario: Configure category depth and preserve hidden roll-ups
      Given I have a workspace with the following transactions:
        | Date       | Payee  | Amount | Category             |
        | 2024-03-15 | Grocer | -40.00 | Home:Utilities:Power |
        | 2024-04-15 | Bank   | -20.00 | Home:Banking:Checking |
      When user visits the "Reports" page
      And I select report year 2024
      And I select the "Expenses Detail" report
      And I select report depth 1
      Then the report should include the category Home
      And the report should not include the category Utilities
      And the report grand total should be -60

    @id:8
    Scenario: Restore report-specific display settings after reload
      Given I have a workspace with a transaction:
        | Date       | Payee  | Amount | Category             |
        | 2024-03-15 | Grocer | -40.00 | Home:Utilities:Power |
      When user visits the "Reports" page
      And I select report year 2024
      And I select the "Expenses Detail" report
      And I select report depth 3
      And I select annual-only report display
      And I reload the reports page
      Then the selected report should be "Expenses Detail"
      And the report configuration should match what I set earlier
      And the report should include the category Power

  @category:story-2346
  @category:report-drilldown
  Rule: [User Can] investigate the transactions behind report values

    @category:smoke
    Scenario: Investigating a subtotal row opens its annual transactions
      Given I have a workspace with the following transactions:
        | Date       | Payee              | Amount | Category       |
        | 2025-02-10 | Home rent          | -900.00 | Home           |
        | 2025-06-15 | Home utility       | -100.00 | Home:Utilities |
        | 2025-03-01 | Restaurant visit   | -40.00  | Food:Dining    |
      When user visits the "Reports" page
      And I select report year 2025
      And I select the "Expenses Detail" report
      And I open the Home row drilldown in a new Transactions tab
      Then the transaction filters should be:
        | Filter    | Value      |
        | From Date | 2025-01-01 |
        | To Date   | 2025-12-31 |
        | Category  | ^Home      |
      And the following transactions should be shown:
        | Payee        |
        | Home rent    |
        | Home utility |

    Scenario: Investigating a monthly cell includes the category and month
      Given I have a workspace with the following transactions:
        | Date       | Payee           | Amount | Category       |
        | 2025-03-10 | March utility   | -75.00 | Home:Utilities |
        | 2025-04-10 | April utility   | -80.00 | Home:Utilities |
        | 2025-03-20 | March groceries | -60.00 | Food:Groceries |
      When user visits the "Reports" page
      And I select report year 2025
      And I select the "Expenses Detail" report
      And I open the March amount for Utilities in a new Transactions tab
      Then the transaction filters should be:
        | Filter    | Value           |
        | From Date | 2025-03-01      |
        | To Date   | 2025-03-31      |
        | Category  | ^Home:Utilities |
      And the following transactions should be shown:
        | Payee         |
        | March utility |

    Scenario: Investigating a month column uses the report category scope
      Given I have a workspace with the following transactions:
        | Date       | Payee             | Amount  | Category      |
        | 2025-05-15 | May salary        | 1200.00 | Income:Salary |
        | 2025-05-20 | May utility       | -100.00 | Home:Utilities|
        | 2025-04-15 | April salary      | 1100.00 | Income:Salary |
      When user visits the "Reports" page
      And I select report year 2025
      And I select the "Income Detail" report
      And I open the May column total in a new Transactions tab
      Then the transaction filters should be:
        | Filter    | Value      |
        | From Date | 2025-05-01 |
        | To Date   | 2025-05-31 |
        | Category  | ^Income    |
      And the following transactions should be shown:
        | Payee      |
        | May salary |

    Scenario: Expenses moniker and hierarchy filters remain visible and editable
      Given I have a workspace with the following transactions:
        | Date       | Payee             | Amount | Category       |
        | 2025-01-15 | Salary            | 1000.00 | Income:Salary  |
        | 2025-02-15 | Home payment      | -900.00 | Home           |
        | 2025-03-15 | Home utility      | -100.00 | Home:Utilities |
        | 2025-04-15 | Income tax prep   | -50.00  | IncomeTax      |
      When user visits the "Reports" page
      And I select report year 2025
      And I select the "Expenses" report
      And I open the annual report total in a new Transactions tab
      And I change the Category filter from Expenses to ^Home
      Then the transaction filters should be:
        | Filter    | Value      |
        | From Date | 2025-01-01 |
        | To Date   | 2025-12-31 |
        | Category  | ^Home      |
      And the following transactions should be shown:
        | Payee        |
        | Home payment |
        | Home utility |

    Scenario: Investigating an uncategorized report row uses the uncategorized filter
      Given I have a workspace with the following transactions:
        | Date       | Payee             | Amount | Category       |
        | 2025-07-15 | Uncategorized buy | -25.00 |                |
        | 2025-07-16 | Categorized buy   | -30.00 | Home:Utilities |
      When user visits the "Reports" page
      And I select report year 2025
      And I select the "Expenses" report
      And I open the Uncategorized row drilldown in a new Transactions tab
      Then the transaction filters should be:
        | Filter             | Value      |
        | From Date          | 2025-01-01 |
        | To Date            | 2025-12-31 |
        | Category           |            |
        | Uncategorized Only | true       |
      And the following transactions should be shown:
        | Payee             |
        | Uncategorized buy |

  @category:story-2344
  @category:report-summary
  Rule: [User Can] View a report summarizing their financial situation

    @pri:1
    @id:1
    @category:smoke
    Scenario: View the annual financial summary
      Given I have a workspace with the following transactions:
        | Date       | Payee       | Amount   | Category          |
        | 2025-01-15 | Employer    | 1000.00  | Income:Salary     |
        | 2025-01-20 | Revenue     | -100.00  | Taxes:Income      |
        | 2025-02-10 | Supermarket | -400.00  | Food:Groceries    |
        | 2025-02-15 | Bank        | -200.00  | Savings:Emergency |
      When user visits the "Financial Summary" page
      And I select report year 2025
      Then the Income summary total should be 1000
      And the Taxes summary total should be -100
      And the "Net Income" summary total should be 900
      And the Expenses summary total should be -400
      And the Savings summary total should be -200
      And the "Net Savings" summary total should be 500

    @pri:1
    @id:2
    Scenario: Open the detailed report behind a summary section
      Given I have a workspace with a transaction:
        | Date       | Payee    | Amount  | Category      |
        | 2025-03-15 | Employer | 1000.00 | Income:Salary |
      When user visits the "Financial Summary" page
      And I select report year 2025
      And I open the Income summary details
      Then the displayed report should be "Income Detail"
      And the report year should be 2025
      And the report should include the category Salary

    @pri:2
    @id:3
    Scenario: Calculated percentages use signed summary totals
      Given I have a workspace with the following transactions:
        | Date       | Payee       | Amount  | Category       |
        | 2025-04-15 | Employer    | 1000.00 | Income:Salary  |
        | 2025-04-20 | Tax payment | -250.00 | Taxes:Federal  |
        | 2025-05-01 | Store       | -600.00 | Home:Supplies  |
      When user visits the "Financial Summary" page
      And I select report year 2025
      Then the "Net Income" summary total should be "750"
      And the "Net Income" summary percentage should be "75%"
      And the "Net Savings" summary total should be "150"
      And the "Net Savings" summary percentage should be "20%"

    @pri:2
    @id:4
    Scenario: Summary calculations show undefined percentages when the denominator is zero
      Given I have a workspace with the following transactions:
        | Date       | Payee       | Amount   | Category          |
        | 2025-06-15 | Employer    | 1000.00  | Income:Salary     |
        | 2025-06-16 | Refund      | -1000.00 | Income:Refund     |
        | 2025-06-17 | Tax paid    | -100.00  | Taxes:Federal     |
        | 2025-06-18 | Tax refund  | 100.00   | Taxes:Federal     |
      When user visits the "Financial Summary" page
      And I select report year 2025
      Then the "Net Income" summary percentage should be unavailable
      And the "Net Savings" summary percentage should be unavailable

  @category:story-2345
  @category:report-years
  Rule: [User Can] View complete history of income/expenses over multiple years

    @id:1
    Scenario: Multi-year report defaults to the known transaction timeframe
      Given editor-user owns a workspace called "Report Years"
      And The workspace has the following transactions:
        | Date       | Payee        | Amount | Category      |
        | 2022-01-01 | Old salary   | 100.00 | Income:Salary |
        | 2024-12-31 | New salary   | 200.00 | Income:Salary |
      When user visits the "Reports" page
      And I select the "Report Years" workspace
      And I select the "Income" report
      And I select multi-year report display
      Then the report year range should be 2022 through 2024
      And the report should show multi-year amounts
      And the report should show year columns:
        | Year |
        | 2022 |
        | 2023 |
        | 2024 |
      And the report grand total should be 300

    @id:2
    Scenario: User chooses a narrower year range
      Given editor-user owns a workspace called "Report Years"
      And The workspace has the following transactions:
        | Date       | Payee         | Amount | Category       |
        | 2022-06-15 | Old groceries | -20.00 | Food:Groceries |
        | 2023-06-15 | Groceries     | -30.00 | Food:Groceries |
        | 2024-06-15 | New groceries | -40.00 | Food:Groceries |
      When user visits the "Reports" page
      And I select the "Report Years" workspace
      And I select the "Expenses" report
      And I select multi-year report display
      And I select report year range 2023 through 2024
      Then the report year range should be 2023 through 2024
      And the report should show multi-year amounts
      And the report should show year columns:
        | Year |
        | 2023 |
        | 2024 |
      And the report grand total should be -70

    @id:3
    Scenario: Multi-year range and category depth are report-specific
      Given editor-user owns a workspace called "Report Years"
      And The workspace has the following transactions:
        | Date       | Payee   | Amount | Category             |
        | 2023-03-15 | Utility | -30.00 | Home:Utilities:Power |
        | 2024-03-15 | Utility | -40.00 | Home:Utilities:Power |
      When user visits the "Reports" page
      And I select the "Report Years" workspace
      And I select the "Expenses Detail" report
      And I select multi-year report display
      And I select report year range 2023 through 2024
      And I select report depth 3
      And I select the "Income" report
      And I select the "Expenses Detail" report
      And I reload the reports page
      Then the report configuration should match what I set earlier
      And the report year range should be 2023 through 2024
      And the report should show multi-year amounts
      And the report should include the category Power

    @id:4
    Scenario: Reset restores report definition defaults without changing the workspace year
      Given editor-user owns a workspace called "Report Years"
      And The workspace has the following transactions:
        | Date       | Payee   | Amount | Category      |
        | 2023-03-15 | Salary  | 100.00 | Income:Salary |
        | 2024-03-15 | Salary  | 125.00 | Income:Salary |
      When user visits the "Reports" page
      And I select the "Report Years" workspace
      And I select report year 2024
      And I select the "Income Detail" report
      And I select multi-year report display
      And I select report year range 2023 through 2024
      And I reset the report display settings
      Then the report year should be 2024
      And the report should show monthly amounts

  @category:report-charts
  @category:story-2343
  Rule: [User Can] view a report in chart form

    @id:1
    @category:smoke
    Scenario: View an annual same-sign report as a donut chart
      When user visits the "Reports" page
      And I select the "Expenses" report
      Then the report should display a "doughnut" chart
      And the report table should remain visible

    # TODO: When we have Rule background available, put this first step in the background.

    @id:2
    Scenario: View a mixed-sign annual report as a bar chart
      Given editor-user owns a workspace called "Report Charts"
      And The workspace has the following transactions:
      | Date       | Payee        | Amount  | Category          |
      | 2025-01-10 | Employer     | 1000.00 | Income:Salary     |
      | 2025-02-10 | Supermarket  | -40.00  | Food:Groceries    |
      When user visits the "Reports" page
      And I select the "Report Charts" workspace
      And I select report year 2025
      And I select the "All" report
      Then the report should display a "bar" chart
      And the report table should remain visible

    @id:3
    Scenario: View a monthly report as a line chart
      Given editor-user owns a workspace called "Report Charts"
      And The workspace has the following transactions:
        | Date       | Payee       | Amount | Category        |
        | 2024-01-10 | Supermarket | -40.00 | Food:Groceries |
        | 2025-01-10 | Supermarket | -50.00 | Food:Groceries |
      When user visits the "Reports" page
      And I select the "Report Charts" workspace
      And I select the "Expenses Detail" report
      And I select report year 2025
      And I select monthly report display
      Then the report should display a "line" chart
      And the report table should remain visible


    @id:4
    Scenario: View a multi-year report as a line chart
      Given editor-user owns a workspace called "Report Charts"
      And The workspace has the following transactions:
        | Date       | Payee       | Amount | Category        |
        | 2024-01-10 | Supermarket | -40.00 | Food:Groceries |
        | 2025-01-10 | Supermarket | -50.00 | Food:Groceries |
      When user visits the "Reports" page
      And I select the "Report Charts" workspace
      And I select the "Expenses" report
      And I select multi-year report display
      And I select report year range 2024 through 2025
      Then the report should display a "line" chart
      And the report table should remain visible

  @category:story-2280
  @category:report-custom
  Rule: [User Can] Define custom reports

    @id:1
    @category:smoke
    Scenario: Editor creates a custom report from a built-in report
      Given editor-user owns a workspace called "Report Custom"
      And the workspace has the following transactions:
        | Date       | Payee       | Amount  | Category       |
        | 2025-01-15 | Utility     | -100.00 | Home:Utilities |
        | 2025-02-15 | Restaurant  | -40.00  | Food:Dining    |
      And user visited the "Reports" page
      And user selected the "Report Custom" workspace
      And user selected report year 2025
      And user selected the "Expenses" report
      When I edit the current report as a custom report
      And I set the custom report definition:
        | Field                  | Value     |
        | Name                   | Household |
        | ID                     | c-home-1  |
        | Category Scope         | Home      |
        | Category Column Header | Household |
      And I preview the custom report definition
      And I save the custom report definition
      Then the created report should be selected
      And the created report should be displayed
      And the report should include the category Utilities
      And the report should not include the category Dining
      And the report grand total should be -100

    @id:2
    Scenario: Viewer previews changes to a built-in report but cannot save it
      Given editor-user owns a workspace called "Report Custom"
      And the workspace has the following transactions:
        | Date       | Payee       | Amount  | Category       |
        | 2025-01-15 | Utility     | -100.00 | Home:Utilities |
        | 2025-02-15 | Restaurant  | -40.00  | Food:Dining    |
      And "viewer" can view data in this workspace
      And I switched to user "viewer"
      And user visited the "Reports" page
      And user selected the "Report Custom" workspace
      And user selected report year 2025
      And user selected the "Expenses" report
      When I edit the current report as a custom report
      And I set the custom report definition:
        | Field                  | Value          |
        | Name                   | Viewer Preview |
        | ID                     | c-viewer-1     |
        | Category Scope         | Home           |
        | Category Column Header | Household      |
      And I preview the custom report definition
      Then I see an unsaved custom report preview
      And the custom report save action is unavailable
      And the selected report should be "Expenses"
      And the report should include the category Utilities
      And the report should not include the category Dining
      And the report picker does not contain "Viewer Preview"

    @id:3
    Scenario: Custom reports are isolated by workspace
      Given editor-user owns a workspace called "Personal Reports"
      And the workspace has a custom report:
        | ID            | Name            | Category Scope |
        | c-personal-1  | Personal Detail | Home           |
      And editor-user owns a workspace called "Shared Reports"
      When user visits the "Reports" page
      And I select the "Shared Reports" workspace
      Then the report picker does not contain "Personal Detail"

    @id:4
    Scenario: Export workspace data includes custom reports
      Given editor-user owns a workspace called "Report Custom Export"
      And the workspace has a custom report:
        | ID            | Name             | Category Scope |
        | c-household-1 | Household Detail | Home           |
      When I export my entire workspace data
      Then I should receive a file containing my workspace data
      And the exported file should include the created custom report

    @id:5
    Scenario: Viewer can select and view an existing custom report
      Given editor-user owns a workspace called "Report Custom"
      And the workspace has the following transactions:
        | Date       | Payee       | Amount  | Category       |
        | 2025-01-15 | Utility     | -100.00 | Home:Utilities |
        | 2025-02-15 | Restaurant  | -40.00  | Food:Dining    |
      And the workspace has a custom report:
        | ID       | Name      | Category Scope | Category Column Header | Default Depth |
        | c-home-1 | Household | Home           | Household              | 2             |
      And "viewer" can view data in this workspace
      And I switched to user "viewer"
      And user visited the "Reports" page
      And user selected the "Report Custom" workspace
      And user selected report year 2025
      When I select the created report
      Then the created report should be selected
      And the created report should be displayed
      And the report should include the category Utilities
      And the report should not include the category Dining
      And the report grand total should be -100
