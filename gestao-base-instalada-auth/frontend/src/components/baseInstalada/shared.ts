// ─── Base Instalada: utilitários comuns às telas geral e por projeto ─────────

import { useCallback, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useAuth } from '../../context/AuthContext';
import { baseInstaladaService } from '../../services/baseInstaladaService';
import type { AtivoComCiclos, Ciclo, TimelinePayload } from '../../services/baseInstaladaService';
import { STATUS_REGISTRY } from '../../utils/statusRegistry';
import {
  MOTIVO_MONITORAMENTO_LABELS,
  SIM_NAO_LABELS,
  STATUS_OPERACIONAL_LABELS,
} from '../../utils/enumLabels';

// ─── Permissões ───────────────────────────────────────────────────────────────

export interface ModulePermission {
  canRead: boolean;
  canCreate: boolean;
  canUpdate: boolean;
  canDelete: boolean;
}

export function useModulePermission(moduleName: string): ModulePermission {
  const { permissions } = useAuth();
  const perm = (Array.isArray(permissions) ? permissions : []).find(p => p.module_name === moduleName);
  return {
    canRead: perm?.can_read ?? false,
    canCreate: perm?.can_create ?? false,
    canUpdate: perm?.can_update ?? false,
    canDelete: perm?.can_delete ?? false,
  };
}

// ─── Mensagens da API ─────────────────────────────────────────────────────────

/**
 * Mensagem legível de um erro do axios. O backend responde
 * `{ error: { message }, message }`; rotas antigas usam `{ error: 'texto' }`.
 */
export function apiErrorMessage(err: unknown, fallback: string): string {
  const data = (err as { response?: { data?: any } })?.response?.data;
  if (typeof data?.error === 'string' && data.error) return data.error;
  if (typeof data?.error?.message === 'string' && data.error.message) return data.error.message;
  if (typeof data?.message === 'string' && data.message) return data.message;
  return fallback;
}

// ─── Domínio ──────────────────────────────────────────────────────────────────

/**
 * Status disponíveis nos filtros (mesma ordem do ciclo de vida). Bloco B11 (ABI-07): os do OE — Em movimentação entra; o legado Inativo saiu
 * (a migration converteu os ciclos Inativos em Encerrados).
 */
export const CICLO_FILTER_STATUSES = [
  'PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_MOVIMENTACAO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'ENCERRADO', 'CANCELADO',
];

export const SITUACOES = ['ATIVO', 'ENCERRADO'];

export const DETAIL_TABS = [
  { value: 'visao-geral', label: 'Visão geral' },
  { value: 'ciclos', label: 'Ciclos' },
  { value: 'historico', label: 'Histórico' },
  { value: 'documentos', label: 'Documentos' },
  { value: 'financeiro', label: 'Financeiro' },
] as const;

export type DetailTab = (typeof DETAIL_TABS)[number]['value'];
export const DEFAULT_DETAIL_TAB: DetailTab = 'visao-geral';

export function isDetailTab(value: string | null): value is DetailTab {
  return !!value && DETAIL_TABS.some(t => t.value === value);
}

/** Ciclo exibido como "atual" do ativo: o de situação Ativo ou o mais recente. */
export function currentCicloOf(grupo: AtivoComCiclos | null): Ciclo | null {
  if (!grupo) return null;
  // Bloco B11 (ABI-07): o vigente (Pendente, Em implantação ou Ativo) antes do aberto em movimentação ou devolução.
  return grupo.ciclos.find(c => ['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO'].includes(c.status) && c.situacao === 'ATIVO')
    ?? grupo.ciclos.find(c => c.situacao === 'ATIVO') ?? grupo.ciclos[0] ?? null;
}

/** "SN: 123 · SNL: 456 · Pat: 789" — identificadores do equipamento. */
export function ativoIdentifiers(item: { numero_serie?: string | null; numero_serie_logico?: string | null; patrimonio?: string | null }): string {
  return [
    item.numero_serie && `SN: ${item.numero_serie}`,
    item.numero_serie_logico && `SNL: ${item.numero_serie_logico}`,
    item.patrimonio && `Pat: ${item.patrimonio}`,
  ].filter(Boolean).join(' · ');
}

