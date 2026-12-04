<script setup lang="ts">
import type { ReportSummarySectionDto } from '~/utils/apiclient'

/**
 * Displays one financial summary table and its optional detailed-report link.
 */
interface Props {
  /** Table data, calculation status, percentage label, and optional detail report ID. */
  section: ReportSummarySectionDto
  /** Calendar year included in the Details link. */
  year: number
}

const props = defineProps<Props>()
</script>

<template>
  <section :data-test-id="props.section.id">
    <div class="card mb-4">
      <ReportsTable
        :report="props.section.report!"
        :percentage-label="props.section.percentageLabel"
        total-label="Total"
        :drilldown-enabled="!props.section.isCalculated"
      />
    </div>
    <div
      v-if="props.section.detailReportId"
      class="text-end mb-4"
    >
      <NuxtLink
        :to="`/reports/${props.section.detailReportId}?year=${props.year}`"
        class="btn btn-outline-primary"
        data-test-id="details"
      >
        Details
      </NuxtLink>
    </div>
  </section>
</template>
