import { h } from 'vue'
import { mount } from '@vue/test-utils'
import { describe, expect, it, vi } from 'vitest'
import ChartComponent from '~/components/reports/Chart.vue'
import { ReportPeriodMode, ReportResultDto, ReportRowDto, ReportTotalsDto } from '~/utils/apiclient'
import {
  REPORT_CHART_COLORS,
  REPORT_CHART_OTHERS_COLOR,
  buildReportChartModel,
} from '~/utils/reportChart'

vi.mock('vue-chartjs', () => ({
  Line: {
    props: ['data', 'options'],
    setup(props: { data: unknown; options: Record<string, unknown> }) {
      return () =>
        h('div', {
          'data-test-id': 'line-chart',
          'data-has-data': String(Boolean(props.data)),
          'data-has-options': String(Boolean(props.options)),
          'data-has-click': String(Boolean(props.options.onClick)),
        })
    },
  },
  Bar: {
    props: ['data', 'options'],
    setup(props: { data: unknown; options: Record<string, unknown> }) {
      return () =>
        h('div', {
          'data-test-id': 'bar-chart',
          'data-has-data': String(Boolean(props.data)),
          'data-has-options': String(Boolean(props.options)),
          'data-has-click': String(Boolean(props.options.onClick)),
        })
    },
  },
  Doughnut: {
    props: ['data', 'options'],
    setup(props: { data: unknown; options: Record<string, unknown> }) {
      const options = props.options as {
        plugins?: {
          tooltip?: {
            callbacks?: {
              label?: (context: Record<string, unknown>) => string
            }
          }
        }
      }
      const tooltipLabel = options.plugins?.tooltip?.callbacks?.label?.({
        dataset: {},
        dataIndex: 0,
        parsed: { y: -40 },
      })
      return () =>
        h('div', {
          'data-test-id': 'doughnut-chart',
          'data-has-data': String(Boolean(props.data)),
          'data-has-options': String(Boolean(props.options)),
          'data-has-click': String(Boolean(props.options.onClick)),
          'data-tooltip-label': tooltipLabel,
        })
    },
  },
}))

function makeRow(categoryName: string, values: number[], depth = 1, categoryPath = categoryName) {
  return ReportRowDto.fromJS({
    categoryPath,
    categoryName,
    depth,
    isSubtotal: depth === 1,
    monthlyAmounts: values.length === 12 ? values : undefined,
    yearlyAmounts: values.length > 1 && values.length !== 12 ? values : undefined,
    annualTotal: values.length === 1 ? values[0] : values.reduce((sum, value) => sum + value, 0),
    percentage: null,
  })
}

function makeReport(overrides: Record<string, unknown> = {}) {
  return ReportResultDto.fromJS({
    id: 'expenses',
    name: 'Expenses',
    categoryRoot: null,
    categoryHeader: 'Expenses',
    year: 2025,
    displayDepth: 1,
    hasMonthColumns: false,
    rows: [],
    totals: ReportTotalsDto.fromJS({ annualTotal: 0 }),
    periodMode: ReportPeriodMode.Annual,
    invertChartValues: false,
    ...overrides,
  })
}

