<script setup lang="ts">
/**
 * Edits and validates all fields of a built-in-derived or custom report draft.
 */
import { CustomReportDefinitionEditDto, type IProblemDetails } from '~/utils/apiclient'

interface Props {
  /** Current editable report definition. */
  modelValue: CustomReportDefinitionEditDto
  /** Whether the source report already exists as a custom definition. */
  isCustom: boolean
  /** Whether the current workspace role may save or delete the definition. */
  canSave: boolean
  /** Whether preview calculation is pending. */
  loading?: boolean
  /** Whether save is pending. */
  saving?: boolean
  /** API validation or request problem to display without discarding the draft. */
  problem?: IProblemDetails
}

const props = withDefaults(defineProps<Props>(), {
  loading: false,
  saving: false,
  problem: undefined,
})

const emit = defineEmits<{
  /** Emits each draft change as an API-compatible definition. */
  'update:modelValue': [value: CustomReportDefinitionEditDto]
  /** Calculates the current draft without persisting it. */
  preview: [value: CustomReportDefinitionEditDto]
  /** Persists the current draft. */
  save: [value: CustomReportDefinitionEditDto]
  /** Restores the last saved definition. */
  revert: []
  /** Requests custom report deletion. */
  delete: []
  /** Closes the editor without persistence. */
  cancel: []
}>()

const draft = ref(new CustomReportDefinitionEditDto())
const validationError = ref('')

watch(
  () => props.modelValue,
  (value) => {
    draft.value = new CustomReportDefinitionEditDto({
      id: value.id ?? '',
      name: value.name ?? '',
      categoryScope: value.categoryScope ?? '',
      categoryColumnHeader: value.categoryColumnHeader ?? '',
      defaultDepth: value.defaultDepth ?? 1,
      hasMonthColumns: value.hasMonthColumns ?? false,
      includesUncategorized: value.includesUncategorized ?? false,
      sortDescending: value.sortDescending ?? false,
    })
    validationError.value = ''
  },
  { immediate: true, deep: true },
)

function cloneDraft(trim = false): CustomReportDefinitionEditDto {
  const text = (value?: string) => (trim ? (value ?? '').trim() : (value ?? ''))
  return new CustomReportDefinitionEditDto({
    id: text(draft.value.id),
    name: text(draft.value.name),
    categoryScope: text(draft.value.categoryScope),
    categoryColumnHeader: text(draft.value.categoryColumnHeader),
    defaultDepth: draft.value.defaultDepth ?? 1,
    hasMonthColumns: draft.value.hasMonthColumns ?? false,
    includesUncategorized: draft.value.includesUncategorized ?? false,
    sortDescending: draft.value.sortDescending ?? false,
  })
}

/** Updates the parent draft after a form field changes. */
function updateDraft() {
  validationError.value = ''
  draft.value.id = (draft.value.id ?? '').toLowerCase()
  emit('update:modelValue', cloneDraft())
}

/** Applies the category scope as the conventional column heading on blur. */
function normalizeCategoryHeader() {
  const scope = (draft.value.categoryScope ?? '').trim()
  draft.value.categoryColumnHeader = scope === '*' ? 'Category' : scope
  updateDraft()
}

/** Validates client-side constraints shared with the backend contract. */
function validate(): CustomReportDefinitionEditDto | undefined {
  const value = cloneDraft(true)
  if (!/^c-[a-z0-9]+(?:-[a-z0-9]+)*$/.test(value.id ?? '') || (value.id?.length ?? 0) > 100) {
    validationError.value =
      'Report ID must start with c- and use lowercase letters, numbers, and single hyphens.'
    return undefined
  }
  if (!(value.name ?? '') || (value.name?.length ?? 0) > 100) {
    validationError.value = 'Report name is required and cannot exceed 100 characters.'
    return undefined
  }
  if (!(value.categoryScope ?? '') || (value.categoryScope?.length ?? 0) > 200) {
    validationError.value = 'Category scope is required and cannot exceed 200 characters.'
    return undefined
  }
  if (!(value.categoryColumnHeader ?? '') || (value.categoryColumnHeader?.length ?? 0) > 100) {
    validationError.value = 'Category column header is required and cannot exceed 100 characters.'
    return undefined
  }
  const depth = value.defaultDepth ?? 0
  if (!Number.isInteger(depth) || depth < 1 || depth > 4) {
    validationError.value = 'Display depth must be between 1 and 4.'
    return undefined
  }
  validationError.value = ''
  return value
}

/** Emits a validated unsaved preview request. */
function preview() {
  const value = validate()
  if (value) emit('preview', value)
}

/** Emits a validated save request. */
function save() {
  if (!props.canSave) return
  const value = validate()
  if (value) emit('save', value)
}
</script>

