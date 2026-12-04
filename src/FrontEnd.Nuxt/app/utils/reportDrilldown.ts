/**
 * Builds transaction-page URLs for values shown in report rows, columns, cells, and totals.
 */
import type { ReportResultDto } from '~/utils/apiclient'

export interface ReportDrilldownScope {
  categoryPath?: string
  uncategorized?: boolean
  month?: number
}

function pad(value: number): string {
  return String(value).padStart(2, '0')
}

/**
 * Builds a relative Transactions URL preserving the selected report period and category scope.
 *
 * @param report Report result that supplies the calendar year and report-wide category filter.
 * @param scope Optional category, uncategorized, and 1-based month scope.
 * @returns A relative URL for opening the matching transactions in a new tab.
 */
export function buildReportDrilldownHref(
  report: ReportResultDto,
  scope: ReportDrilldownScope = {},
): string {
  const year = report.year
  if (!Number.isInteger(year) || year == null || year < 1 || year > 9999) {
    throw new Error('Report year must be an integer calendar year.')
  }

  let fromDate: string
  let toDate: string

  if (scope.month === undefined) {
    fromDate = `${year}-01-01`
    toDate = `${year}-12-31`
  } else {
    if (!Number.isInteger(scope.month) || scope.month < 1 || scope.month > 12) {
      throw new Error('Report month must be an integer from 1 through 12.')
    }
    fromDate = `${year}-${pad(scope.month)}-01`
    const lastDay = new Date(Date.UTC(year, scope.month, 0)).getUTCDate()
    toDate = `${year}-${pad(scope.month)}-${pad(lastDay)}`
  }

  const parameters = new URLSearchParams({ fromDate, toDate })

  if (scope.uncategorized) {
    parameters.set('uncategorizedOnly', 'true')
  } else if (scope.categoryPath) {
    parameters.set('category', `^${scope.categoryPath}`)
  } else if (report.transactionCategoryFilter) {
    parameters.set('category', report.transactionCategoryFilter)
  }

  return `/transactions?${parameters.toString()}`
}
