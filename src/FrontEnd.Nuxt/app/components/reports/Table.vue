<script setup lang="ts">
import { ReportPeriodMode, type ReportResultDto } from '~/utils/apiclient'
import { buildReportDrilldownHref } from '~/utils/reportDrilldown'

interface Props {
  /** Annual report data containing category rows and month/annual totals. */
  report: ReportResultDto
  /** Percentage-column header. */
  percentageLabel?: string
  /** Footer row label. */
  totalLabel?: string
  /** Whether report values render as transaction links. */
  drilldownEnabled?: boolean
}

/**
 * Displays whole-number annual, monthly, or multi-year report figures with category hierarchy and totals.
 */
const props = withDefaults(defineProps<Props>(), {
  percentageLabel: '% Total',
  totalLabel: 'Grand total',
  drilldownEnabled: true,
})
const report = computed(() => props.report)
const isMultiYear = computed(() => report.value.periodMode === ReportPeriodMode.MultiYear)
const yearColumns = computed(() => report.value.yearColumns ?? [])

const months = [
  'January',
  'February',
  'March',
  'April',
  'May',
  'June',
  'July',
  'August',
  'September',
  'October',
  'November',
  'December',
]
const currency = new Intl.NumberFormat('en-US', {
  style: 'currency',
  currency: 'USD',
  minimumFractionDigits: 0,
  maximumFractionDigits: 0,
})
const percent = new Intl.NumberFormat('en-US', {
  style: 'percent',
  minimumFractionDigits: 0,
  maximumFractionDigits: 0,
})

function formatAmount(amount: number | undefined) {
  return amount == null ? '\u2014' : currency.format(amount)
}

function formatPercentage(value: number | null | undefined) {
  return value == null ? '\u2014' : percent.format(value)
}

function getRowHeaderLevelClass(depth: number, displayDepth: number): string {
  const levelsAboveDeepest = displayDepth - depth
  if (levelsAboveDeepest >= 3) return 'report-header-level-4'
  if (levelsAboveDeepest === 2) return 'report-header-level-3'
  if (levelsAboveDeepest === 1) return 'report-header-level-2'
  return 'report-header-level-1'
}

function reportLink(
  scope: { categoryPath?: string; uncategorized?: boolean; month?: number; year?: number } = {},
) {
  return buildReportDrilldownHref(report.value, scope)
}

function rowLink(categoryPath: string | undefined, month?: number, year?: number) {
  if (categoryPath === 'Uncategorized') {
    return reportLink({ uncategorized: true, month, year })
  }
  if (categoryPath) {
    return reportLink({ categoryPath, month, year })
  }
  return reportLink({ month, year })
}
</script>

