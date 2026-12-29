import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { defineComponent, h, nextTick } from 'vue'
import { createPinia, setActivePinia } from 'pinia'
import SummaryPage from '~/pages/reports/index.vue'
import ReportsSummary from '~/components/reports/Summary.vue'
import ReportsSummarySection from '~/components/reports/SummarySection.vue'
import ReportsTable from '~/components/reports/Table.vue'
import ReportsSelectionControls from '~/components/reports/SelectionControls.vue'
import {
  ReportDefinitionDto,
  ReportResultDto,
  ReportRowDto,
  ReportSummarySectionDto,
  ReportTotalsDto,
  ReportSummaryResultDto,
  TenantRoleResultDto,
  type ReportsClient,
} from '~/utils/apiclient'
import { useUserPreferencesStore } from '~/stores/userPreferences'
import { provideReportContext } from '~/composables/useReportContext'

enableAutoUnmount(afterEach)
afterEach(() => vi.restoreAllMocks())
vi.stubGlobal('definePageMeta', vi.fn())

const route = {
  path: '/reports',
  params: {} as Record<string, string>,
  query: {} as Record<string, string>,
}
const replace = vi.fn(async (to: { path: string; query?: Record<string, string> }) => {
  route.path = to.path
  route.params = to.path.startsWith('/reports/') ? { key: to.path.slice('/reports/'.length) } : {}
  route.query = { ...to.query }
})
vi.stubGlobal('useRoute', () => route)
vi.stubGlobal('useRouter', () => ({ replace }))

const getSummary = vi.fn()
const getReport = vi.fn()
const getAvailableReports = vi.fn()
const getAvailableYears = vi.fn()
vi.stubGlobal(
  'useApiClient',
  () =>
    ({
      getSummary,
      getReport,
      getAvailableReports,
      getAvailableYears,
    }) as unknown as ReportsClient,
)

function makeSection(
  id: string,
  name: string,
  detailReportId?: string,
  isCalculated = false,
): ReportSummarySectionDto {
  return ReportSummarySectionDto.fromJS({
    id,
    name,
    detailReportId,
    isCalculated,
    percentageLabel: isCalculated ? '% of Income' : '% Total',
    report: ReportResultDto.fromJS({
      id,
      name,
      categoryHeader: isCalculated ? name : name,
      categoryRoot: undefined,
      year: 2040,
      displayDepth: 1,
      hasMonthColumns: false,
      rows: [
        ReportRowDto.fromJS({
          categoryPath: name,
          categoryName: name,
          depth: 1,
          isSubtotal: false,
          monthlyAmounts: undefined,
          annualTotal: 100,
          percentage: 1,
        }),
      ],
      totals: ReportTotalsDto.fromJS({
        monthlyAmounts: undefined,
        annualTotal: 100,
        percentage: 1,
      }),
      transactionCategoryFilter: detailReportId ? `^${name}` : undefined,
    }),
  })
}

function makeSummary() {
  return ReportSummaryResultDto.fromJS({
    year: 2040,
    leftSections: [
      makeSection('income', 'Income', 'income-detail'),
      makeSection('taxes', 'Taxes', 'taxes-detail'),
      makeSection('net-income', 'Net Income', undefined, true),
    ],
    rightSections: [
      makeSection('expenses', 'Expenses', 'expenses-detail'),
      makeSection('savings', 'Savings', 'savings-detail'),
      makeSection('net-savings', 'Net Savings', undefined, true),
    ],
  })
}

const NuxtLinkStub = {
  inheritAttrs: false,
  props: ['to'],
  template: '<a v-bind="$attrs" :href="to"><slot /></a>',
}

beforeEach(() => {
  vi.restoreAllMocks()
  setActivePinia(createPinia())
  localStorage.clear()
  route.path = '/reports'
  route.params = {}
  route.query = {}
  replace.mockClear()
  getSummary.mockReset().mockResolvedValue(makeSummary())
  getReport.mockReset()
  getAvailableReports.mockReset()
  getAvailableYears.mockReset()
})

