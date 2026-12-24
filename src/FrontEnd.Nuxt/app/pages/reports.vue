<script setup lang="ts">
import { ReportsClient, type ReportDefinitionDto, type IProblemDetails } from '~/utils/apiclient'
import { useUserPreferencesStore } from '~/stores/userPreferences'
import { handleApiError } from '~/utils/errorHandler'
import { provideReportContext } from '~/composables/useReportContext'

definePageMeta({
  title: 'Reports',
  order: 5,
  auth: false,
  layout: 'chrome',
})

const preferences = useUserPreferencesStore()
const reportsClient = useApiClient(ReportsClient)
const route = useRoute()
const router = useRouter()
const reportContext = provideReportContext()
const {
  tenantKey,
  definitions,
  years,
  firstTransactionYear,
  lastTransactionYear,
  defaultYear,
  isMultiYear,
  selectedYear,
  ready,
} = reportContext

const authenticatedReady = ref(false)
const loading = ref(false)
const error = ref<IProblemDetails>()
const showError = ref(false)
let requestVersion = 0

const selectedReportId = computed(() => {
  const key = typeof route.params.key === 'string' ? route.params.key : ''
  return key
})

useAuthenticationGuard().requireAuthenticatedUser(async () => {
  preferences.loadFromStorage()
  authenticatedReady.value = true
})

watch(
  [authenticatedReady, tenantKey],
  () => {
    if (authenticatedReady.value) void loadWorkspace()
  },
  { flush: 'sync' },
)

watch(
  [ready, tenantKey, years, () => route.query.year, () => route.params.key],
  () => {
    if (!ready.value || !tenantKey.value) return
    resolveEffectiveYear()
    const routeKey = typeof route.params.key === 'string' ? route.params.key : ''
    if (routeKey && definitions.value.some((definition) => definition.id === routeKey)) {
      try {
        preferences.setSelectedReportId(tenantKey.value, routeKey)
      } catch (err) {
        error.value = handleApiError(err, 'Persistence Failed', 'Failed to save report preferences')
        showError.value = true
      }
    }
  },
  { deep: true, flush: 'sync' },
)

onBeforeUnmount(() => {
  requestVersion++
})

async function loadWorkspace() {
  const version = ++requestVersion
  const key = tenantKey.value
  definitions.value = []
  years.value = []
  firstTransactionYear.value = undefined
  lastTransactionYear.value = undefined
  selectedYear.value = undefined
  defaultYear.value = undefined
  isMultiYear.value = false
  ready.value = false
  error.value = undefined
  showError.value = false
  loading.value = Boolean(key)
  if (!key) {
    ready.value = true
    return
  }

  try {
    const [available, availability] = await Promise.all([
      reportsClient.getAvailableReports(key),
      reportsClient.getAvailableYears(key),
    ])
    if (version !== requestVersion) return
    if (!Array.isArray(available) || available.some((definition) => !definition.id)) {
      throw new Error('The report catalog has no valid report entries.')
    }
    if (
      !availability ||
      !Array.isArray(availability.years) ||
      !availability.years.length ||
      !Number.isInteger(availability.defaultYear) ||
      availability.years.some((year) => !Number.isInteger(year) || year < 1 || year > 9999) ||
      availability.years.some((year, index, list) => index > 0 && year >= list[index - 1]!) ||
      !availability.years.includes(availability.defaultYear)
    ) {
      throw new Error('The report year list has no valid default year.')
    }

    definitions.value = available as ReportDefinitionDto[]
    years.value = [...availability.years].sort((left, right) => right - left)
    firstTransactionYear.value = availability.firstTransactionYear ?? undefined
    lastTransactionYear.value = availability.lastTransactionYear ?? undefined
    defaultYear.value = availability.defaultYear
    ready.value = true
    resolveEffectiveYear()
  } catch (err) {
    if (version !== requestVersion) return
    error.value = handleApiError(err, 'Load Failed', 'Failed to load reports')
    showError.value = true
  } finally {
    if (version === requestVersion) loading.value = false
  }
}

function resolveEffectiveYear() {
  if (!tenantKey.value || !years.value.length) return
  const requested = typeof route.query.year === 'string' ? Number(route.query.year) : undefined
  let saved: number | undefined
  try {
    saved = preferences.getReportSettings(tenantKey.value).year
  } catch (err) {
    error.value = handleApiError(err, 'Persistence Failed', 'Failed to read report preferences')
    showError.value = true
    selectedYear.value = undefined
    return
  }

  const effective =
    requested !== undefined && Number.isInteger(requested) && years.value.includes(requested)
      ? requested
      : saved !== undefined && years.value.includes(saved)
        ? saved
        : defaultYear.value !== undefined && years.value.includes(defaultYear.value)
          ? defaultYear.value
          : years.value[0]

  try {
    preferences.updateReportSettings(tenantKey.value, { year: effective })
  } catch (err) {
    error.value = handleApiError(err, 'Persistence Failed', 'Failed to save report preferences')
    showError.value = true
    selectedYear.value = undefined
    return
  }

  if (selectedYear.value !== effective) selectedYear.value = effective
  const queryYear = typeof route.query.year === 'string' ? route.query.year : undefined
  if (queryYear !== String(effective)) {
    void router.replace({
      path: route.path,
      query: { ...route.query, year: String(effective) },
    })
  }
}

function retryMetadata() {
  void loadWorkspace()
}
</script>

<template>
  <section data-test-id="reports-page">
    <div class="workspace-selector-container">
      <WorkspaceSelector />
    </div>
    <div class="container py-4">
      <h1
        class="mb-4"
        data-test-id="page-heading"
      >
        Reports
      </h1>

      <div
        v-if="authenticatedReady && !tenantKey"
        class="alert alert-warning"
        data-test-id="no-workspace-warning"
      >
        Please select a workspace to view reports
      </div>

      <ErrorDisplay
        v-model:show="showError"
        :problem="error"
        class="mb-4"
      />

      <template v-if="authenticatedReady && tenantKey">
        <ReportsSelectionControls
          v-if="ready"
          v-model:selected-year="selectedYear"
          :selected-report-id="selectedReportId"
          :definitions="definitions"
          :years="years"
          :show-year-selector="!isMultiYear"
          :disabled="loading"
          @update:selected-report-id="reportContext.selectReport"
          @update:selected-year="reportContext.selectYear"
        />

        <div
          v-if="loading"
          class="text-center py-5"
          role="status"
          data-test-id="loading"
        >
          <BaseSpinner />
          <div class="mt-2 text-muted">Loading reports...</div>
        </div>

        <NuxtPage v-else-if="ready" />

        <button
          v-else-if="showError"
          type="button"
          class="btn btn-secondary"
          data-test-id="retry"
          @click="retryMetadata"
        >
          Retry
        </button>
      </template>
    </div>
  </section>
</template>

<style scoped>
.workspace-selector-container {
  background-color: #f8f9fa;
  border-bottom: 1px solid #dee2e6;
  padding: 0.75rem 1rem;
}
</style>
