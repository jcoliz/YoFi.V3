/** Defines the depth choices offered by report display controls. */
export const MAX_REPORT_DISPLAY_DEPTH = 4

/** Report period granularity available in the display controls. */
export type ReportPeriodMode = 'annual' | 'months' | 'multiYear'

/** Ordered period values serialized by the API and preference store. */
export const REPORT_PERIOD_MODES = ['annual', 'months', 'multiYear'] as const

/** Returns whether a report display depth is an integer within the offered range. */
export function isSupportedReportDisplayDepth(value: number): boolean {
  return Number.isInteger(value) && value >= 1 && value <= MAX_REPORT_DISPLAY_DEPTH
}

/** Validates a report period mode. */
export function isReportPeriodMode(value: unknown): value is ReportPeriodMode {
  return typeof value === 'string' && (REPORT_PERIOD_MODES as readonly string[]).includes(value)
}

/**
 * Expands sparse discovered years to every integer year within the discovered horizon.
 * Results remain descending so both selectors and range controls share one stable order.
 */
export function buildReportRangeYearOptions(years: readonly number[]): number[] {
  if (years.length === 0) return []
  const validYears = years.filter((year) => Number.isInteger(year) && year >= 1 && year <= 9999)
  if (validYears.length === 0) return []
  const start = Math.min(...validYears)
  const end = Math.max(...validYears)
  return Array.from({ length: end - start + 1 }, (_, index) => end - index)
}
