import React, { useCallback, useEffect, useId, useMemo, useState } from 'react';
import { ConfirmDialog } from '../ConfirmDialog';
import { Button, Field, Textarea, notify } from '../ui';
import { baseInstaladaService, type AtivoComCiclos } from '../../services/baseInstaladaService';
import { currentCicloOf } from './shared';
import { toApiError } from '../../services/apiError';

// ─── Encerramento de ciclos em lote, com resumo do impacto (UX-048) ───────────
// Antes de confirmar, a API diz o que vai acontecer com cada ciclo ("12 ciclos:
// 9 serão encerrados; 3 já estão encerrados"). O resumo fica em role="status" e
// ligado ao diálogo. Encerra um por um pelo mesmo fluxo do encerramento
// individual; o resultado lista o que não deu certo. Bloco B11 (ABI-07): o lote
// faz a passagem para Encerrado de cada ciclo (sem escolha de status final).

export type ResultadoLote = 'sera_encerrado' | 'ja_encerrado' | 'status_nao_permite' | 'sem_acesso' | 'nao_encontrado';

export interface PreviaLote {
  total: number;
  contagem: Record<ResultadoLote, number>;
  itens: { id: number; ciclo_codigo: string | null; ativo_descricao: string | null; resultado: ResultadoLote; motivo: string | null }[];
}

const plural = (n: number, um: string, varios: string) => `${n} ${n === 1 ? um : varios}`;

/** "12 ciclos: 9 serão encerrados; 3 já estão encerrados." */
export function resumoPrevia(p: PreviaLote): string {
  const partes = [
    p.contagem.sera_encerrado ? `${p.contagem.sera_encerrado} ${p.contagem.sera_encerrado === 1 ? 'será encerrado' : 'serão encerrados'}` : null,
    p.contagem.ja_encerrado ? `${p.contagem.ja_encerrado} ${p.contagem.ja_encerrado === 1 ? 'já está encerrado' : 'já estão encerrados'}` : null,
    p.contagem.status_nao_permite ? `${p.contagem.status_nao_permite} com status que não permite encerrar` : null,
    p.contagem.sem_acesso ? `${p.contagem.sem_acesso} sem acesso ao projeto` : null,
    p.contagem.nao_encontrado ? `${p.contagem.nao_encontrado} não ${p.contagem.nao_encontrado === 1 ? 'encontrado' : 'encontrados'}` : null,
  ].filter(Boolean);
  return `${plural(p.total, 'ciclo', 'ciclos')}: ${partes.join('; ')}.`;
}

/** Seleção de itens da lista (por id), com "selecionar todos da página". */
export function useSelection() {
  const [selected, setSelected] = useState<Set<number>>(new Set());
  const toggle = useCallback((id: number, on: boolean) => {
    setSelected(prev => {
      const next = new Set(prev);
      if (on) next.add(id); else next.delete(id);
      return next;
    });
  }, []);
  const clear = useCallback(() => setSelected(new Set()), []);
  const setMany = useCallback((ids: number[], on: boolean) => {
    setSelected(prev => {
      const next = new Set(prev);
      ids.forEach(id => (on ? next.add(id) : next.delete(id)));
      return next;
    });
  }, []);
  return useMemo(() => ({ selected, toggle, clear, setMany, size: selected.size }), [selected, toggle, clear, setMany]);
}

/** Ciclo que entra no lote para um ativo da lista: o atual (em andamento). */
export function cicloDoLote(grupo: AtivoComCiclos): number | null {
  return currentCicloOf(grupo)?.id ?? null;
}

export interface LoteToolbarProps {
  grupos: AtivoComCiclos[];
  selecting: boolean;
  onSelectingChange: (on: boolean) => void;
  selection: ReturnType<typeof useSelection>;
  /** Depois de encerrar: recarregar a lista e os indicadores. */
  onDone: () => void;
}

/** "Selecionar" → caixas nos itens; com seleção, "Encerrar ciclos (n)". Só para quem pode alterar. */
export const LoteToolbar: React.FC<LoteToolbarProps> = ({ grupos, selecting, onSelectingChange, selection, onDone }) => {
  const [dialogOpen, setDialogOpen] = useState(false);
  const pageIds = grupos.map(cicloDoLote).filter((id): id is number => id !== null);
  const allOnPage = pageIds.length > 0 && pageIds.every(id => selection.selected.has(id));
  const cicloIds = useMemo(() => [...selection.selected], [selection.selected]);

  if (!selecting) {
    return (
      <Button variant="ghost" size="sm" onClick={() => onSelectingChange(true)}>
        Selecionar
      </Button>
    );
  }
  return (
    <div role="group" aria-label="Ações em lote" className="flex flex-wrap items-center gap-2">
      <label className="inline-flex items-center gap-1.5 text-xs text-slate-700">
        <input type="checkbox" className="h-4 w-4" checked={allOnPage} onChange={e => selection.setMany(pageIds, e.target.checked)} />
        Todos da página
      </label>
      <span className="text-xs text-slate-600" aria-live="polite">{plural(selection.size, 'selecionado', 'selecionados')}</span>
      <Button variant="secondary" size="sm" disabled={selection.size === 0} onClick={() => setDialogOpen(true)}>
        Encerrar ciclos{selection.size ? ` (${selection.size})` : ''}
      </Button>
      <Button variant="ghost" size="sm" onClick={() => { selection.clear(); onSelectingChange(false); }}>
        Cancelar seleção
      </Button>
      <EncerrarLoteDialog
        open={dialogOpen}
        cicloIds={cicloIds}
        onClose={() => setDialogOpen(false)}
        onDone={() => { setDialogOpen(false); selection.clear(); onSelectingChange(false); onDone(); }}
      />
    </div>
  );
};

