<script setup lang="ts">
import type { ReportSummaryResultDto } from '~/utils/apiclient'

/**
 * Renders the two-column collection of financial summary sections.
 */
interface Props {
  /** Ordered left/right section collections and year. */
  summary: ReportSummaryResultDto
}

const props = defineProps<Props>()
</script>

<template>
  <div
    class="row"
    data-test-id="report-summary"
  >
    <div
      class="col-12 col-lg-6"
      data-test-id="left-column"
    >
      <ReportsSummarySection
        v-for="section in props.summary.leftSections"
        :key="section.id"
        :section="section"
        :year="props.summary.year!"
      />
    </div>
    <div
      class="col-12 col-lg-6"
      data-test-id="right-column"
    >
      <ReportsSummarySection
        v-for="section in props.summary.rightSections"
        :key="section.id"
        :section="section"
        :year="props.summary.year!"
      />
    </div>
  </div>
</template>
