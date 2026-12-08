// ─── Rótulos de exibição de enums (UX-035, D-14, D-16) ───────────────────────
// A interface mostra o rótulo; a API continua recebendo o mesmo código.
// Status têm registro próprio em ./statusRegistry (use <StatusBadge>).

import { humanizeCode, statusLabel, statusOptions } from './statusRegistry';
import type { StatusDomain } from './statusRegistry';

export type EnumLabelMap = Record<string, string>;

/** Motivo de monitoramento "Não" no ciclo (D-14: era "UBS", passa a ser "USB"). */
export const MOTIVO_MONITORAMENTO_LABELS: EnumLabelMap = {
  USB: 'USB',
  REDE: 'Rede',
  NAO_COMUNICAVEL: 'Não comunicável',
  OUTRO: 'Outro',
  UBS: 'USB', // legado — nenhum ciclo gravado com este valor (D-14)
};

/** Status operacional do ciclo. */
export const STATUS_OPERACIONAL_LABELS: EnumLabelMap = {
  ALOCADO: 'Alocado',
  BACKUP: 'Backup',
  EM_MANUTENCAO: 'Em manutenção',
};

export const SIM_NAO_LABELS: EnumLabelMap = {
  SIM: 'Sim',
  NAO: 'Não',
};

/** Situação do ciclo (dimensão diferente do status). */
export const SITUACAO_LABELS: EnumLabelMap = {
  ATIVO: 'Ativo',
  ENCERRADO: 'Encerrado',
};

export const TIPO_CONTRATO_LABELS: EnumLabelMap = {
  CONTRATO: 'Contrato',
  ADITIVO: 'Aditivo',
};

/** Tipo de login (D-16): "Local" e "Rede (AD)". */
export const AUTH_TYPE_LABELS: EnumLabelMap = {
  local: 'Local',
  manual: 'Local',
  LOCAL: 'Local',
  ad: 'Rede (AD)',
  ldap: 'Rede (AD)',
  AD: 'Rede (AD)',
  LDAP: 'Rede (AD)',
};

/** Ações CRUD da matriz de permissões (para aria-label "Excluir — Ativos"). */
export const PERMISSION_ACTION_LABELS: EnumLabelMap = {
  can_create: 'Criar',
  can_read: 'Ler',
  can_update: 'Editar',
  can_delete: 'Excluir',
};

/** Origem de evento/integração. */
export const ORIGEM_LABELS: EnumLabelMap = {
  WEB_APP: 'Aplicação web',
  API: 'API',
  SYSTEM: 'Sistema',
  WORKER: 'Processamento automático',
};

/** Rótulo de um valor de enum; sem mapeamento, devolve o código "humanizado". */
export function enumLabel(map: EnumLabelMap, value: string | null | undefined, fallback = '—'): string {
  if (value === null || value === undefined || value === '') return fallback;
  return map[value] ?? map[String(value).toUpperCase()] ?? humanizeCode(String(value));
}

/** Opções { value, label } para <select>/<Select> a partir de um mapa de rótulos. */
export function enumOptions(map: EnumLabelMap, values?: string[]): { value: string; label: string }[] {
  const keys = values ?? Object.keys(map);
  return keys.map(value => ({ value, label: enumLabel(map, value, value) }));
}

// Listas de opções prontas (sem valores legados)
export const MOTIVO_MONITORAMENTO_OPTIONS = enumOptions(MOTIVO_MONITORAMENTO_LABELS, ['USB', 'REDE', 'NAO_COMUNICAVEL', 'OUTRO']);
export const STATUS_OPERACIONAL_OPTIONS = enumOptions(STATUS_OPERACIONAL_LABELS);
export const SIM_NAO_OPTIONS = enumOptions(SIM_NAO_LABELS);
export const AUTH_TYPE_OPTIONS = [
  { value: 'local', label: 'Local' },
  { value: 'ad', label: 'Rede (AD)' },
];

// Atalhos para status (mesmo dicionário do StatusBadge)
export { statusLabel, statusOptions };
export type { StatusDomain };

export const motivoMonitoramentoLabel = (v: string | null | undefined) => enumLabel(MOTIVO_MONITORAMENTO_LABELS, v);
export const statusOperacionalLabel = (v: string | null | undefined) => enumLabel(STATUS_OPERACIONAL_LABELS, v);
export const simNaoLabel = (v: string | null | undefined) => enumLabel(SIM_NAO_LABELS, v);
export const authTypeLabel = (v: string | null | undefined) => enumLabel(AUTH_TYPE_LABELS, v);
