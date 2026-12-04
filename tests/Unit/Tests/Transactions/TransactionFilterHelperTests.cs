using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Helpers;
using YoFi.V3.Entities.Exceptions;
using YoFi.V3.Entities.Models;

namespace YoFi.V3.Tests.Unit.Application;

[TestFixture]
public class TransactionFilterHelperTests
{
    [Test]
    public void Apply_SanitizesCategoryAndTrimsTextFilters()
    {
        var transaction = new Transaction
        {
            Payee = "  Local Market  ",
            Memo = "Trip expenses",
            Splits =
            [
                new Split { Category = "Home:Utilities" }
            ]
        };

        var result = TransactionFilterHelper.Apply(
                new[] { transaction }.AsQueryable(),
                fromDate: null,
                toDate: null,
                payee: " Market ",
                category: " home :: utilities ",
                memo: " expenses ",
                amount: null,
                uncategorizedOnly: false)
            .ToArray();

        Assert.That(result, Is.EqualTo(new[] { transaction }));
    }

    [Test]
    public void Apply_HierarchyCategoryMatchesExactPathAndDescendantsAtSegmentBoundary()
    {
        var exact = new Transaction
        {
            Payee = "Exact",
            Splits = [new Split { Category = "Some:Thing" }]
        };
        var descendant = new Transaction
        {
            Payee = "Descendant",
            Splits = [new Split { Category = "some:thing:Else" }]
        };
        var similarName = new Transaction
        {
            Payee = "Similar name",
            Splits = [new Split { Category = "Some:Things" }]
        };
        var embedded = new Transaction
        {
            Payee = "Embedded",
            Splits = [new Split { Category = "Many:Some:Things" }]
        };

        var result = ApplyCategory(
            new[] { exact, descendant, similarName, embedded },
            " ^some :: thing ");

        Assert.That(result, Is.EquivalentTo(new[] { exact, descendant }));
    }

    [Test]
    public void Apply_ExpensesMatchesNonReservedRootsAndUncategorized()
    {
        var home = new Transaction { Payee = "Home", Splits = [new Split { Category = "Home:Utilities" }] };
        var uncategorized = new Transaction { Payee = "Uncategorized", Splits = [new Split { Category = "" }] };
        var incomePrefix = new Transaction { Payee = "IncomeTax", Splits = [new Split { Category = "IncomeTax:Refund" }] };
        var income = new Transaction { Payee = "Income", Splits = [new Split { Category = "Income:Salary" }] };
        var taxes = new Transaction { Payee = "Taxes", Splits = [new Split { Category = "Taxes" }] };
        var savings = new Transaction { Payee = "Savings", Splits = [new Split { Category = "Savings:Emergency" }] };
        var transfer = new Transaction { Payee = "Transfer", Splits = [new Split { Category = "transfer:Internal" }] };

        var result = ApplyCategory(
            new[] { home, uncategorized, incomePrefix, income, taxes, savings, transfer },
            " expenses ");

        Assert.That(result, Is.EquivalentTo(new[] { home, uncategorized, incomePrefix }));
    }

    [Test]
    public void Apply_HierarchicalExpensesTreatsExpensesAsLiteralCategory()
    {
        var direct = new Transaction { Payee = "Direct", Splits = [new Split { Category = "Expenses" }] };
        var descendant = new Transaction { Payee = "Descendant", Splits = [new Split { Category = "Expenses:Fees" }] };
        var home = new Transaction { Payee = "Home", Splits = [new Split { Category = "Home" }] };

        var result = ApplyCategory(new[] { direct, descendant, home }, "^Expenses");

        Assert.That(result, Is.EquivalentTo(new[] { direct, descendant }));
    }

