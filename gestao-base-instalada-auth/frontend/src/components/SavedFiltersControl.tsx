import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useLocation, useNavigationType } from 'react-router-dom';
import { Bookmark, BookmarkPlus, Check, Pencil, Settings2, Star, Trash2 } from 'lucide-react';
import { AppModal } from './AppModal';
import { ConfirmDialog } from './ConfirmDialog';
import {
  Button, DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuLabel, DropdownMenuSeparator,
  DropdownMenuTrigger, Field, IconButton, Input, notify,
} from './ui';
import { listPreferencesService, type SavedFilter } from '../services/listPreferencesService';
import { toApiError } from '../services/apiError';
import { isReturnNavigation } from '../navigation/backNavigation';

// ─── Filtros salvos na conta ──────────────────────────────────────────────────
// Salva a consulta APLICADA (no formato do endereço) com um nome único na tela e,
// opcionalmente, como padrão da tela. O padrão só vale ao abrir a tela sem filtros
// no endereço e sem ser um retorno ("Voltar" restaura o que estava).

export interface SavedFiltersControlProps {
  /** Chave da tela (ex.: "base-instalada-geral"). */
  screenKey: string;
  /** Consulta dos filtros aplicados agora, sem "?" ("" = sem filtros). */
  currentQuery: string;
  /** Aplica uma consulta salva (troca todos os filtros da tela). */
  onApply: (query: string) => void;
}

export const SAVED_FILTER_LIMIT_PER_SCREEN = 20;

export const SavedFiltersControl: React.FC<SavedFiltersControlProps> = ({ screenKey, currentQuery, onApply }) => {
  const location = useLocation();
  const navigationType = useNavigationType();
  const [filters, setFilters] = useState<SavedFilter[]>([]);
  const [saveOpen, setSaveOpen] = useState(false);
  const [manageOpen, setManageOpen] = useState(false);
  const defaultApplied = useRef(false);
  // Decidido na abertura da tela: o padrão só entra se ela abriu sem filtros e não foi um retorno.
  const openedClean = useRef(!currentQuery && !isReturnNavigation(location, navigationType));

  const reload = useCallback(async () => {
    try {
      const res = await listPreferencesService.listSavedFilters(screenKey);
      const list = res.data?.data;
      setFilters(Array.isArray(list) ? list : []);
    } catch {
      setFilters([]);
    }
  }, [screenKey]);

  useEffect(() => { void reload(); }, [reload]);

  useEffect(() => {
    if (defaultApplied.current || !openedClean.current) return;
    const preferred = filters.find(f => f.isDefault);
    if (!preferred) return;
    defaultApplied.current = true;
    onApply(preferred.query);
  }, [filters, onApply]);

  const active = filters.find(f => f.query === currentQuery && currentQuery !== '');

  return (
    <>
      <DropdownMenu modal={false}>
        <DropdownMenuTrigger asChild>
          <Button variant="ghost" size="sm" leftIcon={<Bookmark className="h-4 w-4" aria-hidden="true" />}>
            {active ? `Filtro: ${active.name}` : 'Filtros salvos'}
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="start">
          {filters.length > 0 && <DropdownMenuLabel>Meus filtros</DropdownMenuLabel>}
          {filters.map(f => (
            <DropdownMenuItem
              key={f.id}
              icon={f.id === active?.id ? <Check aria-hidden="true" /> : <span className="w-4" aria-hidden="true" />}
              onSelect={() => onApply(f.query)}
            >
              {f.name}{f.isDefault ? ' (padrão)' : ''}
            </DropdownMenuItem>
          ))}
          {filters.length === 0 && (
            <p className="px-2.5 py-1.5 text-sm text-slate-600">Nenhum filtro salvo nesta tela.</p>
          )}
          <DropdownMenuSeparator />
          <DropdownMenuItem
            icon={<BookmarkPlus aria-hidden="true" />}
            disabled={!currentQuery}
            onSelect={() => setSaveOpen(true)}
          >
            {currentQuery ? 'Salvar filtro atual…' : 'Salvar filtro atual (aplique um filtro antes)'}
          </DropdownMenuItem>
          {filters.length > 0 && (
            <DropdownMenuItem icon={<Settings2 aria-hidden="true" />} onSelect={() => setManageOpen(true)}>
              Gerenciar filtros…
            </DropdownMenuItem>
          )}
        </DropdownMenuContent>
      </DropdownMenu>

      <SaveFilterDialog
        open={saveOpen}
        screenKey={screenKey}
        query={currentQuery}
        atLimit={filters.length >= SAVED_FILTER_LIMIT_PER_SCREEN}
        onClose={() => setSaveOpen(false)}
        onSaved={() => { setSaveOpen(false); void reload(); }}
      />
      <ManageFiltersDialog
        open={manageOpen}
        filters={filters}
        onClose={() => setManageOpen(false)}
        onChanged={() => void reload()}
      />
    </>
  );
};

// ─── Salvar ──────────────────────────────────────────────────────────────────