<template>
  <div class="table-responsive">
    <table
      class="table table-hover mb-0"
      data-test-id="report-table"
    >
      <caption class="visually-hidden">
        {{
          report.name
        }}
        for
        {{
          isMultiYear && report.startYear && report.endYear
            ? `${report.startYear}-${report.endYear}`
            : report.year
        }}
      </caption>
      <thead>
        <tr>
          <th scope="col">{{ report.categoryHeader ?? report.categoryRoot ?? 'Category' }}</th>
          <template v-if="report.hasMonthColumns">
            <th
              v-for="(month, monthIndex) in months"
              :key="month"
              scope="col"
              class="text-end"
            >
              <a
                v-if="props.drilldownEnabled"
                class="report-drilldown-link"
                :href="reportLink({ month: monthIndex + 1 })"
                target="_blank"
                rel="noopener"
                data-test-id="report-month-heading-drilldown"
                :aria-label="`Investigate ${month} for all categories in ${report.name}`"
                >{{ month }}</a
              >
              <template v-else>{{ month }}</template>
            </th>
          </template>
          <template v-else-if="isMultiYear">
            <th
              v-for="columnYear in yearColumns"
              :key="columnYear"
              scope="col"
              class="text-end"
            >
              <a
                v-if="props.drilldownEnabled"
                class="report-drilldown-link"
                :href="reportLink({ year: columnYear })"
                target="_blank"
                rel="noopener"
                data-test-id="report-year-heading-drilldown"
                :aria-label="`Investigate ${columnYear} for all categories in ${report.name}`"
                >{{ columnYear }}</a
              >
              <template v-else>{{ columnYear }}</template>
            </th>
          </template>
          <th
            scope="col"
            class="text-end"
          >
            Total
          </th>
          <th
            scope="col"
            class="text-end"
            :class="{ 'annual-percentage': !report.hasMonthColumns }"
          >
            {{ props.percentageLabel }}
          </th>
        </tr>
      </thead>
      <tbody>
        <tr v-if="!report.rows?.length">
          <td
            :colspan="report.hasMonthColumns ? 15 : isMultiYear ? yearColumns.length + 3 : 3"
            class="text-center py-4"
          >
            {{
              isMultiYear
                ? 'No data for this report and year range.'
                : 'No data for this report and year.'
            }}
          </td>
        </tr>
        <tr
          v-for="(row, index) in report.rows"
          :key="index"
          :class="getRowHeaderLevelClass(row.depth ?? 1, report.displayDepth ?? 1)"
          data-test-id="report-row"
        >
          <th
            scope="row"
            :style="{ paddingLeft: `${0.5 + Math.max(0, (row.depth ?? 1) - 1) * 1.5}rem` }"
          >
            <a
              v-if="props.drilldownEnabled"
              class="report-drilldown-link"
              :href="rowLink(row.categoryPath)"
              target="_blank"
              rel="noopener"
              data-test-id="report-row-drilldown"
              :aria-label="`Investigate annual transactions for ${row.categoryName}`"
              >{{ row.categoryName }}</a
            >
            <template v-else>{{ row.categoryName }}</template>
          </th>
          <template v-if="report.hasMonthColumns">
            <td
              v-for="(_, month) in months"
              :key="month"
              class="text-end text-nowrap"
            >
              <a
                v-if="props.drilldownEnabled && row.monthlyAmounts?.[month] != null"
                class="report-drilldown-link"
                :href="rowLink(row.categoryPath, month + 1)"
                target="_blank"
                rel="noopener"
                data-test-id="report-month-drilldown"
                :aria-label="`Investigate ${months[month]} transactions for ${row.categoryName}`"
                >{{ formatAmount(row.monthlyAmounts?.[month]) }}</a
              >
              <template v-else>{{ formatAmount(row.monthlyAmounts?.[month]) }}</template>
            </td>
          </template>
          <template v-else-if="isMultiYear">
            <td
              v-for="(columnYear, yearIndex) in yearColumns"
              :key="columnYear"
              class="text-end text-nowrap"
            >
              <a
                v-if="props.drilldownEnabled && row.yearlyAmounts?.[yearIndex] != null"
                class="report-drilldown-link"
                :href="rowLink(row.categoryPath, undefined, columnYear)"
                target="_blank"
                rel="noopener"
                data-test-id="report-year-drilldown"
                :aria-label="`Investigate ${columnYear} transactions for ${row.categoryName}`"
                >{{ formatAmount(row.yearlyAmounts?.[yearIndex]) }}</a
              >
              <template v-else>{{ formatAmount(row.yearlyAmounts?.[yearIndex]) }}</template>
            </td>
          </template>

          <td class="text-end text-nowrap">
            <a
              v-if="props.drilldownEnabled"
              class="report-drilldown-link"
              :href="rowLink(row.categoryPath)"
              target="_blank"
              rel="noopener"
              data-test-id="report-row-total-drilldown"
              :aria-label="`Investigate annual total for ${row.categoryName}`"
              >{{ formatAmount(row.annualTotal) }}</a
            >
            <template v-else>{{ formatAmount(row.annualTotal) }}</template>
          </td>
          <td class="text-end text-nowrap">
            <a
              v-if="props.drilldownEnabled && row.percentage != null"
              class="report-drilldown-link"
              :href="rowLink(row.categoryPath)"
              target="_blank"
              rel="noopener"
              data-test-id="report-row-percentage-drilldown"
              :aria-label="`Investigate transactions represented by ${row.categoryName} percentage`"
              >{{ formatPercentage(row.percentage) }}</a
            >
            <template v-else>{{ formatPercentage(row.percentage) }}</template>
          </td>
        </tr>
      </tbody>
      <tfoot class="fw-bold">
        <tr>
          <th scope="row">
            <a
              v-if="props.drilldownEnabled"
              class="report-drilldown-link"
              :href="reportLink()"
              target="_blank"
              rel="noopener"
              data-test-id="report-grand-total-label-drilldown"
              aria-label="Investigate annual transactions comprising the grand total"
              >{{ props.totalLabel }}</a
            >
            <template v-else>{{ props.totalLabel }}</template>
          </th>
          <template v-if="report.hasMonthColumns">
            <td
              v-for="(_, month) in months"
              :key="month"
              class="text-end text-nowrap"
            >
              <a
                v-if="props.drilldownEnabled && report.totals?.monthlyAmounts?.[month] != null"
                class="report-drilldown-link"
                :href="reportLink({ month: month + 1 })"
                target="_blank"
                rel="noopener"
                data-test-id="report-month-total-drilldown"
                :aria-label="`Investigate ${months[month]} grand-total transactions`"
                >{{ formatAmount(report.totals?.monthlyAmounts?.[month]) }}</a
              >
              <template v-else>{{ formatAmount(report.totals?.monthlyAmounts?.[month]) }}</template>
            </td>
          </template>
          <template v-else-if="isMultiYear">
            <td
              v-for="(footerYear, yearIndex) in yearColumns"
              :key="footerYear"
              class="text-end text-nowrap"
            >
              <a
                v-if="props.drilldownEnabled"
                class="report-drilldown-link"
                :href="reportLink({ year: footerYear })"
                target="_blank"
                rel="noopener"
                data-test-id="report-year-total-drilldown"
                :aria-label="`Investigate ${footerYear} grand-total transactions`"
                >{{ formatAmount(report.totals?.yearlyAmounts?.[yearIndex]) }}</a
              >
              <template v-else>{{
                formatAmount(report.totals?.yearlyAmounts?.[yearIndex])
              }}</template>
            </td>
          </template>
          <td
            class="text-end text-nowrap"
            data-test-id="report-grand-total"
          >
            <a
              v-if="props.drilldownEnabled"
              class="report-drilldown-link"
              :href="reportLink()"
              target="_blank"
              rel="noopener"
              data-test-id="report-grand-total-drilldown"
              aria-label="Investigate annual transactions comprising the grand total"
              >{{ formatAmount(report.totals?.annualTotal) }}</a
            >
            <template v-else>{{ formatAmount(report.totals?.annualTotal) }}</template>
          </td>
          <td
            class="text-end text-nowrap"
            data-test-id="report-grand-percentage"
          >
            <a
              v-if="props.drilldownEnabled && report.totals?.percentage != null"
              class="report-drilldown-link"
              :href="reportLink()"
              target="_blank"
              rel="noopener"
              data-test-id="report-grand-percentage-drilldown"
              aria-label="Investigate annual transactions comprising the grand-total percentage"
              >{{ formatPercentage(report.totals?.percentage) }}</a
            >
            <template v-else>{{ formatPercentage(report.totals?.percentage) }}</template>
          </td>
        </tr>
      </tfoot>
    </table>
  </div>
</template>

<style scoped>
.report-drilldown-link {
  color: inherit;
  text-decoration: none;
}

.table th:has(> a.report-drilldown-link):hover,
.table td:has(> a.report-drilldown-link):hover {
  background-color: rgba(var(--bs-primary-rgb), 0.25);
}

.report-header-level-4,
.report-header-level-4 th,
.report-header-level-4 td {
  background-color: #fff3cd;
}
.report-header-level-4 th {
  font-weight: 700;
}
.report-header-level-3,
.report-header-level-3 th,
.report-header-level-3 td {
  background-color: #f8f9fa;
}
.report-header-level-3 th {
  font-weight: 600;
}
.report-header-level-2 th {
  font-weight: 700;
}
.report-header-level-1 th {
  font-weight: 400;
}
.annual-percentage {
  width: 1%;
  white-space: nowrap;
  padding-left: 2rem;
}
</style>
