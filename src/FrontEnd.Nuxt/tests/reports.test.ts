import { afterEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, mount } from '@vue/test-utils'
import ReportsTable from '~/components/reports/Table.vue'
import { ReportResultDto } from '~/utils/apiclient'

enableAutoUnmount(afterEach)
afterEach(() => vi.restoreAllMocks())

function makeReport(id = 'income', detail = false, year = 2040) {
  return ReportResultDto.fromJS({
    id,
    name: detail ? 'Expenses Detail' : 'Income',
    categoryRoot: detail ? null : 'Income',
    year,
    displayDepth: detail ? 2 : 1,
    hasMonthColumns: detail,
    rows: [
      {
        categoryPath: 'Home',
        categoryName: 'Home',
        depth: 1,
        isSubtotal: detail,
        annualTotal: 100,
        percentage: 1,
        monthlyAmounts: Array(12).fill(100 / 12),
      },
      ...(detail
        ? [
            {
              categoryPath: 'Home:Utilities',
              categoryName: 'Utilities',
              depth: 2,
              isSubtotal: false,
              annualTotal: 25,
              percentage: 0.25,
              monthlyAmounts: Array(12).fill(25 / 12),
            },
          ]
        : []),
    ],
    totals: { annualTotal: 100, monthlyAmounts: Array(12).fill(100 / 12) },
  })
}

