<script setup lang="ts">
import {
  buildReportRangeYearOptions,
  MAX_REPORT_DISPLAY_DEPTH,
  type ReportPeriodMode,
} from '~/utils/reportDisplay'

/** Edits report-specific depth, period, and multi-year range settings. */
const props = withDefaults(
  defineProps<{
    displayDepth: number
    periodMode: ReportPeriodMode
    years: number[]
    startYear: number
    endYear: number
    disabled?: boolean
  }>(),
  { disabled: false },
)

const emit = defineEmits<{
  'update:displayDepth': [number]
  'update:periodMode': [ReportPeriodMode]
  'update:startYear': [number]
  'update:endYear': [number]
  reset: []
}>()

const depthOptions = Array.from({ length: MAX_REPORT_DISPLAY_DEPTH }, (_, index) => index + 1)

function updateDepth(event: Event) {
  emit('update:displayDepth', Number((event.target as HTMLSelectElement).value))
}

function updatePeriod(event: Event) {
  emit('update:periodMode', (event.target as HTMLSelectElement).value as ReportPeriodMode)
}

const rangeOptions = computed(() => buildReportRangeYearOptions(props.years))

function updateStartYear(event: Event) {
  const startYear = Number((event.target as HTMLSelectElement).value)
  emit('update:startYear', startYear)
  if (props.endYear < startYear) emit('update:endYear', startYear)
}

function updateEndYear(event: Event) {
  const endYear = Number((event.target as HTMLSelectElement).value)
  emit('update:endYear', endYear)
  if (props.startYear > endYear) emit('update:startYear', endYear)
}
</script>

<template>
  <div
    class="row g-3 mb-4"
    data-test-id="report-display-controls"
  >
    <div class="col-md-4">
      <label
        for="report-depth-selection"
        class="form-label"
        >Depth</label
      >
      <select
        id="report-depth-selection"
        class="form-select"
        :value="props.displayDepth"
        :disabled="props.disabled"
        data-test-id="report-depth-selector"
        @change="updateDepth"
      >
        <option
          v-for="depth in depthOptions"
          :key="depth"
          :value="depth"
        >
          {{ depth }}
        </option>
      </select>
    </div>
    <div class="col-md-5">
      <label
        for="report-period-selection"
        class="form-label"
        >Display</label
      >
      <select
        id="report-period-selection"
        class="form-select"
        :value="props.periodMode"
        :disabled="props.disabled"
        data-test-id="report-period-selector"
        @change="updatePeriod"
      >
        <option value="annual">Annual only</option>
        <option value="months">Months and total</option>
        <option value="multiYear">Multi-year</option>
      </select>
    </div>
    <template v-if="props.periodMode === 'multiYear'">
      <div
        class="col-md-4"
        data-test-id="report-year-range-controls"
      >
        <label
          for="report-start-year-selection"
          class="form-label"
          >Start year</label
        >
        <select
          id="report-start-year-selection"
          class="form-select"
          :value="props.startYear"
          :disabled="props.disabled"
          data-test-id="report-start-year-selector"
          @change="updateStartYear"
        >
          <option
            v-for="year in rangeOptions"
            :key="year"
            :value="year"
          >
            {{ year }}
          </option>
        </select>
      </div>
      <div class="col-md-4">
        <label
          for="report-end-year-selection"
          class="form-label"
          >End year</label
        >
        <select
          id="report-end-year-selection"
          class="form-select"
          :value="props.endYear"
          :disabled="props.disabled"
          data-test-id="report-end-year-selector"
          @change="updateEndYear"
        >
          <option
            v-for="year in rangeOptions"
            :key="year"
            :value="year"
          >
            {{ year }}
          </option>
        </select>
      </div>
    </template>
    <div class="col-md-3 d-flex align-items-end">
      <button
        type="button"
        class="btn btn-secondary"
        :disabled="props.disabled"
        data-test-id="report-reset"
        @click="emit('reset')"
      >
        Reset
      </button>
    </div>
  </div>
</template>
