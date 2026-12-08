import React, { useState } from 'react';
import { Plus, Trash2 } from 'lucide-react';

interface Row {
  id: number;
  key: string;
  value: string;
}

interface KeyValueEditorProps {
  /** Current value as a JSON object string (e.g. '{"a":"1"}'), or '' when empty. */
  value: string;
  onChange: (jsonValue: string) => void;
  keyPlaceholder?: string;
  valuePlaceholder?: string;
  addLabel?: string;
  emptyHint?: string;
  /** When true, a comma-separated Valor is stored as an array (e.g. "1,2,3" → [1,2,3]). */
  arrayValues?: boolean;
}

function parseInitialRows(value: string): Row[] {
  if (!value || !value.trim()) return [];
  try {
    const obj = JSON.parse(value);
    if (!obj || typeof obj !== 'object' || Array.isArray(obj)) return [];
    let nextId = 0;
    return Object.entries(obj).map(([key, v]) => ({
      id: nextId++,
      key,
      value: Array.isArray(v) ? v.join(', ') : String(v),
    }));
  } catch {
    return [];
  }
}

function rowsToJson(rows: Row[], arrayValues?: boolean): string {
  const entries = rows
    .filter((r) => r.key.trim())
    .map((r) => {
      if (arrayValues && r.value.includes(',')) {
        return [r.key.trim(), r.value.split(',').map((v) => v.trim()).filter(Boolean)] as const;
      }
      return [r.key.trim(), r.value] as const;
    });
  if (entries.length === 0) return '';
  return JSON.stringify(Object.fromEntries(entries));
}

/**
 * "Add field" style key/value list editor (Nome/Valor rows), replacing raw
 * JSON textareas — a typo here can't produce invalid JSON. Always emits a
 * plain JSON object string via onChange, so callers/backend contracts are
 * unchanged.
 */
export const KeyValueEditor: React.FC<KeyValueEditorProps> = ({
  value, onChange, keyPlaceholder = 'Nome', valuePlaceholder = 'Valor',
  addLabel = 'Adicionar campo', emptyHint, arrayValues,
}) => {
  const [rows, setRows] = useState<Row[]>(() => parseInitialRows(value));
  const nextIdRef = React.useRef(rows.length);

  const emit = (next: Row[]) => {
    setRows(next);
    onChange(rowsToJson(next, arrayValues));
  };

  const addRow = () => {
    nextIdRef.current += 1;
    emit([...rows, { id: nextIdRef.current, key: '', value: '' }]);
  };

  const updateRow = (id: number, field: 'key' | 'value', text: string) => {
    emit(rows.map((r) => (r.id === id ? { ...r, [field]: text } : r)));
  };

  const removeRow = (id: number) => {
    emit(rows.filter((r) => r.id !== id));
  };

  return (
    <div className="space-y-2">
      {rows.length === 0 && emptyHint && (
        <p className="text-xs text-muted-foreground italic">{emptyHint}</p>
      )}
      {rows.map((row, index) => (
        <div key={row.id} className="flex items-center gap-2">
          <input
            type="text" value={row.key} onChange={(e) => updateRow(row.id, 'key', e.target.value)}
            placeholder={keyPlaceholder}
            aria-label={`Chave ${index + 1}`}
            className="flex-1 text-xs font-mono border border-border rounded-lg px-3 py-2 focus:ring-1 focus:ring-primary focus:border-primary"
          />
          <input
            type="text" value={row.value} onChange={(e) => updateRow(row.id, 'value', e.target.value)}
            placeholder={valuePlaceholder}
            aria-label={`Valor ${index + 1}`}
            className="flex-1 text-xs font-mono border border-border rounded-lg px-3 py-2 focus:ring-1 focus:ring-primary focus:border-primary"
          />
          <button type="button" onClick={() => removeRow(row.id)} aria-label={`Remover campo ${index + 1}`}
            className="p-2 text-muted-foreground hover:text-danger hover:bg-red-50 rounded-lg transition flex-shrink-0">
            <Trash2 className="w-3.5 h-3.5" aria-hidden="true" />
          </button>
        </div>
      ))}
      <button type="button" onClick={addRow}
        className="flex items-center gap-1.5 text-xs font-semibold text-primary hover:text-primary/80">
        <Plus className="w-3.5 h-3.5" /> {addLabel}
      </button>
    </div>
  );
};