describe('Reports table', () => {
  it('renders fractional payload amounts and percentages as whole numbers', () => {
    const report = makeReport('income', false)
    report.rows![0]!.annualTotal = 120.49
    report.rows![0]!.monthlyAmounts = Array(12).fill(10.49)
    report.rows![0]!.percentage = 0.7833
    report.totals!.annualTotal = 120.49
    report.totals!.monthlyAmounts = Array(12).fill(10.49)
    report.totals!.percentage = 0.7833

    const wrapper = mount(ReportsTable, {
      props: {
        report,
        drilldownEnabled: false,
      },
    })

    const tableText = wrapper.find('[data-test-id="report-table"]').text()
    expect(tableText).not.toContain('.49')
    expect(wrapper.find('[data-test-id="report-grand-total"]').text()).toBe('$120')
    expect(wrapper.find('[data-test-id="report-grand-percentage"]').text()).toBe('78%')
  })

  it('renders report footer percentages from response metadata', () => {
    const calculated = makeReport('net-income', false)
    calculated.categoryHeader = 'Net Income'
    calculated.totals!.percentage = 0.7833

    const wrapper = mount(ReportsTable, {
      props: {
        report: calculated,
        percentageLabel: '% of Income',
        totalLabel: 'Total',
        drilldownEnabled: false,
      },
    })

    expect(wrapper.find('[data-test-id="report-grand-percentage-drilldown"]').exists()).toBe(false)
    expect(wrapper.find('[data-test-id="report-table"] tfoot').text()).toContain('78%')

    calculated.totals!.percentage = null as unknown as number
    const zeroDenominator = mount(ReportsTable, {
      props: {
        report: calculated,
        percentageLabel: '% of Income',
        totalLabel: 'Total',
        drilldownEnabled: false,
      },
    })
    expect(zeroDenominator.find('[data-test-id="report-table"] tfoot').text()).toContain('\u2014')
  })

  it('renders calculated tables without transaction drill-down links', () => {
    const calculated = makeReport('net-savings', false)
    calculated.categoryHeader = 'Net Savings'
    calculated.totals!.percentage = 0.4678

    const wrapper = mount(ReportsTable, {
      props: {
        report: calculated,
        percentageLabel: '% of Net Income',
        totalLabel: 'Total',
        drilldownEnabled: false,
      },
    })

    expect(wrapper.findAll('[data-test-id="report-row-drilldown"]')).toHaveLength(0)
    expect(wrapper.findAll('[data-test-id="report-month-heading-drilldown"]')).toHaveLength(0)
    expect(wrapper.findAll('[data-test-id="report-grand-total-drilldown"]')).toHaveLength(0)
    expect(wrapper.find('[data-test-id="report-table"] thead').text()).toContain('Net Savings')
    expect(wrapper.find('[data-test-id="report-table"] thead').text()).toContain('% of Net Income')
    expect(wrapper.find('[data-test-id="report-table"] tfoot').text()).toContain('Total')
  })

  it('uses the Expenses category heading', () => {
    const expenseDetail = makeReport('expenses-detail', true)
    expenseDetail.categoryRoot = null as unknown as string
    expenseDetail.categoryHeader = 'Expenses'

    const detailWrapper = mount(ReportsTable, { props: { report: expenseDetail } })
    expect(detailWrapper.find('thead th').text()).toBe('Expenses')

    const summaryExpense = makeReport('expenses', false)
    summaryExpense.categoryRoot = null as unknown as string
    summaryExpense.categoryHeader = 'Expenses'
    const summaryWrapper = mount(ReportsTable, { props: { report: summaryExpense } })
    expect(summaryWrapper.find('thead th').text()).toBe('Expenses')
  })

  it.each([
    ['Taxes', 'Taxes'],
    ['Transfer', 'Transfer'],
    [null, 'Category'],
    [undefined, 'Category'],
  ])('uses category root %s as the header with a fallback for no root', (root, header) => {
    const report = makeReport()
    report.categoryRoot = root ?? undefined
    const wrapper = mount(ReportsTable, { props: { report } })

    expect(wrapper.find('thead th').text()).toBe(header)
    expect(wrapper.find('caption').text()).toContain('Income')
  })

  it('shows annual report content without month columns', () => {
    const report = makeReport()
    report.rows![0]!.annualTotal = -25
    report.rows![0]!.percentage = -0.25
    const wrapper = mount(ReportsTable, { props: { report } })

    const table = wrapper.find('[data-test-id="report-table"]')
    expect(table.text()).toContain('Income')
    expect(table.text()).not.toContain('January')
    expect(wrapper.find('[data-test-id="report-row"]').text()).toContain('Home')
    expect(wrapper.find('[data-test-id="report-row"]').text()).toContain('25')
  })

  it('shows monthly report content and preserves parent-child row order', () => {
    const wrapper = mount(ReportsTable, {
      props: { report: makeReport('expenses-detail', true) },
    })
    const headers = wrapper.findAll('thead th').map((header) => header.text())
    expect(headers).toContain('January')
    expect(headers).toContain('December')
    const rows = wrapper.findAll('[data-test-id="report-row"]')
    expect(rows).toHaveLength(2)
    expect(rows[0]!.text()).toContain('Home')
    expect(rows[1]!.text()).toContain('Utilities')
  })

  it.each([
    ['Income:401k Match', '401k Match'],
    ['Income:Salary', 'Salary'],
    ['Income:Salary:Primary', 'Primary'],
    ['Uncategorized', 'Uncategorized'],
    ['Income:Salary', 'Backend-supplied label'],
  ])('renders the backend category name for %s without changing its full path', (path, label) => {
    const report = makeReport()
    report.rows![0]!.categoryPath = path
    report.rows![0]!.categoryName = label
    const wrapper = mount(ReportsTable, { props: { report } })

    expect(wrapper.find('[data-test-id="report-row"] th').text()).toBe(label)
    expect(report.rows![0]!.categoryPath).toBe(path)
  })

  it('renders target-blank links for row, monthly, and total scopes', () => {
    const report = makeReport('expenses-detail', true, 2025)
    report.transactionCategoryFilter = 'Expenses'
    const wrapper = mount(ReportsTable, { props: { report } })

    const rowLink = wrapper.find('[data-test-id="report-row-drilldown"]')
    const monthLink = wrapper.find('[data-test-id="report-month-drilldown"]')
    const monthHeadingLink = wrapper.find('[data-test-id="report-month-heading-drilldown"]')

    expect(rowLink.attributes('target')).toBe('_blank')
    expect(rowLink.attributes('rel')).toBe('noopener')
    expect(rowLink.classes()).toContain('report-drilldown-link')
    expect(rowLink.attributes('href')).toContain('/transactions?')
    expect(monthLink.attributes('href')).toContain('fromDate=2025-01-01')
    expect(monthHeadingLink.attributes('href')).toContain('category=Expenses')
  })

  it('keeps zero-valued amounts drillable', () => {
    const report = makeReport('expenses-detail', true)
    report.rows![0]!.annualTotal = 0
    report.rows![0]!.monthlyAmounts = Array(12).fill(0)
    report.rows![0]!.percentage = 0
    const wrapper = mount(ReportsTable, { props: { report } })

    expect(wrapper.find('[data-test-id="report-row-total-drilldown"]').exists()).toBe(true)
    expect(wrapper.find('[data-test-id="report-row-percentage-drilldown"]').exists()).toBe(true)
    expect(wrapper.find('[data-test-id="report-month-drilldown"]').exists()).toBe(true)
  })

  it('leaves null report values as non-links', () => {
    const report = makeReport('expenses-detail', true)
    for (const row of report.rows ?? []) {
      row.percentage = null as unknown as number
    }
    report.rows![0]!.monthlyAmounts![0] = undefined as unknown as number
    const wrapper = mount(ReportsTable, { props: { report } })

    const firstRow = wrapper.findAll('[data-test-id="report-row"]')[0]
    expect(firstRow!.find('[data-test-id="report-row-percentage-drilldown"]').exists()).toBe(false)
    expect(wrapper.findAll('[data-test-id="report-month-drilldown"]')).toHaveLength(23)
  })

  it('does not render drill links in the no-data state', () => {
    const report = makeReport('empty', false)
    report.rows = []
    const wrapper = mount(ReportsTable, { props: { report } })

    expect(wrapper.findAll('[data-test-id="report-row-drilldown"]')).toHaveLength(0)
    expect(wrapper.findAll('[data-test-id="report-month-drilldown"]')).toHaveLength(0)
  })

  it('uses explicit footer totals instead of adding overlapping parent and child rows', () => {
    const wrapper = mount(ReportsTable, { props: { report: makeReport('expenses-detail', true) } })
    const footer = wrapper.find('tfoot')
    expect(footer.text()).toContain('Grand total')
    expect(footer.text()).toContain('100')
    expect(footer.text()).not.toContain('125')
  })

  it.each([false, true])(
    'shows the empty state without manufacturing category rows (months: %s)',
    (detail) => {
      const report = makeReport('empty', detail)
      report.rows = []
      const wrapper = mount(ReportsTable, { props: { report } })
      expect(wrapper.findAll('[data-test-id="report-row"]')).toHaveLength(0)
      expect(wrapper.find('[data-test-id="report-table"]').text()).toContain('No data')
    },
  )
})