describe('report chart model', () => {
  it('builds a doughnut model for same-sign annual rows and preserves signed values', () => {
    const report = makeReport({
      rows: [makeRow('Home', [-40]), makeRow('Food', [-60])],
    })

    const model = buildReportChartModel(report)

    expect(model?.type).toBe('doughnut')
    expect(model?.labels).toEqual(['Home', 'Food'])
    expect(model?.entries.map((entry) => entry.values)).toEqual([[-40], [-60]])
  })

  it('selects a bar model for mixed-sign annual rows', () => {
    const report = makeReport({
      rows: [makeRow('Income', [100]), makeRow('Expenses', [-40])],
    })

    const model = buildReportChartModel(report)

    expect(model?.type).toBe('bar')
  })

  it('selects only depth-one rows even when detail rows have larger totals', () => {
    const report = makeReport({
      displayDepth: 2,
      rows: [makeRow('Home', [-100]), makeRow('Utilities', [-75], 2, 'Home:Utilities')],
    })

    const model = buildReportChartModel(report)

    expect(model?.labels).toEqual(['Home'])
  })

  it('groups rows after the sixth into a point-wise monthly Others series', () => {
    const rows = Array.from({ length: 8 }, (_, index) =>
      makeRow(
        `Category ${index + 1}`,
        Array.from({ length: 12 }, (__, month) => (index + 1) * (month + 1)),
      ),
    )
    const report = makeReport({
      periodMode: ReportPeriodMode.Months,
      hasMonthColumns: true,
      rows,
    })

    const model = buildReportChartModel(report)
    const others = model?.entries.at(-1)

    expect(model?.entries).toHaveLength(7)
    expect(others?.label).toBe('Others')
    expect(others?.color).toBe(REPORT_CHART_OTHERS_COLOR)
    expect(others?.values[0]).toBe(15)
  })

  it('groups rows after the sixth into a point-wise multi-year Others series', () => {
    const rows = Array.from({ length: 8 }, (_, index) =>
      makeRow(`Category ${index + 1}`, [index + 1, (index + 1) * 2]),
    )
    const report = makeReport({
      periodMode: ReportPeriodMode.MultiYear,
      yearColumns: [2024, 2025],
      rows,
    })

    const model = buildReportChartModel(report)
    const others = model?.entries.at(-1)

    expect(model?.type).toBe('line')
    expect(model?.labels).toEqual(['2024', '2025'])
    expect(others?.label).toBe('Others')
    expect(others?.values).toEqual([15, 30])
  })

  it('uses report table category order and palette order', () => {
    const report = makeReport({
      rows: Array.from({ length: 6 }, (_, index) => makeRow(`Category ${index + 1}`, [-index - 1])),
    })

    const model = buildReportChartModel(report)

    expect(model?.labels).toEqual([
      'Category 1',
      'Category 2',
      'Category 3',
      'Category 4',
      'Category 5',
      'Category 6',
    ])
    expect(model?.entries.map((entry) => entry.color)).toEqual([...REPORT_CHART_COLORS])
  })

  it('omits all-zero complete series before assigning names and colors', () => {
    const report = makeReport({
      periodMode: ReportPeriodMode.Months,
      hasMonthColumns: true,
      rows: [makeRow('Zero', Array(12).fill(0)), makeRow('Housing', Array(12).fill(-10))],
    })

    const model = buildReportChartModel(report)

    expect(model?.labels).toEqual([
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
    ])
    expect(model?.entries.map((entry) => entry.label)).toEqual(['Housing'])
    expect(model?.entries[0]?.color).toBe(REPORT_CHART_COLORS[0])
  })

  it('returns undefined when every top-level series is zero', () => {
    const report = makeReport({
      rows: [makeRow('Zero', [0]), makeRow('Also Zero', [0])],
    })

    expect(buildReportChartModel(report)).toBeUndefined()
  })

  it.each([
    [
      ReportPeriodMode.Months,
      {
        monthlyAmounts: [1],
        yearlyAmounts: undefined,
      },
    ],
    [
      ReportPeriodMode.MultiYear,
      {
        monthlyAmounts: undefined,
        yearlyAmounts: [1],
      },
    ],
  ])('rejects missing or misaligned %s vectors', (periodMode, overrides) => {
    const report = makeReport({
      periodMode,
      yearColumns: periodMode === ReportPeriodMode.MultiYear ? [2024, 2025] : undefined,
      rows: [
        ReportRowDto.fromJS({
          categoryPath: 'Housing',
          categoryName: 'Housing',
          depth: 1,
          isSubtotal: false,
          annualTotal: 1,
          ...overrides,
        }),
      ],
    })

    expect(() => buildReportChartModel(report)).toThrow(/invalid (monthly|yearly) amount vector/)
  })

  it('preserves chart sign-inversion metadata for renderer geometry', () => {
    const report = makeReport({
      periodMode: ReportPeriodMode.Months,
      hasMonthColumns: true,
      invertChartValues: true,
      rows: [makeRow('Housing', Array(12).fill(-10))],
    })

    expect(buildReportChartModel(report)?.invertValues).toBe(true)
  })
})

describe('report chart renderer', () => {
  it.each([
    ['line', [makeRow('Housing', Array(12).fill(-10))], ReportPeriodMode.Months],
    ['bar', [makeRow('Income', [100]), makeRow('Expenses', [-40])], ReportPeriodMode.Annual],
    ['doughnut', [makeRow('Housing', [-40])], ReportPeriodMode.Annual],
  ] as const)('renders a %s chart with options and no click handler', (type, rows, periodMode) => {
    const report = makeReport({
      periodMode,
      hasMonthColumns: periodMode === ReportPeriodMode.Months,
      rows,
    })
    const model = buildReportChartModel(report)
    expect(model).toBeDefined()

    const wrapper = mount(ChartComponent, { props: { model: model! } })

    const chart = wrapper.find(`[data-test-id="${type}-chart"]`)
    expect(chart.exists()).toBe(true)
    expect(chart.attributes('data-has-click')).toBe('false')
    expect(wrapper.find('[data-test-id="report-chart"]').attributes('data-chart-type')).toBe(type)
  })

  it('formats original signed values in tooltip callbacks', () => {
    const model = buildReportChartModel(
      makeReport({
        rows: [makeRow('Housing', [-40])],
        invertChartValues: true,
      }),
    )
    expect(model).toBeDefined()

    const wrapper = mount(ChartComponent, { props: { model: model! } })
    const tooltipLabel = wrapper
      .find('[data-test-id="doughnut-chart"]')
      .attributes('data-tooltip-label')

    expect(tooltipLabel).toBe('Housing: -$40')
    expect(tooltipLabel).not.toContain('Report')
  })
})
