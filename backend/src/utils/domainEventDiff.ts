// Shared helper for "alteração" domain events: computes exactly which fields
// changed value (not which fields were merely present in an update request)
// and returns each as { field, oldValue, newValue } so every alteration event
// in the catalog describes changes the same way.

export interface FieldChange {
  field: string;
  oldValue: unknown;
  newValue: unknown;
}

export interface ComputeFieldChangesOptions {
  // Fields backed by a MySQL DECIMAL column come back from mysql2 as strings
  // (e.g. "1000.00") while an API payload sends a JS number (1000) — list
  // those fields here so they're compared numerically instead of by string
  // equality. Do NOT list arbitrary text/code fields here: a code like "007"
  // vs "07" are genuinely different strings even though they're numerically
  // equal, and treating them as equal would silently hide a real change.
  numericFields?: string[];
  // Fields backed by a DATE/DATETIME column may come back as a JS Date while
  // an API payload sends an ISO date string — list those fields here so both
  // sides are compared by parsed timestamp instead of raw type/format.
  dateFields?: string[];
}

function normalize(
  field: string,
  value: unknown,
  numericFields: Set<string>,
  dateFields: Set<string>,
): unknown {
  if (value === undefined || value === null || value === '') return null;

  if (dateFields.has(field)) {
    const time = new Date(value as string | number | Date).getTime();
    return Number.isNaN(time) ? value : time;
  }

  if (numericFields.has(field) && (typeof value === 'string' || typeof value === 'number')) {
    const n = Number(value);
    return Number.isNaN(n) ? value : n;
  }

  return value;
}

/**
 * Compares `before` (the row as it was) against `after` (the update payload)
 * for the given field names and returns only the ones whose value actually
 * changed. Fields not present in `after` are ignored — this function answers
 * "what really changed", not "what was sent".
 */
export function computeFieldChanges(
  before: Record<string, any>,
  after: Record<string, any>,
  fields: string[],
  options: ComputeFieldChangesOptions = {},
): FieldChange[] {
  const numericFields = new Set(options.numericFields ?? []);
  const dateFields = new Set(options.dateFields ?? []);
  const changes: FieldChange[] = [];

  for (const field of fields) {
    if (!(field in after)) continue;

    const oldNormalized = normalize(field, before[field], numericFields, dateFields);
    const newNormalized = normalize(field, after[field], numericFields, dateFields);

    if (oldNormalized !== newNormalized) {
      changes.push({
        field,
        oldValue: before[field] ?? null,
        newValue: after[field] ?? null,
      });
    }
  }

  return changes;
}
