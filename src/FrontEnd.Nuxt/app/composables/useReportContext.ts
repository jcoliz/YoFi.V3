import type { InjectionKey, ComputedRef, Ref } from 'vue'
import type { ReportDefinitionDto } from '~/utils/apiclient'
import { useUserPreferencesStore } from '~/stores/userPreferences'

/** Shared report catalog, workspace-year, and route state for nested Reports pages. */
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
  selectReport: (reportId: string | null) => Promise<void>
  selectYear: (year: number) => Promise<void>
}

const reportContextKey: InjectionKey<ReportContext> = Symbol('report-context')

/** Provides report catalog, workspace-year, and route state to nested Reports pages. */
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

/** Provides report catalog, workspace-year, and route state to nested Reports pages. */
export function useReportContext(): ReportContext {
  const context = inject(reportContextKey)
  if (!context) {
    throw new Error('Report context is only available inside the Reports route shell.')
  }
  return context
}
