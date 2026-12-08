import React, { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react';
import { listPreferencesService, type TablePreference } from '../../services/listPreferencesService';
import { notify } from './Toast';

// ─── Exibição das tabelas guardada na conta ───────────────────────────────────
// O provedor (no layout autenticado) lê as preferências uma vez. Mudou → aplica
// na hora e grava; se a gravação falhar, a escolha vale até sair, com um aviso.
// Sem provedor (ex.: testes isolados), a tabela guarda a escolha só na memória.

export const DEFAULT_TABLE_PREFERENCE: TablePreference = Object.freeze({ hiddenColumns: [], density: 'comfortable' }) as TablePreference;

interface ContextValue {
  prefs: Record<string, TablePreference>;
  save: (tableKey: string, pref: TablePreference) => void;
}

const TablePreferencesContext = createContext<ContextValue | null>(null);

export const TablePreferencesProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [prefs, setPrefs] = useState<Record<string, TablePreference>>({});
  const warned = useRef(false);

  useEffect(() => {
    let cancelled = false;
    listPreferencesService.getTablePreferences()
      .then(res => { if (!cancelled) setPrefs(prev => ({ ...(res.data?.data ?? {}), ...prev })); })
      .catch(() => { /* sem preferências salvas: padrão */ });
    return () => { cancelled = true; };
  }, []);

  const save = useCallback((tableKey: string, pref: TablePreference) => {
    setPrefs(prev => ({ ...prev, [tableKey]: pref }));
    listPreferencesService.saveTablePreference(tableKey, pref).catch(() => {
      if (warned.current) return;
      warned.current = true;
      notify.warning('Não foi possível guardar a exibição da tabela na sua conta. Ela vale até você sair.', { id: 'preferencias-tabela' });
    });
  }, []);

  const value = useMemo(() => ({ prefs, save }), [prefs, save]);
  return <TablePreferencesContext.Provider value={value}>{children}</TablePreferencesContext.Provider>;
};

/** Preferência de uma tabela (colunas ocultas e densidade) e como alterá-la. */
export function useTablePreference(tableKey: string | undefined): [TablePreference, (next: TablePreference) => void] {
  const ctx = useContext(TablePreferencesContext);
  const [local, setLocal] = useState<TablePreference>(DEFAULT_TABLE_PREFERENCE);
  if (!tableKey) return [DEFAULT_TABLE_PREFERENCE, () => undefined];
  if (!ctx) return [local, setLocal];
  return [ctx.prefs[tableKey] ?? DEFAULT_TABLE_PREFERENCE, next => ctx.save(tableKey, next)];
}
