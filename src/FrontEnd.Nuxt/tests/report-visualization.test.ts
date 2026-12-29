import { h } from 'vue'
import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import Visualization from '~/components/reports/Visualization.vue'
import { ReportPeriodMode, ReportResultDto, ReportRowDto, ReportTotalsDto } from '~/utils/apiclient'

function makeReport(overrides: Record<string, unknown> = {}) {
  return ReportResultDto.fromJS({
    id: 'expenses',
    name: 'Expenses',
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

function makeRows(values: number[]) {
  return values.map((value, index) =>
    ReportRowDto.fromJS({
      categoryPath: `Category ${index + 1}`,
      categoryName: `Category ${index + 1}`,
      depth: 1,
      isSubtotal: false,
      annualTotal: value,
      monthlyAmounts: undefined,
      yearlyAmounts: undefined,
      percentage: null,
    }),
  )
}

const ReportsChartStub = {
  props: ['model'],
  setup(props: { model: { type: string } }) {
    return () =>
      h('div', {
        'data-test-id': 'report-chart',
        'data-chart-type': props.model.type,
      })
  },
}

const ReportsTableStub = {
  props: ['report'],
  setup(props: { report: ReportResultDto }) {
    return () =>
      h('div', {
        'data-test-id': 'report-table',
        'data-report-id': props.report.id,
      })
  },
}

describe('report visualization', () => {
  it('places an annual chart and table in one responsive visualization', () => {
    const report = makeReport({ rows: makeRows([-40, -60]) })
    const wrapper = mount(Visualization, {
      props: { report },
      global: {
        components: {
          ClientOnly: { template: '<slot />' },
          ReportsChart: ReportsChartStub,
          ReportsTable: ReportsTableStub,
        },
      },
    })

    expect(wrapper.find('[data-test-id="report-chart"]').attributes('data-chart-type')).toBe(
      'doughnut',
    )
    expect(wrapper.find('[data-test-id="report-table"]').exists()).toBe(true)
  })

  it('places a line chart before the table', () => {
    const report = makeReport({
      periodMode: ReportPeriodMode.Months,
      hasMonthColumns: true,
      rows: makeRows([0]).map((row) => {
        row.monthlyAmounts = Array(12).fill(-10)
        return row
      }),
    })
    const wrapper = mount(Visualization, {
      props: { report },
      global: {
        components: {
          ClientOnly: { template: '<slot />' },
          ReportsChart: ReportsChartStub,
          ReportsTable: ReportsTableStub,
        },
      },
    })

    expect(wrapper.find('[data-test-id="report-chart"]').attributes('data-chart-type')).toBe('line')
    expect(wrapper.find('[data-test-id="report-table"]').exists()).toBe(true)
  })

  it('renders only the table when the chart model is empty', () => {
    const report = makeReport({ rows: makeRows([0, 0]) })
    const wrapper = mount(Visualization, {
      props: { report },
      global: {
        components: {
          ClientOnly: { template: '<slot />' },
          ReportsChart: ReportsChartStub,
          ReportsTable: ReportsTableStub,
        },
      },
    })

    expect(wrapper.find('[data-test-id="report-chart"]').exists()).toBe(false)
    expect(wrapper.find('[data-test-id="report-table"]').exists()).toBe(true)
  })

  it('passes the unchanged ReportResultDto to ReportsTable', () => {
    const report = makeReport({ rows: makeRows([-40]) })
    const wrapper = mount(Visualization, {
      props: { report },
      global: {
        components: {
          ClientOnly: { template: '<slot />' },
          ReportsChart: ReportsChartStub,
          ReportsTable: ReportsTableStub,
        },
      },
    })

    expect(wrapper.find('[data-test-id="report-table"]').attributes('data-report-id')).toBe(
      'expenses',
    )
  })
})