    [TestCase("^")]
    [TestCase(" ^ : ")]
    public void Apply_EmptyHierarchyCategoryThrowsFieldKeyedValidationException(string category)
    {
        var exception = Assert.Throws<ValidationException>(() => ApplyCategory([], category));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.ParameterName, Is.EqualTo("category"));
            Assert.That(exception.Message, Is.EqualTo("A category hierarchy filter requires a category."));
        }
    }

    [Test]
    public void Apply_UncategorizedAndCategoryFiltersAreCombined()
    {
        var uncategorizedHome = new Transaction
        {
            Payee = "Uncategorized home",
            Splits = [new Split { Category = "" }, new Split { Category = "Home" }]
        };
        var categorizedHome = new Transaction
        {
            Payee = "Categorized home",
            Splits = [new Split { Category = "Home" }]
        };

        var result = TransactionFilterHelper.Apply(
                new[] { uncategorizedHome, categorizedHome }.AsQueryable(),
                fromDate: null,
                toDate: null,
                payee: null,
                category: "^Home",
                memo: null,
                amount: null,
                uncategorizedOnly: true)
            .ToArray();

        Assert.That(result, Is.EqualTo(new[] { uncategorizedHome }));
    }

    [Test]
    public void Apply_UsesSharedAmountParserAndKeepsZeroActive()
    {
        var zero = new Transaction { Payee = "Zero", Amount = 0m };
        var positive = new Transaction { Payee = "Positive", Amount = 42m };
        var negative = new Transaction { Payee = "Negative", Amount = -42m };

        var zeroResult = TransactionFilterHelper.Apply(
            new[] { zero, positive, negative }.AsQueryable(),
            fromDate: null, toDate: null, payee: null, category: null, memo: null, amount: " $0.00 ",
            uncategorizedOnly: false).ToArray();
        var signedResult = TransactionFilterHelper.Apply(
            new[] { zero, positive, negative }.AsQueryable(),
            fromDate: null, toDate: null, payee: null, category: null, memo: null, amount: "+$42",
            uncategorizedOnly: false).ToArray();
        var unsignedResult = TransactionFilterHelper.Apply(
            new[] { zero, positive, negative }.AsQueryable(),
            fromDate: null, toDate: null, payee: null, category: null, memo: null, amount: "42",
            uncategorizedOnly: false).ToArray();

        Assert.That(zeroResult, Is.EqualTo(new[] { zero }));
        Assert.That(signedResult, Is.EqualTo(new[] { positive }));
        Assert.That(unsignedResult, Is.EquivalentTo(new[] { positive, negative }));
    }

    [TestCase("not-an-amount")]
    [TestCase("79228162514264337593543950336")]
    public void Apply_InvalidAmountThrowsFieldKeyedValidationException(string amount)
    {
        var exception = Assert.Throws<ValidationException>(() =>
            TransactionFilterHelper.Apply(
                Array.Empty<Transaction>().AsQueryable(),
                fromDate: null, toDate: null, payee: null, category: null, memo: null, amount,
                uncategorizedOnly: false));

        Assert.That(exception!.ParameterName, Is.EqualTo("amount"));
    }

    [Test]
    public void Apply_IncludesDateBoundsAndRejectsReversedRange()
    {
        var first = new Transaction { Date = new DateOnly(2024, 1, 1) };
        var second = new Transaction { Date = new DateOnly(2024, 1, 2) };
        var third = new Transaction { Date = new DateOnly(2024, 1, 3) };
        var transactions = new[] { first, second, third }.AsQueryable();

        var inclusiveRange = TransactionFilterHelper.Apply(
            transactions,
            fromDate: new DateOnly(2024, 1, 1),
            toDate: new DateOnly(2024, 1, 2),
            payee: null,
            category: null,
            memo: null,
            amount: null,
            uncategorizedOnly: false).ToArray();
        var exception = Assert.Throws<ValidationException>(() =>
            TransactionFilterHelper.Apply(
                transactions,
                fromDate: new DateOnly(2024, 1, 3),
                toDate: new DateOnly(2024, 1, 2),
                payee: null,
                category: null,
                memo: null,
                amount: null,
                uncategorizedOnly: false));

        Assert.That(inclusiveRange, Is.EqualTo(new[] { first, second }));
        Assert.That(exception!.ParameterName, Is.EqualTo("fromDate"));
    }

    private static Transaction[] ApplyCategory(IEnumerable<Transaction> transactions, string? category)
        => TransactionFilterHelper.Apply(
                transactions.AsQueryable(),
                fromDate: null,
                toDate: null,
                payee: null,
                category,
                memo: null,
                amount: null,
                uncategorizedOnly: false)
            .ToArray();

    [Test]
    public void ApplyQuickSearch_SanitizesOnlyCategoryPredicateAndOmitsEmptyCategoryPredicate()
    {
        var categoryMatch = new Transaction
        {
            Payee = "Unrelated payee",
            Splits = [new Split { Category = "Home:Utilities" }]
        };
        var literalMatch = new Transaction { Payee = "home : utilities" };
        var unrelated = new Transaction
        {
            Payee = "Unrelated",
            Splits = [new Split { Category = "Food" }]
        };
        var transactions = new[] { categoryMatch, literalMatch, unrelated }.AsQueryable();

        var sanitizedCategoryResult = TransactionSearchHelper.Apply(transactions, " home : utilities ").ToArray();
        var emptyCategoryResult = TransactionSearchHelper.Apply(transactions, ":").ToArray();

        Assert.That(sanitizedCategoryResult, Is.EquivalentTo(new[] { categoryMatch, literalMatch }));
        Assert.That(emptyCategoryResult, Is.EqualTo(new[] { literalMatch }));
    }
}
