import { describe, expect, it } from 'vitest'
import { ReportResultDto } from '~/utils/apiclient'
import { buildReportDrilldownHref } from '~/utils/reportDrilldown'

function makeReport(overrides: Record<string, unknown> = {}) {
  return ReportResultDto.fromJS({
    id: 'income-detail',
    name: 'Income Detail',
    categoryRoot: 'Income',
    year: 2025,
    displayDepth: 2,
    hasMonthColumns: true,
    rows: [],
    totals: { annualTotal: 0, monthlyAmounts: Array(12).fill(0) },
    transactionCategoryFilter: '^Income',
    ...overrides,
  })
}

describe('report drilldown URLs', () => {
  it('builds inclusive annual category links', () => {
    const href = buildReportDrilldownHref(makeReport(), { categoryPath: 'Income:Salary' })

    expect(href).toBe(
      '/transactions?fromDate=2025-01-01&toDate=2025-12-31&category=%5EIncome%3ASalary',
    )
  })

  it('builds monthly links with inclusive calendar boundaries', () => {
    const march = buildReportDrilldownHref(makeReport(), {
      categoryPath: 'Home:Utilities',
      month: 3,
    })
    const februaryLeapYear = buildReportDrilldownHref(makeReport({ year: 2024 }), {
      month: 2,
    })

    expect(march).toBe(
      '/transactions?fromDate=2025-03-01&toDate=2025-03-31&category=%5EHome%3AUtilities',
    )
    expect(februaryLeapYear).toBe(
      '/transactions?fromDate=2024-02-01&toDate=2024-02-29&category=%5EIncome',
    )
  })

  it('uses the report-wide filter for total links', () => {
    expect(buildReportDrilldownHref(makeReport({ transactionCategoryFilter: 'Expenses' }))).toBe(
      '/transactions?fromDate=2025-01-01&toDate=2025-12-31&category=Expenses',
    )
  })

  it('uses uncategorized-only for synthetic rows', () => {
    expect(buildReportDrilldownHref(makeReport(), { uncategorized: true, month: 4 })).toBe(
      '/transactions?fromDate=2025-04-01&toDate=2025-04-30&uncategorizedOnly=true',
    )
  })

  it.each([0, 13, 1.5])('rejects month %s outside 1-12 or a non-integer', (month) => {
    expect(() => buildReportDrilldownHref(makeReport(), { month })).toThrow(
      'Report month must be an integer from 1 through 12.',
    )
  })
})