export interface EncerrarLoteDialogProps {
  open: boolean;
  /** Ciclos (atuais) dos ativos selecionados. */
  cicloIds: number[];
  onClose: () => void;
  onDone: () => void;
}

export const EncerrarLoteDialog: React.FC<EncerrarLoteDialogProps> = ({ open, cicloIds, onClose, onDone }) => {
  const resumoId = useId();
  const [previa, setPrevia] = useState<PreviaLote | null>(null);
  const [erroPrevia, setErroPrevia] = useState<string | null>(null);
  const [motivo, setMotivo] = useState('');
  const [observacao, setObservacao] = useState('');
  const [erros, setErros] = useState<Record<string, string>>({});
  const [salvando, setSalvando] = useState(false);

  useEffect(() => {
    if (!open) return;
    setPrevia(null);
    setErroPrevia(null);
    setErros({});
    setMotivo('');
    setObservacao('');
    baseInstaladaService.encerrarLotePrevia(cicloIds)
      .then(res => setPrevia(res.data?.data ?? null))
      .catch(err => setErroPrevia(toApiError(err, 'Não foi possível calcular o resumo do lote.').message));
  }, [open, cicloIds]);

  const quantos = previa?.contagem.sera_encerrado ?? 0;
  const foraDoLote = previa?.itens.filter(i => i.resultado !== 'sera_encerrado') ?? [];

  const confirmar = async () => {
    if (previa && quantos === 0) {
      setErros({ geral: 'Nenhum dos ciclos selecionados pode ser encerrado.' });
      return;
    }
    const novosErros: Record<string, string> = {};
    if (!motivo.trim()) novosErros.motivoEncerramento = 'Motivo de encerramento é obrigatório.';
    setErros(novosErros);
    if (Object.keys(novosErros).length) return;
    setSalvando(true);
    try {
      const res = await baseInstaladaService.encerrarLote({
        ids: cicloIds, motivoEncerramento: motivo.trim(), observacao: observacao.trim() || undefined,
      });
      const r = res.data?.data as { encerrados: number; falhas: { ciclo_codigo: string | null; motivo: string }[] } | undefined;
      const encerrados = r?.encerrados ?? 0;
      if (r?.falhas?.length) {
        notify.warning(`${plural(encerrados, 'ciclo encerrado', 'ciclos encerrados')}; ${plural(r.falhas.length, 'falhou', 'falharam')}.`, {
          description: r.falhas.slice(0, 5).map(f => `${f.ciclo_codigo ?? 'Ciclo'}: ${f.motivo}`).join(' · '),
          duration: Infinity,
        });
      } else {
        notify.success(`${plural(encerrados, 'ciclo encerrado', 'ciclos encerrados')}.`);
      }
      onDone();
    } catch (err) {
      const apiError = toApiError(err, 'Não foi possível encerrar os ciclos.');
      setErros(Object.keys(apiError.fieldErrors).length ? apiError.fieldErrors : { geral: apiError.message });
    } finally {
      setSalvando(false);
    }
  };

  return (
    <ConfirmDialog
      open={open}
      variant="destructive"
      title="Encerrar ciclos em lote"
      message={previa ? (
        <span id={resumoId} role="status">{resumoPrevia(previa)}</span>
      ) : erroPrevia ? (
        <span role="alert">{erroPrevia}</span>
      ) : (
        <span role="status">Calculando o que vai acontecer com cada ciclo…</span>
      )}
      consequence="final"
      confirmLabel={quantos > 0 ? `Encerrar ${plural(quantos, 'ciclo', 'ciclos')}` : 'Encerrar ciclos'}
      loading={salvando || (!previa && !erroPrevia)}
      onCancel={onClose}
      onConfirm={confirmar}
    >
      <div className="space-y-3">
        {foraDoLote.length > 0 && (
          <div className="max-h-36 overflow-y-auto rounded-lg border border-slate-200">
            <p className="sticky top-0 bg-slate-50 px-3 py-1.5 text-xs font-semibold text-slate-700">Ficam de fora</p>
            <ul className="divide-y divide-slate-100 text-sm">
              {foraDoLote.map(i => (
                <li key={i.id} className="px-3 py-1.5 text-slate-700">
                  <span className="font-medium">{i.ciclo_codigo ?? `#${i.id}`}</span>
                  {i.ativo_descricao && <span className="text-slate-600"> · {i.ativo_descricao}</span>}
                  <span className="block text-xs text-slate-600">{i.motivo}</span>
                </li>
              ))}
            </ul>
          </div>
        )}
        {erros.geral && <p role="alert" className="text-sm text-danger-fg">{erros.geral}</p>}
        <p className="text-sm text-slate-700">Os ciclos passam para <strong>Encerrado</strong>, com o histórico de status de cada um.</p>
        <Field label="Motivo do encerramento" required error={erros.motivoEncerramento}>
          <Textarea rows={2} maxLength={500} value={motivo} onChange={e => setMotivo(e.target.value)} />
        </Field>
        <Field label="Observação" error={erros.observacao}>
          <Textarea rows={2} value={observacao} onChange={e => setObservacao(e.target.value)} />
        </Field>
      </div>
    </ConfirmDialog>
  );
};
