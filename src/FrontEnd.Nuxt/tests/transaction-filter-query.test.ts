import { describe, expect, it } from 'vitest'
import { parseTransactionFilterQuery, transactionFilterQuery } from '~/utils/transactionFilterQuery'
import { emptyTransactionAdvancedFilters } from '~/types/transactionFilters'

describe('transaction drilldown filter query', () => {
  it('round-trips report filter parameters', () => {
    const filters = {
      ...emptyTransactionAdvancedFilters(),
      fromDate: '2025-03-01',
      toDate: '2025-03-31',
      category: '^Home:Utilities',
    }

    expect(transactionFilterQuery(filters)).toEqual({
      fromDate: '2025-03-01',
      toDate: '2025-03-31',
      category: '^Home:Utilities',
    })
    expect(
      parseTransactionFilterQuery({
        fromDate: '2025-03-01',
        toDate: '2025-03-31',
        category: '^Home:Utilities',
      }),
    ).toEqual(filters)
  })

  it('rejects partial, inverted, malformed, and duplicate date values', () => {
    expect(parseTransactionFilterQuery({ fromDate: '2025-03-01' })).not.toBeNull()
    expect(
      parseTransactionFilterQuery({
        fromDate: '2025-04-01',
        toDate: '2025-03-31',
      }),
    ).toBeNull()
    expect(parseTransactionFilterQuery({ fromDate: '2025-02-30' })).toBeNull()
    expect(
      parseTransactionFilterQuery({
        fromDate: ['2025-03-01', '2025-03-02'],
      }),
    ).toBeNull()
  })

  it('omits inactive filters', () => {
    expect(transactionFilterQuery(emptyTransactionAdvancedFilters())).toEqual({})
  })

  it('preserves the leading caret and serializes uncategorized-only', () => {
    expect(
      transactionFilterQuery({
        ...emptyTransactionAdvancedFilters(),
        category: '^Home:Utilities',
        uncategorizedOnly: true,
      }),
    ).toEqual({
      category: '^Home:Utilities',
      uncategorizedOnly: 'true',
    })
  })

  it('rejects invalid uncategorized values and accepts valid booleans', () => {
    expect(parseTransactionFilterQuery({ uncategorizedOnly: 'yes' })).toBeNull()
    expect(parseTransactionFilterQuery({ uncategorizedOnly: 'true' })?.uncategorizedOnly).toBe(true)
    expect(parseTransactionFilterQuery({ uncategorizedOnly: 'false' })?.uncategorizedOnly).toBe(
      false,
    )
  })
})
