using System.Globalization;
using YoFi.V3.Entities.Models;

namespace YoFi.V3.Application.Helpers;

/// <summary>
/// Represents a parsed transaction amount search and its sign restriction.
/// </summary>
/// <param name="Amount">The parsed amount, including any explicit negative sign.</param>
/// <param name="HasExplicitSign">Whether the search restricts matching to the specified sign.</param>
internal readonly record struct TransactionAmountSearch(decimal Amount, bool HasExplicitSign);

/// <summary>
/// Builds transaction quick-search queries and parses optional amount comparisons.
/// </summary>
/// <remarks>
/// Text matching uses provider-translatable lowercase and literal substring expressions.
/// SQLite's built-in lowercase handling supports ASCII case matching only.
/// </remarks>
internal static partial class TransactionSearchHelper
{
    /// <summary>
    /// Adds a search restriction without executing or materializing the transaction query.
    /// </summary>
    /// <param name="query">The transaction query with any existing tenant, date, and ordering constraints.</param>
    /// <param name="search">The search term; null, empty, or whitespace-only values leave the query unchanged.</param>
    /// <returns>A query matching any searchable text field or the parsed transaction amount.</returns>
    /// <remarks>
    /// Trims the term and searches payee, transaction memo, and every split's category and memo.
    /// Numeric terms also match transaction amounts: unsigned terms match either sign,
    /// while explicitly signed terms require exact signed equality. Invalid amounts remain text-only searches.
    /// </remarks>
    public static IQueryable<Transaction> Apply(IQueryable<Transaction> query, string? search)
    {
        var term = search?.Trim();
        if (string.IsNullOrEmpty(term))
        {
            return query;
        }

        // Keep matching in the provider; SQLite's built-in lower() is ASCII-only.
        var normalizedTerm = term.ToLowerInvariant();
        var normalizedCategoryTerm = CategoryHelper.SanitizeCategory(term).ToLowerInvariant();
        var hasAmountSearch = TryParseAmount(term, out var amountSearch);

        if (string.IsNullOrEmpty(normalizedCategoryTerm))
        {
            return query.Where(transaction =>
                transaction.Payee.ToLower().Contains(normalizedTerm)
                || (transaction.Memo != null && transaction.Memo.ToLower().Contains(normalizedTerm))
                || transaction.Splits.Any(split => split.Memo != null && split.Memo.ToLower().Contains(normalizedTerm))
                || (hasAmountSearch
                    && (transaction.Amount == amountSearch.Amount
                        || (!amountSearch.HasExplicitSign && transaction.Amount == -amountSearch.Amount))));
        }

        return query.Where(transaction =>
            transaction.Payee.ToLower().Contains(normalizedTerm)
            || (transaction.Memo != null && transaction.Memo.ToLower().Contains(normalizedTerm))
            || transaction.Splits.Any(split => split.Category.ToLower().Contains(normalizedCategoryTerm))
            || transaction.Splits.Any(split => split.Memo != null && split.Memo.ToLower().Contains(normalizedTerm))
            || (hasAmountSearch
                && (transaction.Amount == amountSearch.Amount
                    || (!amountSearch.HasExplicitSign && transaction.Amount == -amountSearch.Amount))));
    }

    /// <summary>
    /// Attempts to parse an invariant-culture decimal search term with optional currency and sign prefixes.
    /// </summary>
    /// <param name="term">The already-trimmed search term.</param>
    /// <param name="amountSearch">The parsed amount and sign restriction, or the default value if parsing fails.</param>
    /// <returns>True when the term has an accepted numeric format and fits within the decimal range.</returns>
    /// <remarks>
    /// Accepts one optional dollar prefix and one optional sign, with the sign before or after the dollar.
    /// Numbers use ASCII digits, an optional decimal point, and optional comma-separated groups of three digits.
    /// Other currency symbols, exponents, whitespace, repeated prefixes, and malformed grouping are rejected.
    /// </remarks>
    public static bool TryParseAmount(string term, out TransactionAmountSearch amountSearch)
    {
        amountSearch = default;

        ParsePrefixes(term, out var index, out var sign);
        var number = term[index..];
        if (!IsValidNumber(number))
        {
            return false;
        }

        if (!TryParseDecimal(number, sign, out var amount))
        {
            return false;
        }

        amountSearch = new TransactionAmountSearch(amount, sign.HasValue);
        return true;
    }

    private static void ParsePrefixes(string term, out int index, out char? sign)
    {
        index = 0;
        sign = null;

        if (index < term.Length && IsSign(term[index]))
        {
            sign = term[index++];
        }

        var hasCurrencyPrefix = index < term.Length && term[index] == '$';
        if (hasCurrencyPrefix)
        {
            index++;
        }

        if (sign is null && hasCurrencyPrefix && index < term.Length && IsSign(term[index]))
        {
            sign = term[index++];
        }
    }

    private static bool TryParseDecimal(string number, char? sign, out decimal amount)
    {
        var normalizedNumber = number.Replace(",", string.Empty, StringComparison.Ordinal);
        if (sign is '-' or '+')
        {
            normalizedNumber = string.Concat(sign.Value, normalizedNumber);
        }

        return decimal.TryParse(
            normalizedNumber,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out amount);
    }

    /// <summary>
    /// Validates the unsigned numeric portion before invariant decimal parsing.
    /// </summary>
    /// <param name="number">The numeric portion after removing any currency and sign prefixes.</param>
    /// <returns>True for ASCII digits with an optional decimal point and correctly grouped thousands separators.</returns>
    private static bool IsValidNumber(string number)
    {
        if (number.Length == 0)
        {
            return false;
        }

        var decimalIndex = number.IndexOf('.');
        if (decimalIndex != number.LastIndexOf('.'))
        {
            return false;
        }

        return decimalIndex < 0
            ? IsValidGroupedInteger(number)
            : IsValidDecimalParts(number, decimalIndex);
    }

    private static bool IsValidDecimalParts(string number, int decimalIndex)
    {
        var integerPart = number[..decimalIndex];
        var fractionalPart = number[(decimalIndex + 1)..];
        if (!IsValidDigits(fractionalPart))
        {
            return false;
        }

        return integerPart.Length == 0
            ? fractionalPart.Length > 0
            : IsValidGroupedInteger(integerPart);
    }

    /// <summary>
    /// Determines whether every character in the value is an ASCII digit.
    /// </summary>
    /// <param name="value">The string to inspect.</param>
    /// <returns>True when the value contains no non-digit characters; an empty value is valid.</returns>
    private static bool IsValidDigits(string value) => value.All(char.IsAsciiDigit);

    /// <summary>
    /// Validates the comma-grouped integer portion of a number.
    /// </summary>
    /// <param name="integerPart">The digits before the decimal point, possibly containing comma separators.</param>
    /// <returns>True when every group is ASCII digits and the groups follow the 1-3 digit leading, 3-digit trailing pattern.</returns>
    private static bool IsValidGroupedInteger(string integerPart)
    {
        var groups = integerPart.Split(',');

        if (groups.Any(group => group.Length == 0 || group.Any(character => !char.IsAsciiDigit(character))))
        {
            return false;
        }

        return groups.Length == 1
            || (groups[0].Length is > 0 and < 4 && groups.Skip(1).All(group => group.Length == 3));
    }

    /// <summary>
    /// Determines whether a character is an explicit amount sign.
    /// </summary>
    /// <param name="character">The character to inspect.</param>
    /// <returns>True for a plus or minus sign.</returns>
    private static bool IsSign(char character) => character is '+' or '-';
}
