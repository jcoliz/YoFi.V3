/**
 * Parses and serializes report and transaction deep-link advanced-filter query parameters.
 */
import type { LocationQuery } from 'vue-router'
import {
  emptyTransactionAdvancedFilters,
  type TransactionAdvancedFilters,
} from '~/types/transactionFilters'

const datePattern = /^\d{4}-\d{2}-\d{2}$/

function singleValue(query: LocationQuery, key: string): string | undefined {
  const value = query[key]
  if (Array.isArray(value) || value === null || value === undefined) return undefined
  return value
}

function isValidDate(value: string): boolean {
  if (!datePattern.test(value)) return false
  const [year, month, day] = value.split('-').map(Number)
  const date = new Date(Date.UTC(year!, month! - 1, day!))
  return (
    date.getUTCFullYear() === year && date.getUTCMonth() === month! - 1 && date.getUTCDate() === day
  )
}

/**
 * Parses recognized transaction filter query parameters without broadening malformed links.
 *
 * @param query Current route query object.
 * @returns Complete filters, or null if no recognized filters are present or values are invalid.
 */
export function parseTransactionFilterQuery(
  query: LocationQuery,
): TransactionAdvancedFilters | null {
  const recognized = ['fromDate', 'toDate', 'category', 'uncategorizedOnly']
  if (!recognized.some((key) => Object.prototype.hasOwnProperty.call(query, key))) return null

  for (const key of recognized) {
    if (Array.isArray(query[key]) || query[key] === null) return null
  }

  const fromDate = singleValue(query, 'fromDate') ?? ''
  const toDate = singleValue(query, 'toDate') ?? ''
  if ((fromDate && !isValidDate(fromDate)) || (toDate && !isValidDate(toDate))) return null
  if (fromDate && toDate && fromDate > toDate) return null

  const uncategorized = singleValue(query, 'uncategorizedOnly')
  if (uncategorized !== undefined && uncategorized !== 'true' && uncategorized !== 'false')
    return null

  return {
    ...emptyTransactionAdvancedFilters(),
    fromDate,
    toDate,
    category: singleValue(query, 'category') ?? '',
    uncategorizedOnly: uncategorized === 'true',
  }
}

/**
 * Serializes applied advanced filters for replacement in the Transactions route.
 *
 * @param filters Complete applied transaction filters.
 * @returns Query parameter strings for the four drilldown-capable filter fields.
 */
export function transactionFilterQuery(
  filters: TransactionAdvancedFilters,
): Record<string, string> {
  const result: Record<string, string> = {}
  if (filters.fromDate) result.fromDate = filters.fromDate
  if (filters.toDate) result.toDate = filters.toDate
  if (filters.category) result.category = filters.category
  if (filters.uncategorizedOnly) result.uncategorizedOnly = 'true'
  return result
}
