import { ReportPeriodMode, type ReportResultDto } from '~/utils/apiclient'

/** A chart-independent presentation model for one report. */
export type ReportChartType = 'line' | 'bar' | 'doughnut'

/** One named chart series or aggregate entry. */
export interface ReportChartEntry {
  label: string
  color: string
  values: number[]
}

/** Data and chart type used to render a report visualization. */
export interface ReportChartModel {
  type: ReportChartType
  labels: string[]
  entries: ReportChartEntry[]
  invertValues: boolean
}

/** Palette for the first six table-ordered chart entries. */
export const REPORT_CHART_COLORS = [
  '#540D6E',
  '#EE4266',
  '#FFD23F',
  '#875D5A',
  '#FFD3DA',
  '#8EE3EF',
] as const

/** Palette color for the aggregate remainder entry. */
export const REPORT_CHART_OTHERS_COLOR = '#7A918D'

const MONTH_LABELS = [
  'Jan',
  'Feb',
  'Mar',
  'Apr',
  'May',
  'Jun',
  'Jul',
  'Aug',
  'Sep',
  'Oct',
  'Nov',
  'Dec',
]

/**
 * Transforms period-aware report rows into a small, library-neutral chart model.
 */
export function buildReportChartModel(report: ReportResultDto): ReportChartModel | undefined {
  const periodMode = report.periodMode
  const topLevelRows = (report.rows ?? []).filter((row) => row.depth === 1)
  const entries: ReportChartEntry[] = []

  for (const row of topLevelRows) {
    const values = resolveRowValues(
      report,
      row.categoryName ?? 'Category',
      row.monthlyAmounts,
      row.yearlyAmounts,
      row.annualTotal,
    )

    if (values.every((value) => value === 0)) continue

    entries.push({
      label: row.categoryName ?? 'Category',
      color: '',
      values,
    })
  }

  if (!entries.length) return undefined

  const namedEntries = entries.slice(0, 6)
  const remainder = entries.slice(6)
  if (remainder.length) {
    const remainderValues = getPointwiseSum(remainder, getSeriesLength(report, periodMode))
    if (!remainderValues.every((value) => value === 0)) {
      namedEntries.push({
        label: 'Others',
        color: REPORT_CHART_OTHERS_COLOR,
        values: remainderValues,
      })
    }
  }

  namedEntries.forEach((entry, index) => {
    entry.color =
      entry.label === 'Others'
        ? REPORT_CHART_OTHERS_COLOR
        : (REPORT_CHART_COLORS[index] ?? REPORT_CHART_OTHERS_COLOR)
  })

  if (periodMode === ReportPeriodMode.Months) {
    return {
      type: 'line',
      labels: MONTH_LABELS,
      entries: namedEntries,
      invertValues: report.invertChartValues ?? false,
    }
  }

  if (periodMode === ReportPeriodMode.MultiYear) {
    return {
      type: 'line',
      labels: (report.yearColumns ?? []).map((year) => String(year)),
      entries: namedEntries,
      invertValues: report.invertChartValues ?? false,
    }
  }

  const hasPositive = namedEntries.some((entry) => entry.values.some((value) => value > 0))
  const hasNegative = namedEntries.some((entry) => entry.values.some((value) => value < 0))

  return {
    type: hasPositive && hasNegative ? 'bar' : 'doughnut',
    labels: namedEntries.map((entry) => entry.label),
    entries: namedEntries,
    invertValues: report.invertChartValues ?? false,
  }
}

function resolveRowValues(
  report: ReportResultDto,
  categoryName: string,
  monthlyAmounts: number[] | undefined,
  yearlyAmounts: number[] | undefined,
  annualTotal: number | undefined,
): number[] {
  if (report.periodMode === ReportPeriodMode.Months) {
    if (!Array.isArray(monthlyAmounts) || monthlyAmounts.length !== 12) {
      throw new Error(
        `Report '${report.id ?? report.name ?? 'unknown'}' category '${categoryName}' has an invalid monthly amount vector.`,
      )
    }
    return [...monthlyAmounts]
  }

  if (report.periodMode === ReportPeriodMode.MultiYear) {
    const yearCount = report.yearColumns?.length
    if (!yearCount || !Array.isArray(yearlyAmounts) || yearlyAmounts.length !== yearCount) {
      throw new Error(
        `Report '${report.id ?? report.name ?? 'unknown'}' category '${categoryName}' has an invalid yearly amount vector.`,
      )
    }
    return [...yearlyAmounts]
  }

  if (typeof annualTotal !== 'number') {
    throw new Error(
      `Report '${report.id ?? report.name ?? 'unknown'}' category '${categoryName}' has no annual total.`,
    )
  }
  return [annualTotal]
}

function getSeriesLength(
  report: ReportResultDto,
  periodMode: ReportPeriodMode | undefined,
): number {
  if (periodMode === ReportPeriodMode.Months) return 12
  if (periodMode === ReportPeriodMode.MultiYear) return report.yearColumns?.length ?? 0
  return 1
}

function getPointwiseSum(entries: ReportChartEntry[], length: number): number[] {
  const sums = Array.from({ length }, () => 0)
  for (const entry of entries) {
    for (let index = 0; index < length; index++) {
      sums[index] = (sums[index] ?? 0) + (entry.values[index] ?? 0)
    }
  }
  return sums
}
