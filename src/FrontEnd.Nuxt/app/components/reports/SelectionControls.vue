<script setup lang="ts">
import type { ReportDefinitionDto } from '~/utils/apiclient'

/**
 * Selects Summary or a built-in/custom report and the shared workspace year.
 */
interface Props {
  /** Ordered report options. */
  definitions: ReportDefinitionDto[]
  /** Available calendar years. */
  years: number[]
  /** Current report ID, or the empty string for Summary. */
  selectedReportId: string
  /** Effective shared year. */
  selectedYear: number | undefined
  /** Whether the shared annual year selector should be visible. */
  showYearSelector?: boolean
  /** Whether the selected report exposes the compact edit action. */
  showEditAction?: boolean
  /** Disables both selectors during metadata refresh. */
  disabled?: boolean
}

const props = withDefaults(defineProps<Props>(), {
  disabled: false,
  showYearSelector: true,
  showEditAction: false,
})

const emit = defineEmits<{
  /** Emitted as the empty string for Summary or a catalog report ID. */
  'update:selectedReportId': [string]
  /** Emitted when the shared workspace year changes. */
  'update:selectedYear': [number]
  editReport: []
}>()

/** Emits the selected report route state. */
function updateReport(event: Event) {
  emit('update:selectedReportId', (event.target as HTMLSelectElement).value)
}

/** Emits the newly selected workspace year. */
function updateYear(event: Event) {
  emit('update:selectedYear', Number((event.target as HTMLSelectElement).value))
}
</script>

<template>
  <div
    class="row g-3 mb-4"
    data-test-id="report-selection-controls"
  >
    <div
      :class="
        props.showYearSelector
          ? props.showEditAction
            ? 'col-12 col-md-8'
            : 'col-12 col-md-9'
          : props.showEditAction
            ? 'col'
            : 'col-12'
      "
    >
      <label
        for="report-selection"
        class="form-label"
        >Report</label
      >
      <select
        id="report-selection"
        class="form-select"
        :value="props.selectedReportId"
        :disabled="props.disabled"
        data-test-id="report-selector"
        @change="updateReport"
      >
        <option value="">Summary</option>
        <option
          v-for="definition in props.definitions"
          :key="definition.id"
          :value="definition.id"
        >
          {{ definition.name }}
        </option>
      </select>
    </div>
    <div
      v-if="props.showYearSelector"
      :class="props.showEditAction ? 'col' : 'col-12 col-md-3'"
    >
      <label
        for="report-year-selection"
        class="form-label"
        >Year</label
      >
      <select
        id="report-year-selection"
        class="form-select"
        :value="props.selectedYear"
        :disabled="props.disabled"
        data-test-id="report-year-selector"
        @change="updateYear"
      >
        <option
          v-for="year in props.years"
          :key="year"
          :value="year"
        >
          {{ year }}
        </option>
      </select>
    </div>
    <div
      v-if="showEditAction"
      class="col-auto d-flex align-items-end"
    >
      <button
        type="button"
        class="btn btn-outline-primary"
        :disabled="disabled"
        data-test-id="edit-button"
        aria-label="Edit report"
        title="Edit report"
        @click="emit('editReport')"
      >
        <FeatherIcon
          icon="edit"
          size="16"
          aria-hidden="true"
        />
      </button>
    </div>
  </div>
</template>
