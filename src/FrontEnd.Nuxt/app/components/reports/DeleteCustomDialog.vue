<script setup lang="ts">
/**
 * Confirms permanent deletion of the selected custom report definition.
 */
interface Props {
  /** Whether the dialog is visible. */
  show: boolean
  /** Display name of the report being deleted. */
  reportName: string
  /** Whether deletion is in progress. */
  loading: boolean
}

const props = defineProps<Props>()
const emit = defineEmits<{
  /** Requests dialog visibility changes. */
  'update:show': [value: boolean]
  /** Confirms permanent deletion. */
  confirm: []
}>()

const cancelButton = ref<HTMLButtonElement | null>(null)

watch(
  () => props.show,
  async (show) => {
    if (show) {
      await nextTick()
      cancelButton.value?.focus()
    }
  },
)

function setShow(show: boolean) {
  if (!props.loading) emit('update:show', show)
}
</script>

<template>
  <ModalDialog
    :show="show"
    title="Delete Custom Report"
    :loading="loading"
    test-id="delete-custom-report-dialog"
    @update:show="setShow"
  >
    <p>
      Permanently delete <strong>{{ reportName }}</strong>? This action cannot be undone.
    </p>
    <template #footer>
      <button
        ref="cancelButton"
        type="button"
        class="btn btn-secondary"
        :disabled="loading"
        data-test-id="cancel-button"
        @click="setShow(false)"
      >
        Cancel
      </button>
      <button
        type="button"
        class="btn btn-danger"
        :disabled="loading"
        data-test-id="confirm-button"
        @click="emit('confirm')"
      >
        <BaseSpinner
          v-if="loading"
          size="sm"
          class="me-1"
        />
        {{ loading ? 'Deleting...' : 'Delete' }}
      </button>
    </template>
  </ModalDialog>
</template>