<template>
  <section
    class="card mt-3 mb-4"
    data-test-id="custom-report-editor"
  >
    <div class="card-body">
      <h2 class="h5 mb-3">{{ isCustom ? 'Edit Custom Report' : 'Create Custom Report' }}</h2>

      <div
        v-if="!canSave"
        class="alert alert-info"
        data-test-id="viewer-notice"
      >
        Viewers can edit and preview this draft, but cannot save or delete report definitions.
      </div>

      <ErrorDisplay
        :show="!!problem"
        :problem="problem"
        class="mb-3"
      />
      <div
        v-if="validationError"
        class="alert alert-danger"
        data-test-id="validation-error"
      >
        {{ validationError }}
      </div>

      <div class="row g-3">
        <div class="col-md-6">
          <label
            for="custom-report-name"
            class="form-label"
            >Name</label
          >
          <input
            id="custom-report-name"
            v-model="draft.name"
            class="form-control"
            maxlength="100"
            :disabled="loading || saving"
            data-test-id="name"
            @input="updateDraft"
          />
        </div>
        <div class="col-md-6">
          <label
            for="custom-report-id"
            class="form-label"
            >Report ID</label
          >
          <input
            id="custom-report-id"
            v-model="draft.id"
            class="form-control"
            maxlength="100"
            :disabled="loading || saving"
            data-test-id="report-id"
            @input="updateDraft"
          />
        </div>
        <div class="col-md-6">
          <label
            for="custom-report-category-scope"
            class="form-label"
            >Category Scope</label
          >
          <input
            id="custom-report-category-scope"
            v-model="draft.categoryScope"
            class="form-control"
            maxlength="200"
            :disabled="loading || saving"
            data-test-id="category-scope"
            @input="updateDraft"
            @blur="normalizeCategoryHeader"
          />
          <div class="form-text">Use *, Expenses, or a category root such as Home:Utilities.</div>
        </div>
        <div class="col-md-6">
          <label
            for="custom-report-category-header"
            class="form-label"
            >Category Column Header</label
          >
          <input
            id="custom-report-category-header"
            v-model="draft.categoryColumnHeader"
            class="form-control"
            maxlength="100"
            :disabled="loading || saving"
            data-test-id="category-header"
            @input="updateDraft"
          />
        </div>
        <div class="col-md-3">
          <label
            for="custom-report-default-depth"
            class="form-label"
            >Default Depth</label
          >
          <select
            id="custom-report-default-depth"
            v-model.number="draft.defaultDepth"
            class="form-select"
            :disabled="loading || saving"
            data-test-id="default-depth"
            @change="updateDraft"
          >
            <option
              v-for="depth in 4"
              :key="depth"
              :value="depth"
            >
              {{ depth }}
            </option>
          </select>
        </div>
        <div class="col-md-3 d-flex align-items-end">
          <div class="form-check">
            <input
              id="custom-report-month-columns"
              v-model="draft.hasMonthColumns"
              class="form-check-input"
              type="checkbox"
              :disabled="loading || saving"
              data-test-id="month-columns"
              @change="updateDraft"
            />
            <label
              class="form-check-label"
              for="custom-report-month-columns"
              >Monthly columns</label
            >
          </div>
        </div>
        <div class="col-md-3 d-flex align-items-end">
          <div class="form-check">
            <input
              id="custom-report-uncategorized"
              v-model="draft.includesUncategorized"
              class="form-check-input"
              type="checkbox"
              :disabled="loading || saving"
              data-test-id="include-uncategorized"
              @change="updateDraft"
            />
            <label
              class="form-check-label"
              for="custom-report-uncategorized"
              >Include uncategorized</label
            >
          </div>
        </div>
        <div class="col-md-3 d-flex align-items-end">
          <div class="form-check">
            <input
              id="custom-report-sort-descending"
              v-model="draft.sortDescending"
              class="form-check-input"
              type="checkbox"
              :disabled="loading || saving"
              data-test-id="sort-descending"
              @change="updateDraft"
            />
            <label
              class="form-check-label"
              for="custom-report-sort-descending"
              >Sort descending</label
            >
          </div>
        </div>
      </div>

      <div class="d-flex flex-wrap gap-2 mt-4">
        <button
          type="button"
          class="btn btn-outline-primary"
          :disabled="loading || saving"
          data-test-id="preview-button"
          @click="preview"
        >
          <BaseSpinner
            v-if="loading"
            size="sm"
            class="me-1"
          />
          {{ loading ? 'Previewing...' : 'Preview' }}
        </button>
        <button
          v-if="canSave"
          type="button"
          class="btn btn-primary"
          :disabled="loading || saving"
          data-test-id="save-button"
          @click="save"
        >
          <BaseSpinner
            v-if="saving"
            size="sm"
            class="me-1"
          />
          {{ saving ? 'Saving...' : 'Save' }}
        </button>
        <button
          type="button"
          class="btn btn-secondary"
          :disabled="loading || saving"
          data-test-id="revert-button"
          @click="emit('revert')"
        >
          Revert
        </button>
        <button
          type="button"
          class="btn btn-link"
          :disabled="loading || saving"
          data-test-id="cancel-button"
          @click="emit('cancel')"
        >
          Cancel
        </button>
        <button
          v-if="canSave && isCustom"
          type="button"
          class="btn btn-outline-danger ms-auto"
          :disabled="loading || saving"
          data-test-id="delete-button"
          @click="emit('delete')"
        >
          Delete
        </button>
      </div>
    </div>
  </section>
</template>