describe('Report summary components', () => {
  it('does not mount report chart visualization for financial summary sections', () => {
    const wrapper = mount(ReportsSummary, {
      props: { summary: makeSummary() },
      global: {
        components: {
          ReportsSummarySection,
          NuxtLink: NuxtLinkStub,
          ReportsTable,
        },
      },
    })

    expect(wrapper.find('[data-test-id="report-visualization"]').exists()).toBe(false)
    expect(wrapper.find('[data-test-id="report-chart"]').exists()).toBe(false)
  })

  it('places sections in the required left and right order', () => {
    const wrapper = mount(ReportsSummary, {
      props: { summary: makeSummary() },
      global: {
        components: {
          ReportsSummarySection,
          NuxtLink: NuxtLinkStub,
          ReportsTable,
        },
      },
    })

    expect(
      wrapper
        .find('[data-test-id="left-column"]')
        .findAll('section')
        .map((section) => section.attributes('data-test-id')),
    ).toEqual(['income', 'taxes', 'net-income'])
    expect(
      wrapper
        .find('[data-test-id="right-column"]')
        .findAll('section')
        .map((section) => section.attributes('data-test-id')),
    ).toEqual(['expenses', 'savings', 'net-savings'])
  })

  it('links report-backed sections to the matching detail report', async () => {
    const summary = makeSummary()
    const wrapper = mount(ReportsSummary, {
      props: { summary },
      global: {
        components: {
          NuxtLink: NuxtLinkStub,
          ReportsSummarySection,
          ReportsTable: {
            props: ['report'],
            template: '<div data-test-id="report-table" />',
          },
        },
      },
    })
    await nextTick()

    const income = wrapper.find('[data-test-id="income"]')
    expect(income.find('[data-test-id="details"]').attributes('href')).toBe(
      '/reports/income-detail?year=2040',
    )
    expect(wrapper.find('[data-test-id="net-income"] [data-test-id="details"]').exists()).toBe(
      false,
    )
  })
})