const SaveFilterDialog: React.FC<{
  open: boolean; screenKey: string; query: string; atLimit: boolean;
  onClose: () => void; onSaved: () => void;
}> = ({ open, screenKey, query, atLimit, onClose, onSaved }) => {
  const [name, setName] = useState('');
  const [isDefault, setIsDefault] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => { if (open) { setName(''); setIsDefault(false); setError(null); } }, [open]);

  const save = async () => {
    if (!name.trim()) { setError('Informe o nome do filtro.'); return; }
    setSaving(true);
    try {
      await listPreferencesService.createSavedFilter({ screen: screenKey, name: name.trim(), query, isDefault });
      notify.success('Filtro salvo.');
      onSaved();
    } catch (err) {
      const apiError = toApiError(err, 'Não foi possível salvar o filtro.');
      setError(apiError.fieldErrors.name ?? apiError.message);
    } finally {
      setSaving(false);
    }
  };

  return (
    <AppModal
      open={open}
      onClose={onClose}
      title="Salvar filtro"
      description="Guarda os filtros aplicados agora, para reaplicar com um clique."
      footer={(
        <>
          <Button variant="secondary" onClick={onClose}>Cancelar</Button>
          <Button onClick={() => void save()} loading={saving} disabled={atLimit}>Salvar filtro</Button>
        </>
      )}
    >
      <form className="space-y-3" onSubmit={e => { e.preventDefault(); void save(); }}>
        {atLimit && (
          <p role="alert" className="rounded-lg border border-warning-border bg-warning-bg px-3 py-2 text-sm text-warning-fg">
            Limite de {SAVED_FILTER_LIMIT_PER_SCREEN} filtros nesta tela. Exclua algum em "Gerenciar filtros" para salvar outro.
          </p>
        )}
        <Field label="Nome do filtro" required error={error ?? undefined}>
          <Input value={name} maxLength={60} onChange={e => { setName(e.target.value); setError(null); }} placeholder="Ex.: Pendentes de São Paulo" autoFocus />
        </Field>
        <label className="flex items-center gap-2 text-sm text-slate-700">
          <input type="checkbox" checked={isDefault} onChange={e => setIsDefault(e.target.checked)} className="h-4 w-4" />
          Usar como padrão desta tela (aplicado ao abrir a tela sem filtros)
        </label>
      </form>
    </AppModal>
  );
};

// ─── Gerenciar ───────────────────────────────────────────────────────────────

const ManageFiltersDialog: React.FC<{
  open: boolean; filters: SavedFilter[]; onClose: () => void; onChanged: () => void;
}> = ({ open, filters, onClose, onChanged }) => {
  const [editingId, setEditingId] = useState<number | null>(null);
  const [draft, setDraft] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [toDelete, setToDelete] = useState<SavedFilter | null>(null);

  useEffect(() => { if (!open) { setEditingId(null); setError(null); } }, [open]);

  const run = async (action: () => Promise<unknown>, fallback: string, onDone?: () => void) => {
    try {
      await action();
      onDone?.();
      onChanged();
    } catch (err) {
      const apiError = toApiError(err, fallback);
      setError(apiError.fieldErrors.name ?? apiError.message);
    }
  };

  return (
    <>
      <AppModal open={open} onClose={onClose} title="Gerenciar filtros" footer={<Button variant="secondary" onClick={onClose}>Fechar</Button>}>
        {error && <p role="alert" className="mb-3 rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-sm text-danger-fg">{error}</p>}
        <ul className="divide-y divide-slate-200" aria-label="Filtros salvos">
          {filters.map(f => (
            <li key={f.id} className="flex flex-wrap items-center gap-2 py-2">
              {editingId === f.id ? (
                <form
                  className="flex flex-1 items-center gap-2"
                  onSubmit={e => {
                    e.preventDefault();
                    void run(() => listPreferencesService.updateSavedFilter(f.id, { name: draft.trim() }), 'Não foi possível renomear.', () => setEditingId(null));
                  }}
                >
                  <Field label={`Novo nome para ${f.name}`} hideLabel className="flex-1">
                    <Input value={draft} maxLength={60} onChange={e => setDraft(e.target.value)} autoFocus />
                  </Field>
                  <Button size="sm" type="submit">Salvar</Button>
                  <Button size="sm" variant="ghost" onClick={() => setEditingId(null)}>Cancelar</Button>
                </form>
              ) : (
                <>
                  <span className="min-w-0 flex-1 truncate text-sm text-slate-800">
                    {f.name}
                    {f.isDefault && <span className="ml-2 rounded-full bg-slate-100 px-2 py-0.5 text-xs text-slate-700">Padrão da tela</span>}
                  </span>
                  <IconButton
                    label={f.isDefault ? `Deixar de usar ${f.name} como padrão` : `Usar ${f.name} como padrão da tela`}
                    icon={<Star className={f.isDefault ? 'fill-current' : undefined} />}
                    aria-pressed={f.isDefault}
                    onClick={() => void run(() => listPreferencesService.updateSavedFilter(f.id, { isDefault: !f.isDefault }), 'Não foi possível alterar o padrão.')}
                  />
                  <IconButton label={`Renomear ${f.name}`} icon={<Pencil />} onClick={() => { setEditingId(f.id); setDraft(f.name); setError(null); }} />
                  <IconButton label={`Excluir ${f.name}`} icon={<Trash2 />} onClick={() => setToDelete(f)} />
                </>
              )}
            </li>
          ))}
        </ul>
      </AppModal>
      <ConfirmDialog
        open={!!toDelete}
        variant="destructive"
        title="Excluir filtro salvo"
        message={toDelete ? `O filtro "${toDelete.name}" será excluído.` : ''}
        consequence="final"
        confirmLabel="Excluir filtro"
        onCancel={() => setToDelete(null)}
        onConfirm={() => run(() => listPreferencesService.deleteSavedFilter(toDelete!.id), 'Não foi possível excluir o filtro.', () => setToDelete(null))}
      />
    </>
  );
};
