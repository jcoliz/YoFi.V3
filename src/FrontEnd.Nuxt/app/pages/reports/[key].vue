<script setup lang="ts">
import { ReportsClient, type IProblemDetails, type ReportResultDto } from '~/utils/apiclient'
import { useUserPreferencesStore } from '~/stores/userPreferences'
import { handleApiError } from '~/utils/errorHandler'
import { isSupportedReportDisplayDepth } from '~/utils/reportDisplay'
import { useReportContext } from '~/composables/useReportContext'

/**
 * Displays one built-in report selected by its route parameter.
 */
definePageMeta({
  title: 'Report',
  layout: 'chrome',
})

const route = useRoute()
const preferences = useUserPreferencesStore()
const reportsClient = useApiClient(ReportsClient)
const { tenantKey, definitions, selectedYear, ready } = useReportContext()

const report = ref<ReportResultDto>()
const displayDepth = ref(1)
const showMonths = ref(false)
const loading = ref(false)
const error = ref<IProblemDetails>()
const showError = ref(false)
let requestVersion = 0

const reportId = computed(() => (typeof route.params.key === 'string' ? route.params.key : ''))

watch(
  [ready, tenantKey, selectedYear, reportId],
  () => {
    if (ready.value && tenantKey.value && selectedYear.value !== undefined) {
      void loadReport()
    } else {
      report.value = undefined
    }
  },
  { flush: 'sync', immediate: true },
)

onBeforeUnmount(() => {
  requestVersion++
})

/** Loads the route-selected report and applies only that report's display preferences. */
async function loadReport() {
  const version = ++requestVersion
  const key = tenantKey.value
  const year = selectedYear.value
  const id = reportId.value
  report.value = undefined
  error.value = undefined
  showError.value = false
  loading.value = true

  if (!key || year === undefined) {
    loading.value = false
    return
  }

  const definition = definitions.value.find((item) => item.id === id)
  if (!definition) {
    error.value = handleApiError(
      new Error(`Unknown report ID '${id}'.`),
      'Load Failed',
      'The selected report is unavailable.',
    )
    showError.value = true
    loading.value = false
    return
  }

  try {
    const savedDisplay = preferences.getReportDisplaySettings(key, id)
    displayDepth.value =
      savedDisplay.displayDepth !== undefined &&
      isSupportedReportDisplayDepth(savedDisplay.displayDepth)
        ? savedDisplay.displayDepth
        : (definition.defaultDepth ?? 1)
    showMonths.value =
      savedDisplay.showMonths !== undefined
        ? savedDisplay.showMonths
        : (definition.hasMonthColumns ?? false)
  } catch (err) {
    if (version !== requestVersion) return
    error.value = handleApiError(err, 'Persistence Failed', 'Failed to read report preferences')
    showError.value = true
    loading.value = false
    return
  }

  try {
    const result = await reportsClient.getReport(
      id,
      year,
      displayDepth.value,
      showMonths.value,
      null,
      null,
      null,
      key,
    )
    if (version === requestVersion) report.value = result
  } catch (err) {
    if (version !== requestVersion) return
    error.value = handleApiError(err, 'Load Failed', 'Failed to load the selected report')
    showError.value = true
  } finally {
    if (version === requestVersion) loading.value = false
  }
}

/** Persists and applies a depth override. */
function updateDisplayDepth(depth: number) {
  const key = tenantKey.value
  const id = reportId.value
  if (!key || !id || !isSupportedReportDisplayDepth(depth)) return
  try {
    preferences.updateReportDisplaySettings(key, id, { displayDepth: depth })
  } catch (err) {
    error.value = handleApiError(err, 'Persistence Failed', 'Failed to save report preferences')
    showError.value = true
    return
  }
  displayDepth.value = depth
  void loadReport()
}

/** Persists and applies the annual/monthly display override. */
function updateShowMonths(show: boolean) {
  const key = tenantKey.value
  const id = reportId.value
  if (!key || !id) return
  try {
    preferences.updateReportDisplaySettings(key, id, { showMonths: show })
  } catch (err) {
    error.value = handleApiError(err, 'Persistence Failed', 'Failed to save report preferences')
    showError.value = true
    return
  }
  showMonths.value = show
  void loadReport()
}

/** Restores definition defaults and reloads the report. */
function resetDisplaySettings() {
  const key = tenantKey.value
  const id = reportId.value
  const definition = definitions.value.find((item) => item.id === id)
  if (!key || !id || !definition) return
  try {
    preferences.resetReportDisplaySettings(key, id)
  } catch (err) {
    error.value = handleApiError(err, 'Persistence Failed', 'Failed to save report preferences')
    showError.value = true
    return
  }
  displayDepth.value = definition.defaultDepth ?? 1
  showMonths.value = definition.hasMonthColumns ?? false
  void loadReport()
}

/** Retries the route-selected report request. */
function retry() {
  void loadReport()
}
</script>

<template>
  <section>
    <ReportsDisplayControls
      v-model:display-depth="displayDepth"
      v-model:show-months="showMonths"
      :disabled="loading"
      @update:display-depth="updateDisplayDepth"
      @update:show-months="updateShowMonths"
      @reset="resetDisplaySettings"
    />

    <ErrorDisplay
      v-model:show="showError"
      :problem="error"
      class="mb-4"
    />

    <div
      v-if="loading"
      class="text-center py-5"
      role="status"
      data-test-id="loading"
    >
      <BaseSpinner />
    </div>

    <section
      v-else-if="report"
      aria-labelledby="report-heading"
      data-test-id="report-result"
    >
      <h2
        id="report-heading"
        class="h4 mb-3"
      >
        {{ report.name }} &mdash; {{ report.year }}
      </h2>
      <div class="card">
        <ReportsTable :report="report" />
      </div>
    </section>

    <button
      v-else-if="showError"
      type="button"
      class="btn btn-secondary"
      data-test-id="retry"
      @click="retry"
    >
      Retry
    </button>
  </section>
</template>
