<script setup lang="ts">
import {
  CustomReportDefinitionEditDto,
  CustomReportPreviewDto,
  ReportPeriodMode as ApiReportPeriodMode,
  ReportsClient,
  TenantRole,
  type IProblemDetails,
  type ReportDefinitionDto,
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
 * Loads, previews, and optionally edits one built-in or custom report.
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
  selectedYear,
  isMultiYear,
  ready,
  refreshCatalog,
  selectReport,
} = useReportContext()

const report = ref<ReportResultDto>()
const displayDepth = ref(1)
const periodMode = ref<ReportPeriodModeName>('annual')
const startYear = ref(0)
const endYear = ref(0)
const loading = ref(false)
const error = ref<IProblemDetails>()
const showError = ref(false)
const editorOpen = ref(false)
const draft = ref(new CustomReportDefinitionEditDto())
const editorProblem = ref<IProblemDetails>()
const previewing = ref(false)
const saving = ref(false)
const deleting = ref(false)
const previewOnly = ref(false)
const showDeleteDialog = ref(false)
let requestVersion = 0

const reportId = computed(() => (typeof route.params.key === 'string' ? route.params.key : ''))
const definition = computed(() => definitions.value.find((item) => item.id === reportId.value))
const canEditReports = computed(() => {
  const role = preferences.getCurrentTenant?.role
  return role === TenantRole.Editor || role === TenantRole.Owner
})
const currentApiPeriodMode = computed(() =>
  periodMode.value === 'annual'
    ? ApiReportPeriodMode.Annual
    : periodMode.value === 'months'
      ? ApiReportPeriodMode.Months
      : ApiReportPeriodMode.MultiYear,
)