describe('Report route shell behavior', () => {
  it('requests one summary for the restored workspace year', async () => {
    const store = useUserPreferencesStore()
    store.currentTenant = new TenantRoleResultDto({ key: 'tenant-1' })
    store.updateReportSettings('tenant-1', { year: 2035 })
    const definitions: ReportDefinitionDto[] = [
      ReportDefinitionDto.fromJS({
        id: 'income',
        name: 'Income',
        defaultDepth: 1,
        hasMonthColumns: false,
        includesUncategorized: false,
      }),
    ]

    const Shell = defineComponent({
      setup() {
        const context = provideReportContext()
        context.definitions.value = definitions
        context.years.value = [2035]
        context.selectedYear.value = 2035
        context.ready.value = true
        return () => h(SummaryPage)
      },
    })

    mount(Shell, {
      global: {
        components: {
          BaseSpinner: { template: '<span />' },
          ErrorDisplay: { props: ['show'], template: '<div v-if="show" />' },
          ReportsSummary: { template: '<div />' },
        },
      },
    })
    await flushPromises()

    expect(getSummary).toHaveBeenCalledWith(2035, 'tenant-1')
  })

  it('shares year changes with regular reports', async () => {
    const store = useUserPreferencesStore()
    store.currentTenant = new TenantRoleResultDto({ key: 'tenant-1' })
    const definitions: ReportDefinitionDto[] = [
      ReportDefinitionDto.fromJS({
        id: 'income',
        name: 'Income',
        defaultDepth: 1,
        hasMonthColumns: false,
        includesUncategorized: false,
      }),
    ]

    const Shell = defineComponent({
      setup() {
        const context = provideReportContext()
        context.definitions.value = definitions
        context.years.value = [2040, 2035]
        context.selectedYear.value = 2040
        context.ready.value = true
        return () =>
          h(ReportsSelectionControls, {
            definitions,
            years: [2040, 2035],
            selectedReportId: '',
            selectedYear: context.selectedYear.value,
            'onUpdate:selectedYear': (year: number) => context.selectYear(year),
          })
      },
    })
    const wrapper = mount(Shell)
    await wrapper.find('[data-test-id="report-year-selector"]').setValue('2035')
    await flushPromises()

    expect(store.getReportSettings('tenant-1')).toEqual({ year: 2035 })
    expect(replace).toHaveBeenCalledWith({
      path: '/reports',
      query: { year: '2035' },
    })
  })

  it('uses the detail route parameter before saved report preferences', async () => {
    const store = useUserPreferencesStore()
    store.currentTenant = new TenantRoleResultDto({ key: 'tenant-1' })
    store.setSelectedReportId('tenant-1', 'expenses-detail')
    route.params = { key: 'income-detail' }
    route.query = { year: '2035' }

    const Shell = defineComponent({
      setup() {
        const context = provideReportContext()
        context.definitions.value = [
          ReportDefinitionDto.fromJS({
            id: 'income-detail',
            name: 'Income Detail',
            defaultDepth: 2,
            hasMonthColumns: true,
            includesUncategorized: false,
          }),
        ]
        context.years.value = [2035]
        context.selectedYear.value = 2035
        context.ready.value = true
        return () =>
          h(ReportsSelectionControls, {
            definitions: context.definitions.value,
            years: context.years.value,
            selectedReportId: 'income-detail',
            selectedYear: 2035,
            'onUpdate:selectedReportId': (id: string) => context.selectReport(id || null),
            'onUpdate:selectedYear': (year: number) => context.selectYear(year),
          })
      },
    })

    const wrapper = mount(Shell)
    expect(wrapper.find<HTMLSelectElement>('[data-test-id="report-selector"]').element.value).toBe(
      'income-detail',
    )
  })

  it('uses a valid detail year query before saved preferences', async () => {
    const store = useUserPreferencesStore()
    store.currentTenant = new TenantRoleResultDto({ key: 'tenant-1' })
    store.updateReportSettings('tenant-1', { year: 2040 })
    route.params = { key: 'income-detail' }
    route.query = { year: '2035' }

    const Shell = defineComponent({
      setup() {
        const context = provideReportContext()
        context.definitions.value = [
          ReportDefinitionDto.fromJS({
            id: 'income-detail',
            name: 'Income Detail',
            defaultDepth: 2,
            hasMonthColumns: true,
            includesUncategorized: false,
          }),
        ]
        context.years.value = [2040, 2035]
        context.selectedYear.value = 2035
        context.ready.value = true
        return () =>
          h(ReportsSelectionControls, {
            definitions: context.definitions.value,
            years: context.years.value,
            selectedReportId: 'income-detail',
            selectedYear: context.selectedYear.value,
          })
      },
    })

    const wrapper = mount(Shell)
    expect(
      wrapper.find<HTMLSelectElement>('[data-test-id="report-year-selector"]').element.value,
    ).toBe('2035')
  })

  it('keeps global selectors in the Reports shell', async () => {
    const Shell = defineComponent({
      setup() {
        const context = provideReportContext()
        context.definitions.value = [
          ReportDefinitionDto.fromJS({
            id: 'income-detail',
            name: 'Income Detail',
            defaultDepth: 2,
            hasMonthColumns: true,
            includesUncategorized: false,
          }),
        ]
        context.years.value = [2040]
        context.selectedYear.value = 2040
        context.ready.value = true
        return () =>
          h(ReportsSelectionControls, {
            definitions: context.definitions.value,
            years: context.years.value,
            selectedReportId: '',
            selectedYear: 2040,
            'onUpdate:selectedReportId': (id: string) => context.selectReport(id || null),
            'onUpdate:selectedYear': (year: number) => context.selectYear(year),
          })
      },
    })

    const wrapper = mount(Shell)
    expect(wrapper.find('[data-test-id="report-selector"]').exists()).toBe(true)
    expect(wrapper.find('[data-test-id="report-year-selector"]').exists()).toBe(true)
  })

  it('shows summary errors and retries the same request', async () => {
    getSummary.mockRejectedValueOnce(new Error('Unavailable'))
    const store = useUserPreferencesStore()
    store.currentTenant = new TenantRoleResultDto({ key: 'tenant-1' })

    const Shell = defineComponent({
      setup() {
        const context = provideReportContext()
        context.selectedYear.value = 2035
        context.ready.value = true
        return () => h(SummaryPage)
      },
    })
    const wrapper = mount(Shell, {
      global: {
        components: {
          BaseSpinner: { template: '<span />' },
          ErrorDisplay: {
            props: ['show', 'problem'],
            template:
              '<div v-if="show" role="alert">{{ problem?.title }} {{ problem?.detail }}</div>',
          },
          ReportsSummary: { template: '<div />' },
        },
      },
    })
    await flushPromises()

    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
    getSummary.mockResolvedValueOnce(makeSummary())
    await wrapper.find('[data-test-id="retry"]').trigger('click')
    await flushPromises()
    expect(getSummary).toHaveBeenLastCalledWith(2035, 'tenant-1')
  })
})