const CODE_LABELS: Record<string, string> = {
  ...SIM_NAO_LABELS,
  ...MOTIVO_MONITORAMENTO_LABELS,
  ...STATUS_OPERACIONAL_LABELS,
  ...Object.fromEntries(Object.entries(STATUS_REGISTRY.ciclo).map(([code, def]) => [code, def.label])),
};

/**
 * Troca códigos conhecidos (ex.: "PENDENTE → EM_IMPLANTACAO") pelos rótulos
 * de exibição em textos montados pelo backend (UX-035).
 */
export function humanizeCodes(text: string | null | undefined): string {
  if (!text) return '';
  return text.replace(/\b[A-Z][A-Z_]{2,}\b/g, token => CODE_LABELS[token] ?? token);
}

// ─── Estado no endereço (UX-006) ──────────────────────────────────────────────

export type UrlChanges = Record<string, string | number | null | undefined>;

/**
 * Lê e grava parâmetros da URL. Cada `update` grava todas as mudanças de uma
 * vez (o react-router não acumula várias chamadas no mesmo evento).
 */
export function useUrlParams() {
  const [params, setParams] = useSearchParams();
  const get = useCallback((key: string) => params.get(key) ?? '', [params]);
  const update = useCallback((changes: UrlChanges, options: { replace?: boolean } = {}) => {
    setParams(prev => {
      const next = new URLSearchParams(prev);
      Object.entries(changes).forEach(([key, value]) => {
        if (value === null || value === undefined || value === '') next.delete(key);
        else next.set(key, String(value));
      });
      return next;
    }, { replace: options.replace });
  }, [setParams]);
  return { params, get, update };
}

// ─── Histórico (timeline) por ciclo ───────────────────────────────────────────

export interface TimelineState {
  loading: boolean;
  data: TimelinePayload | null;
  error: string | null;
}

const TIMELINE_ERROR = 'Não foi possível carregar o histórico do ciclo.';

/** Carrega e guarda o histórico de cada ciclo (abrir/fechar, carregar vários, recarregar). */
export function useCicloTimelines() {
  const [timelines, setTimelines] = useState<Map<number, TimelineState>>(new Map());
  const timelinesRef = useRef(timelines);
  timelinesRef.current = timelines;

  const fetchOne = useCallback(async (cicloId: number) => {
    setTimelines(prev => new Map(prev).set(cicloId, { loading: true, data: null, error: null }));
    try {
      const res = await baseInstaladaService.getTimeline(cicloId);
      const data = (res.data as any)?.data ?? res.data ?? null;
      setTimelines(prev => (prev.has(cicloId) ? new Map(prev).set(cicloId, { loading: false, data, error: null }) : prev));
    } catch (err) {
      setTimelines(prev => (prev.has(cicloId)
        ? new Map(prev).set(cicloId, { loading: false, data: null, error: apiErrorMessage(err, TIMELINE_ERROR) })
        : prev));
    }
  }, []);

  const toggle = useCallback((cicloId: number) => {
    if (timelinesRef.current.has(cicloId)) {
      setTimelines(prev => { const m = new Map(prev); m.delete(cicloId); return m; });
      return;
    }
    void fetchOne(cicloId);
  }, [fetchOne]);

  const loadAll = useCallback((ciclos: Ciclo[]) => {
    ciclos.filter(c => !timelinesRef.current.has(c.id)).forEach(c => { void fetchOne(c.id); });
  }, [fetchOne]);

  const reset = useCallback(() => setTimelines(new Map()), []);

  return { timelines, toggle, loadAll, reload: fetchOne, reset };
}

// ─── DANFE ────────────────────────────────────────────────────────────────────

/** Abre o PDF da DANFE do ciclo em nova aba. Lança o erro da API para quem chamou. */
export async function openDanfe(cicloId: number): Promise<void> {
  const res = await baseInstaladaService.getDanfe(cicloId);
  const blob = new Blob([res.data], { type: 'application/pdf' });
  window.open(URL.createObjectURL(blob), '_blank');
}