watch(
  [ready, tenantKey, selectedYear, reportId],
  (current, previous) => {
    if (ready.value && tenantKey.value && selectedYear.value !== undefined) {
      const routeChanged =
        previous !== undefined && (current[1] !== previous[1] || current[3] !== previous[3])
      if (routeChanged) {
        editorOpen.value = false
        previewOnly.value = false
      }
      reloadCurrentReport()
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
  previewOnly.value = false
  error.value = undefined
  showError.value = false
  loading.value = true

  if (!key || year === undefined) {
    loading.value = false
    return
  }

  await continueLoadReport(version, key, year, id)
}

/** Creates a normalized editable DTO from catalog metadata. */
function editableDefinition(source: ReportDefinitionDto): CustomReportDefinitionEditDto {
  return new CustomReportDefinitionEditDto({
    id: source.id ?? '',
    name: source.name ?? '',
    categoryScope: source.categoryScope ?? '*',
    categoryColumnHeader: source.categoryColumnHeader ?? 'Category',
    defaultDepth: source.defaultDepth ?? 1,
    hasMonthColumns: source.hasMonthColumns ?? false,
    includesUncategorized: source.includesUncategorized ?? true,
    sortDescending: source.sortDescending ?? false,
  })
}

/** Generates the next custom ID for a built-in report base. */
function nextCustomReportNumber(baseId: string): number {
  const pattern = new RegExp(`^c-${baseId}-(\\d+)$`, 'i')
  return (
    definitions.value.reduce((highest, item) => {
      const match = pattern.exec(item.id ?? '')
      const number = match ? Number(match[1]) : 0
      return Number.isInteger(number) ? Math.max(highest, number) : highest
    }, 0) + 1
  )
}

/** Opens a draft copied from a saved custom report or derived from a built-in. */
function openEditor() {
  const source = definition.value
  if (!source) return
  const next = editableDefinition(source)
  if (!source.isCustom) {
    const number = nextCustomReportNumber(source.id ?? 'report')
    next.id = `c-${source.id}-${number}`
    next.name = `${source.name} (Custom ${number})`
  }
  draft.value = next
  editorProblem.value = undefined
  editorOpen.value = true
}

/** Closes the editor and restores the last saved result. */
function closeEditor() {
  editorOpen.value = false
  editorProblem.value = undefined
  showDeleteDialog.value = false
  void loadReport()
}

/** Reloads the saved report or reapplies the active unsaved preview. */
function reloadCurrentReport() {
  if (editorOpen.value && previewOnly.value) {
    void previewDefinition(draft.value)
  } else {
    void loadReport()
  }
}

/** Calculates an unsaved report definition using the current period controls. */
async function previewDefinition(value: CustomReportDefinitionEditDto) {
  const key = tenantKey.value
  if (!key || previewing.value || saving.value) return
  const version = ++requestVersion
  previewing.value = true
  editorProblem.value = undefined
  error.value = undefined
  showError.value = false
  try {
    const result = await reportsClient.previewCustomReport(
      key,
      new CustomReportPreviewDto({
        definition: value,
        year: periodMode.value === 'multiYear' ? undefined : selectedYear.value,
        displayDepth: displayDepth.value,
        showMonths:
          periodMode.value === 'annual' ? false : periodMode.value === 'months' ? true : undefined,
        periodMode: currentApiPeriodMode.value,
        startYear: periodMode.value === 'multiYear' ? startYear.value : undefined,
        endYear: periodMode.value === 'multiYear' ? endYear.value : undefined,
      }),
    )
    if (version !== requestVersion) return
    report.value = result
    previewOnly.value = true
    draft.value = value
  } catch (err) {
    if (version !== requestVersion) return
    const problem = handleApiError(err, 'Preview Failed', 'Failed to preview custom report')
    if (problem.status === 400) {
      editorProblem.value = problem
    } else {
      error.value = problem
      showError.value = true
    }
  } finally {
    if (version === requestVersion) previewing.value = false
  }
}

/** Persists a custom definition, refreshes the catalog, and routes to its returned ID. */
async function saveDefinition(value: CustomReportDefinitionEditDto) {
  const key = tenantKey.value
  const source = definition.value
  if (!key || !canEditReports.value || saving.value || previewing.value) return
  saving.value = true
  editorProblem.value = undefined
  error.value = undefined
  showError.value = false
  try {
    const saved =
      source?.isCustom && source.key
        ? await reportsClient.updateCustomReport(source.key, key, value)
        : await reportsClient.createCustomReport(key, value)
    await refreshCatalog()
    editorOpen.value = false
    previewOnly.value = false
    const savedId = saved.id ?? ''
    if (!savedId) throw new Error('The saved custom report did not include an ID.')
    if (savedId === reportId.value) {
      await loadReport()
    } else {
      await selectReport(savedId)
    }
  } catch (err) {
    const problem = handleApiError(err, 'Save Failed', 'Failed to save custom report')
    if (problem.status === 400) {
      editorProblem.value = problem
    } else {
      error.value = problem
      showError.value = true
      if (problem.status === 404) {
        editorOpen.value = false
        try {
          await refreshCatalog()
        } catch {
          // The refresh error is represented by the existing save problem.
        }
      }
    }
  } finally {
    saving.value = false
  }
}

/** Restores the last catalog definition and closes preview-only state. */
function revertDefinition() {
  const source = definition.value
  if (source) draft.value = editableDefinition(source)
  editorProblem.value = undefined
  previewOnly.value = false
  void loadReport()
}

/** Permanently deletes the selected custom report. */
async function deleteDefinition() {
  const key = tenantKey.value
  const customKey = definition.value?.key
  if (!key || !customKey || !canEditReports.value || deleting.value) return
  deleting.value = true
  error.value = undefined
  showError.value = false
  try {
    await reportsClient.deleteCustomReport(customKey, key)
    await refreshCatalog()
    showDeleteDialog.value = false
    editorOpen.value = false
    previewOnly.value = false
    await selectReport(null)
  } catch (err) {
    const problem = handleApiError(err, 'Delete Failed', 'Failed to delete custom report')
    error.value = problem
    showError.value = true
    if (problem.status === 404) {
      editorOpen.value = false
      showDeleteDialog.value = false
      try {
        await refreshCatalog()
      } catch {
        // The refresh error is represented by the existing delete problem.
      }
    }
  } finally {
    deleting.value = false
  }
}

/** Refreshes stale report state after a conflict or not-found response. */
async function retryDefinitionRequest() {
  try {
    await refreshCatalog()
    editorOpen.value = false
    error.value = undefined
    showError.value = false
    await loadReport()
  } catch (err) {
    error.value = handleApiError(err, 'Refresh Failed', 'Failed to refresh the report catalog')
    showError.value = true
  }
}

async function continueLoadReport(version: number, key: string, year: number, id: string) {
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
      const effectiveStart = savedDisplay.startYear ?? firstTransactionYear.value ?? null
      const effectiveEnd = savedDisplay.endYear ?? lastTransactionYear.value ?? null
      startYear.value = effectiveStart ?? 0
      endYear.value = effectiveEnd ?? 0
      if (startYear.value > 0 && endYear.value > 0 && endYear.value < startYear.value) {
        endYear.value = startYear.value
      }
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
      ...(periodMode.value === 'multiYear' && startYear.value > 0 && endYear.value > 0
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
      periodMode.value === 'multiYear' && startYear.value > 0 ? startYear.value : null,
      periodMode.value === 'multiYear' && endYear.value > 0 ? endYear.value : null,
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
  reloadCurrentReport()
}

/** Persists and applies the report period mode. */
function updatePeriodMode(mode: ReportPeriodModeName) {
  const key = tenantKey.value
  const id = reportId.value
  if (!key || !id) return
  try {
    preferences.updateReportDisplaySettings(key, id, {
      periodMode: mode,
      ...(mode === 'multiYear' && startYear.value > 0 && endYear.value > 0
        ? { startYear: startYear.value, endYear: endYear.value }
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
      startYear.value = firstTransactionYear.value ?? 0
    }
    if (!endYear.value) {
      endYear.value = lastTransactionYear.value ?? 0
    }
    if (startYear.value > 0 && endYear.value > 0 && endYear.value < startYear.value) {
      endYear.value = startYear.value
    }
  }
  reloadCurrentReport()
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
  reloadCurrentReport()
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
  reloadCurrentReport()
}

/** Retries the route-selected report request. */
function retry() {
  void loadReport()
}
</script>

<template>
  <section>
    <div
      v-if="definition"
      class="d-flex justify-content-end mb-3"
      data-test-id="report-actions"
    >
      <button
        type="button"
        class="btn btn-outline-primary"
        :disabled="loading || previewing || saving || deleting"
        data-test-id="edit-button"
        @click="openEditor"
      >
        Edit Report
      </button>
    </div>

    <ReportsDisplayControls
      v-model:display-depth="displayDepth"
      v-model:period-mode="periodMode"
      v-model:start-year="startYear"
      v-model:end-year="endYear"
      :years="years"
      :disabled="loading || previewing || saving || deleting"
      @update:display-depth="updateDisplayDepth"
      @update:period-mode="updatePeriodMode"
      @update:start-year="updateStartYear"
      @update:end-year="updateEndYear"
      @reset="resetDisplaySettings"
    />

    <ReportsDefinitionEditor
      v-if="editorOpen"
      v-model:model-value="draft"
      :is-custom="definition?.isCustom === true"
      :can-save="canEditReports"
      :loading="previewing"
      :saving="saving"
      :problem="editorProblem"
      @preview="previewDefinition"
      @save="saveDefinition"
      @revert="revertDefinition"
      @delete="showDeleteDialog = true"
      @cancel="closeEditor"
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
      <div
        v-if="previewOnly"
        class="alert alert-warning"
        data-test-id="preview-marker"
      >
        Preview &mdash; not saved
      </div>
      <ReportsVisualization :report="report" />
    </section>

    <button
      v-else-if="showError"
      type="button"
      class="btn btn-secondary"
      data-test-id="retry"
      @click="error?.status === 404 || error?.status === 409 ? retryDefinitionRequest() : retry()"
    >
      Retry
    </button>

    <ReportsDeleteCustomDialog
      v-model:show="showDeleteDialog"
      :report-name="definition?.name ?? 'Custom report'"
      :loading="deleting"
      @confirm="deleteDefinition"
    />
  </section>
</template>
