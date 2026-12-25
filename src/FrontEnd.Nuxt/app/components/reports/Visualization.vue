<script setup lang="ts">
import type { ReportResultDto } from '~/utils/apiclient'
import { buildReportChartModel } from '~/utils/reportChart'

interface Props {
  /** Effective annual, monthly, or multi-year report. */
  report: ReportResultDto
}

/**
 * Places a built-in report chart beside or above its existing table.
 */
const props = defineProps<Props>()
const chartModel = computed(() => buildReportChartModel(props.report))
</script>

<template>
  <div data-test-id="report-visualization">
    <template v-if="chartModel?.type === 'line'">
      <div class="card mb-3">
        <div class="card-body">
          <ClientOnly>
            <ReportsChart :model="chartModel" />
          </ClientOnly>
        </div>
      </div>
      <div class="card">
        <ReportsTable :report="props.report" />
      </div>
    </template>

    <template v-else-if="chartModel">
      <div class="row g-3">
        <div class="col-12 col-lg-5">
          <div class="card h-100">
            <div class="card-body">
              <ClientOnly>
                <ReportsChart :model="chartModel" />
              </ClientOnly>
            </div>
          </div>
        </div>
        <div class="col-12 col-lg-7">
          <div class="card h-100">
            <ReportsTable :report="props.report" />
          </div>
        </div>
      </div>
    </template>

    <div
      v-else
      class="card"
    >
      <ReportsTable :report="props.report" />
    </div>
  </div>
</template>
