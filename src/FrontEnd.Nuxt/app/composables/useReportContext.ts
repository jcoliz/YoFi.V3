import type { InjectionKey, ComputedRef, Ref } from 'vue'
import { ReportsClient, type ReportDefinitionDto } from '~/utils/apiclient'
import { useUserPreferencesStore } from '~/stores/userPreferences'

/** Shared report catalog, workspace-year, period, and route state for nested Reports pages. */
export interface ReportContext {
  tenantKey: ComputedRef<string>
  definitions: Ref<ReportDefinitionDto[]>
  years: Ref<number[]>
  firstTransactionYear: Ref<number | undefined>
  lastTransactionYear: Ref<number | undefined>
  defaultYear: Ref<number | undefined>
  selectedYear: Ref<number | undefined>
  isMultiYear: Ref<boolean>
  ready: Ref<boolean>
  /** Counter changed when the compact report edit action is requested. */
  editRequest: Ref<number>
  /** Refreshes the tenant-scoped built-in and custom report catalog. */
  refreshCatalog: () => Promise<void>
  requestEditReport: () => void
  selectReport: (reportId: string | null) => Promise<void>
  selectYear: (year: number) => Promise<void>
}

const reportContextKey: InjectionKey<ReportContext> = Symbol('report-context')

/** Provides report catalog, workspace-year, period, route state, and catalog refresh. */
export function provideReportContext(): ReportContext {
  const preferences = useUserPreferencesStore()
  const route = useRoute()
  const router = useRouter()
  const tenantKey = computed(() => preferences.getCurrentTenantKey)
  const definitions = ref<ReportDefinitionDto[]>([])
  const years = ref<number[]>([])
  const firstTransactionYear = ref<number | undefined>()
  const lastTransactionYear = ref<number | undefined>()
  const defaultYear = ref<number | undefined>()
  const selectedYear = ref<number | undefined>()
  const isMultiYear = ref(false)
  const ready = ref(false)
  const editRequest = ref(0)
  const reportsClient = useApiClient(ReportsClient)

  const context: ReportContext = {
    tenantKey,
    definitions,
    years,
    firstTransactionYear,
    lastTransactionYear,
    defaultYear,
    selectedYear,
    isMultiYear,
    ready,
    editRequest,
    requestEditReport: () => {
      editRequest.value++
    },
    refreshCatalog: async () => {
      const key = tenantKey.value
      if (!key) {
        definitions.value = []
        return
      }
      const available = await reportsClient.getAvailableReports(key)
      if (!Array.isArray(available) || available.some((definition) => !definition.id)) {
        throw new Error('The report catalog has no valid report entries.')
      }
      definitions.value = available
    },
    selectReport: async (reportId: string | null) => {
      const query = {
        ...route.query,
        ...(selectedYear.value === undefined ? {} : { year: String(selectedYear.value) }),
      }
      await router.replace({
        path: reportId ? `/reports/${reportId}` : '/reports',
        query,
      })
    },
    selectYear: async (year: number) => {
      const key = tenantKey.value
      if (!key || !years.value.includes(year)) return
      preferences.updateReportSettings(key, { year })
      selectedYear.value = year
      await router.replace({
        path: route.path,
        query: { ...route.query, year: String(year) },
      })
    },
  }

  provide(reportContextKey, context)
  return context
}

/** Uses shared report catalog, workspace-year, period, and route state. */
export function useReportContext(): ReportContext {
  const context = inject(reportContextKey)
  if (!context) {
    throw new Error('Report context is only available inside the Reports route shell.')
  }
  return context
}
