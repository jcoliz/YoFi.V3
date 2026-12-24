<script setup lang="ts">
import {
  ReportPeriodMode as ApiReportPeriodMode,
  ReportsClient,
  type IProblemDetails,
  type ReportResultDto,
} from '~/utils/apiclient'
import { useUserPreferencesStore } from '~/stores/userPreferences'
import { handleApiError } from '~/utils/errorHandler'
import {
  isReportPeriodMode,
  isSupportedReportDisplayDepth,
  type ReportPeriodMode as ReportPeriodModeName,
} from '~/utils/reportDisplay'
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
const {
  tenantKey,
  definitions,
  years,
  firstTransactionYear,
  lastTransactionYear,
  defaultYear,
  selectedYear,
  isMultiYear,
  ready,
} = useReportContext()

const report = ref<ReportResultDto>()
const displayDepth = ref(1)
const periodMode = ref<ReportPeriodModeName>('annual')
const startYear = ref(0)
const endYear = ref(0)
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
  isMultiYear.value = false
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
    periodMode.value = isReportPeriodMode(savedDisplay.periodMode)
      ? savedDisplay.periodMode
      : definition.hasMonthColumns
        ? 'months'
        : 'annual'

    if (periodMode.value === 'multiYear') {
      const effectiveStart =
        savedDisplay.startYear ??
        firstTransactionYear.value ??
        defaultYear.value ??
        selectedYear.value
      const effectiveEnd =
        savedDisplay.endYear ?? lastTransactionYear.value ?? defaultYear.value ?? selectedYear.value
      startYear.value = effectiveStart ?? 1
      endYear.value = effectiveEnd ?? startYear.value
      if (endYear.value < startYear.value) endYear.value = startYear.value
      isMultiYear.value = true
    } else {
      startYear.value = 0
      endYear.value = 0
      isMultiYear.value = false
    }
  } catch (err) {
    if (version !== requestVersion) return
    error.value = handleApiError(err, 'Persistence Failed', 'Failed to read report preferences')
    showError.value = true
    loading.value = false
    return
  }

  try {
    preferences.updateReportDisplaySettings(key, id, {
      displayDepth: displayDepth.value,
      periodMode: periodMode.value,
      ...(periodMode.value === 'multiYear'
        ? { startYear: startYear.value, endYear: endYear.value }
        : {}),
    })
  } catch (err) {
    if (version !== requestVersion) return
    error.value = handleApiError(err, 'Persistence Failed', 'Failed to save report preferences')
    showError.value = true
    loading.value = false
    return
  }

  try {
    const apiPeriodMode =
      periodMode.value === 'annual'
        ? ApiReportPeriodMode.Annual
        : periodMode.value === 'months'
          ? ApiReportPeriodMode.Months
          : ApiReportPeriodMode.MultiYear
    const result = await reportsClient.getReport(
      id,
      periodMode.value === 'multiYear' ? null : year,
      displayDepth.value,
      periodMode.value === 'annual' ? false : periodMode.value === 'months' ? true : null,
      apiPeriodMode,
      periodMode.value === 'multiYear' ? startYear.value : null,
      periodMode.value === 'multiYear' ? endYear.value : null,
      key,
    )
    if (version === requestVersion) {
      report.value = result
      if (result.periodMode === ApiReportPeriodMode.MultiYear) {
        periodMode.value = 'multiYear'
        startYear.value = result.startYear ?? startYear.value
        endYear.value = result.endYear ?? endYear.value
        isMultiYear.value = true
      } else if (result.periodMode === ApiReportPeriodMode.Months) {
        periodMode.value = 'months'
        isMultiYear.value = false
      } else {
        periodMode.value = 'annual'
        isMultiYear.value = false
      }
    }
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

/** Persists and applies the report period mode. */
function updatePeriodMode(mode: ReportPeriodModeName) {
  const key = tenantKey.value
  const id = reportId.value
  if (!key || !id) return
  try {
    preferences.updateReportDisplaySettings(key, id, {
      periodMode: mode,
      ...(mode === 'multiYear'
        ? {
            startYear: startYear.value || firstTransactionYear.value || defaultYear.value,
            endYear: endYear.value || lastTransactionYear.value || defaultYear.value,
          }
        : {}),
    })
  } catch (err) {
    error.value = handleApiError(err, 'Persistence Failed', 'Failed to save report preferences')
    showError.value = true
    return
  }
  periodMode.value = mode
  if (mode === 'multiYear') {
    if (!startYear.value) {
      startYear.value = firstTransactionYear.value ?? defaultYear.value ?? selectedYear.value ?? 1
    }
    if (!endYear.value) {
      endYear.value =
        lastTransactionYear.value ?? defaultYear.value ?? selectedYear.value ?? startYear.value
    }
    if (endYear.value < startYear.value) endYear.value = startYear.value
  }
  void loadReport()
}

/** Persists and applies the inclusive start year. */
function updateStartYear(year: number) {
  startYear.value = year
  if (endYear.value < year) endYear.value = year
  persistRangeAndReload()
}

/** Persists and applies the inclusive end year. */
function updateEndYear(year: number) {
  endYear.value = year
  if (startYear.value > year) startYear.value = year
  persistRangeAndReload()
}

function persistRangeAndReload() {
  const key = tenantKey.value
  const id = reportId.value
  if (!key || !id) return
  try {
    preferences.updateReportDisplaySettings(key, id, {
      periodMode: 'multiYear',
      startYear: startYear.value,
      endYear: endYear.value,
    })
  } catch (err) {
    error.value = handleApiError(err, 'Persistence Failed', 'Failed to save report preferences')
    showError.value = true
    return
  }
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
  periodMode.value = definition.hasMonthColumns ? 'months' : 'annual'
  startYear.value = 0
  endYear.value = 0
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
      v-model:period-mode="periodMode"
      v-model:start-year="startYear"
      v-model:end-year="endYear"
      :years="years"
      :disabled="loading"
      @update:display-depth="updateDisplayDepth"
      @update:period-mode="updatePeriodMode"
      @update:start-year="updateStartYear"
      @update:end-year="updateEndYear"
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
        {{ report.name }} &mdash;
        {{
          report.periodMode === ApiReportPeriodMode.MultiYear && report.startYear && report.endYear
            ? `${report.startYear}\u2013${report.endYear}`
            : report.year
        }}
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
