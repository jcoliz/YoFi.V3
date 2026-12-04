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
    <h2 class="h4 mb-3">{{ props.section.name }}</h2>
    <div class="card mb-4">
      <ReportsTable
        :report="props.section.report!"
        :percentage-label="props.section.percentageLabel"
        total-label="Total"
        :drilldown-enabled="!props.section.isCalculated"
      />
    </div>
    <NuxtLink
      v-if="props.section.detailReportId"
      :to="`/reports/${props.section.detailReportId}?year=${props.year}`"
      class="btn btn-outline-primary mb-4"
      data-test-id="details"
    >
      Details
    </NuxtLink>
  </section>
</template>
