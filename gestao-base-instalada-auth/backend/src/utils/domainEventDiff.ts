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
  // Fields backed by a DATE column (no time) may come back as a JS Date while
  // an API payload sends "YYYY-MM-DD" — list those fields here so both sides
  // are compared by CALENDAR DAY. (Comparing timestamps made "2026-01-31" from
  // the payload — UTC midnight — differ from the DB value — midnight at -03:00 —
  // and reported a change that did not happen.)
  dateFields?: string[];
  // Fields backed by a TINYINT(1) column come back as 0/1 while the update sends
  // true/false — compared as booleans (reenviar monitoramento = 1 como `true`
  // gerava "ciclo.alterado" sem mudança).
  booleanFields?: string[];
}

function toBoolean(value: unknown): unknown {
  if (value === true || value === 1 || value === '1' || value === 'SIM' || value === 'true') return true;
  if (value === false || value === 0 || value === '0' || value === 'NAO' || value === 'false') return false;
  return value;
}

/** Offset da conexão MySQL (config/db.ts: timezone '-03:00'). */
const DB_OFFSET_MS = -3 * 60 * 60 * 1000;

/** Dia de calendário "YYYY-MM-DD" de um valor DATE (Date do driver ou texto). */
export function calendarDay(value: unknown): unknown {
  if (value instanceof Date) {
    return Number.isNaN(value.getTime()) ? value : new Date(value.getTime() + DB_OFFSET_MS).toISOString().slice(0, 10);
  }
  const text = String(value);
  // Só "YYYY-MM-DD" puro é um dia; texto com hora é um instante (tratado como o Date acima).
  if (/^\d{4}-\d{2}-\d{2}$/.test(text)) return text;
  const d = new Date(text);
  return Number.isNaN(d.getTime()) ? value : new Date(d.getTime() + DB_OFFSET_MS).toISOString().slice(0, 10);
}

function normalize(
  field: string,
  value: unknown,
  numericFields: Set<string>,
  dateFields: Set<string>,
  booleanFields: Set<string> = new Set(),
): unknown {
  if (value === undefined || value === null || value === '') return null;

  if (dateFields.has(field)) return calendarDay(value);

  if (booleanFields.has(field)) return toBoolean(value);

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
  const booleanFields = new Set(options.booleanFields ?? []);
  const changes: FieldChange[] = [];

  for (const field of fields) {
    if (!(field in after)) continue;

    const oldNormalized = normalize(field, before[field], numericFields, dateFields, booleanFields);
    const newNormalized = normalize(field, after[field], numericFields, dateFields, booleanFields);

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
