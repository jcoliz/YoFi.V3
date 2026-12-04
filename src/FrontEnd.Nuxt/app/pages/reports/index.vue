<script setup lang="ts">
import { ReportsClient, type IProblemDetails, type ReportSummaryResultDto } from '~/utils/apiclient'
import { handleApiError } from '~/utils/errorHandler'
import { useReportContext } from '~/composables/useReportContext'

/**
 * Displays the selected workspace's annual financial summary.
 */
const { tenantKey, selectedYear, ready } = useReportContext()
const reportsClient = useApiClient(ReportsClient)
const summary = ref<ReportSummaryResultDto>()
const loading = ref(false)
const error = ref<IProblemDetails>()
const showError = ref(false)
let requestVersion = 0

watch(
  [ready, tenantKey, selectedYear],
  () => {
    if (ready.value && tenantKey.value && selectedYear.value !== undefined) {
      void loadSummary()
    } else {
      summary.value = undefined
    }
  },
  { flush: 'sync', immediate: true },
)

onBeforeUnmount(() => {
  requestVersion++
})

/** Loads the summary while preventing stale tenant or year responses from rendering. */
async function loadSummary() {
  const version = ++requestVersion
  const key = tenantKey.value
  const year = selectedYear.value
  summary.value = undefined
  error.value = undefined
  showError.value = false
  loading.value = true
  if (!key || year === undefined) {
    loading.value = false
    return
  }

  try {
    const result = await reportsClient.getSummary(year, key)
    if (version === requestVersion) summary.value = result
  } catch (err) {
    if (version !== requestVersion) return
    error.value = handleApiError(err, 'Load Failed', 'Failed to load the financial summary')
    showError.value = true
  } finally {
    if (version === requestVersion) loading.value = false
  }
}

/** Retries the summary using the currently selected tenant and year. */
function retry() {
  void loadSummary()
}
</script>

<template>
  <section>
    <h2 class="h4 mb-3">Financial Summary</h2>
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
      v-else-if="summary"
      data-test-id="report-result"
    >
      <ReportsSummary :summary="summary" />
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
