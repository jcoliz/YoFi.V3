<script setup lang="ts">
import {
  ArcElement,
  BarElement,
  CategoryScale,
  Chart as ChartJS,
  DoughnutController,
  BarController,
  Legend,
  LineController,
  LineElement,
  LinearScale,
  PointElement,
  Tooltip,
  type ChartData,
  type ChartOptions,
  type TooltipItem,
} from 'chart.js'
import { Bar, Doughnut, Line } from 'vue-chartjs'
import type { ReportChartModel } from '~/utils/reportChart'

interface Props {
  /** Valid, non-empty chart presentation model. */
  model: ReportChartModel
}

/**
 * Renders one report chart with responsive dimensions, legends, and non-navigating tooltips.
 */
const props = defineProps<Props>()

ChartJS.register(
  ArcElement,
  BarElement,
  BarController,
  CategoryScale,
  DoughnutController,
  Legend,
  LineController,
  LineElement,
  LinearScale,
  PointElement,
  Tooltip,
)

const currency = new Intl.NumberFormat('en-US', {
  style: 'currency',
  currency: 'USD',
  minimumFractionDigits: 0,
  maximumFractionDigits: 0,
})

const chartValue = (value: number) => (props.model.invertValues ? -value : value)

const doughnutData = computed<ChartData<'doughnut', number[], string>>(() => ({
  labels: props.model.labels,
  datasets: [
    {
      data: props.model.entries.map((entry) => Math.abs(entry.values[0] ?? 0)),
      backgroundColor: props.model.entries.map((entry) => entry.color),
      borderWidth: 0,
    },
  ],
}))

const barData = computed<ChartData<'bar', number[], string>>(() => ({
  labels: props.model.labels,
  datasets: [
    {
      data: props.model.entries.map((entry) => chartValue(entry.values[0] ?? 0)),
      backgroundColor: props.model.entries.map((entry) => entry.color),
      borderColor: props.model.entries.map((entry) => entry.color),
      borderWidth: 0,
    },
  ],
}))

const lineData = computed<ChartData<'line', number[], string>>(() => ({
  labels: props.model.labels,
  datasets: props.model.entries.map((entry) => ({
    label: entry.label,
    data: entry.values.map(chartValue),
    borderColor: entry.color,
    backgroundColor: entry.color,
    pointBackgroundColor: entry.color,
    pointBorderColor: entry.color,
    tension: 0,
  })),
}))

const commonOptions = {
  responsive: true,
  maintainAspectRatio: false,
  layout: {
    padding: props.model.type === 'doughnut'
      ? { top: 4, right: 4, bottom: 4, left: 4 }
      : 0,
  },
  ...(props.model.type === 'doughnut'
    ? {
        cutout: '50%',
        radius: '100%',
      }
    : {}),
  interaction: {
    intersect: false,
  },
  plugins: {
    legend: {
      display: true,
      position: 'bottom',
      labels:
        props.model.type === 'bar'
          ? {
              generateLabels: () =>
                props.model.entries.map((entry, index) => ({
                  text: entry.label,
                  fillStyle: entry.color,
                  strokeStyle: entry.color,
                  lineWidth: 0,
                  hidden: false,
                  index,
                })),
            }
          : undefined,
    },
    tooltip: {
      callbacks: {
        label: (context: TooltipItem<'line' | 'bar' | 'doughnut'>) => {
          const label = context.dataset.label ?? props.model.entries[context.dataIndex]?.label ?? ''
          const value =
            props.model.type === 'doughnut'
              ? (props.model.entries[context.dataIndex]?.values[0] ?? 0)
              : props.model.type === 'line'
                ? (props.model.entries[context.datasetIndex]?.values[context.dataIndex] ?? 0)
                : (props.model.entries[context.dataIndex]?.values[0] ?? 0)
          return `${label}: ${currency.format(Number(value))}`
        },
      },
    },
  },
  scales:
    props.model.type === 'doughnut'
      ? undefined
      : {
          x: {
            grid: {
              color: '#dee2e6',
            },
          },
          y: {
            beginAtZero: true,
            grid: {
              color: '#dee2e6',
            },
            ticks: {
              callback: (value: number | string) => currency.format(Number(value)),
            },
          },
        },
} satisfies ChartOptions<'line' | 'bar' | 'doughnut'>
</script>

<template>
  <div
    class="report-chart-container"
    :class="{ 'report-doughnut-chart': props.model.type === 'doughnut' }"
    data-test-id="report-chart"
    :data-chart-type="props.model.type"
  >
    <Doughnut
      v-if="props.model.type === 'doughnut'"
      :data="doughnutData"
      :options="commonOptions"
      role="img"
      :aria-label="`${props.model.labels.join(', ')} donut chart`"
    />
    <Bar
      v-else-if="props.model.type === 'bar'"
      :data="barData"
      :options="commonOptions"
      role="img"
      :aria-label="`${props.model.labels.join(', ')} bar chart`"
    />
    <Line
      v-else
      :data="lineData"
      :options="commonOptions"
      role="img"
      :aria-label="`Report line chart`"
    />
  </div>
</template>

<style scoped>
.report-chart-container {
  position: relative;
  min-width: 0;
  height: 300px;
  width: 100%;
}

.report-doughnut-chart {
  height: 360px;
}
</style>
