// ─── Registro único de status (UX-033, UX-035, D-08) ─────────────────────────
// Fonte única de rótulo pt-BR, tom semântico e ícone de cada status exibido.
// Os valores (códigos) continuam os mesmos da API — só a apresentação vem daqui.
// Use sempre via <StatusBadge domain="..." status={codigo} />.

import type { LucideIcon } from 'lucide-react';
import {
  Archive,
  ArchiveX,
  Ban,
  CheckCheck,
  Circle,
  CircleCheck,
  CircleDashed,
  CircleOff,
  CircleX,
  Clock,
  Hourglass,
  Loader,
  Lock,
  PackageCheck,
  RefreshCw,
  Rocket,
  Send,
  Skull,
  Trash2,
  TriangleAlert,
  Undo2,
  Wrench,
} from 'lucide-react';

export type StatusTone = 'success' | 'warning' | 'danger' | 'info' | 'neutral';

export interface StatusDefinition {
  /** Rótulo de exibição em pt-BR (sentence case). */
  label: string;
  /** Tom semântico — define as cores do badge. */
  tone: StatusTone;
  /** Ícone (decorativo; o texto sempre acompanha). */
  icon: LucideIcon;
  /** Estado "em operação": o ponto pode pulsar (respeita movimento reduzido). */
  live?: boolean;
}

export type StatusDomain =
  | 'ciclo'
  | 'situacao'
  | 'statusOperacional'
  | 'ativo'
  | 'contrato'
  | 'projeto'
  | 'cadastro'
  | 'filial'
  | 'vinculoCliente'
  | 'empresa'
  | 'usuario'
  | 'aprovacao'
  | 'importacao'
  | 'itemImportacao'
  | 'entregaWebhook'
  | 'eventoDominio'
  | 'auditoria';

const s = (label: string, tone: StatusTone, icon: LucideIcon, live?: boolean): StatusDefinition =>
  ({ label, tone, icon, live });

export const STATUS_REGISTRY: Record<StatusDomain, Record<string, StatusDefinition>> = {
  // Ciclo da Base Instalada — os status do OE (bloco B11, ABI-07). Inativo é o legado convertido em Encerrado: fica só para exibir o histórico.
  ciclo: {
    PENDENTE:              s('Pendente', 'warning', Clock),
    EM_IMPLANTACAO:        s('Em implantação', 'info', Rocket),
    ATIVO:                 s('Ativo', 'success', CircleCheck, true),
    EM_MOVIMENTACAO:       s('Em movimentação', 'info', RefreshCw),
    EM_PROCESSO_DEVOLUCAO: s('Em processo de devolução', 'warning', Undo2),
    DEVOLVIDO:             s('Devolvido', 'neutral', PackageCheck),
    CANCELADO:             s('Cancelado', 'danger', Ban),
    ENCERRADO:             s('Encerrado', 'neutral', Lock),
    INATIVO:               s('Inativo', 'neutral', CircleOff),
  },
  // Situação do ciclo (dimensão diferente do status)
  situacao: {
    ATIVO:     s('Ativo', 'success', CircleCheck),
    ENCERRADO: s('Encerrado', 'neutral', Lock),
  },
  statusOperacional: {
    ALOCADO:       s('Alocado', 'info', CircleCheck),
    BACKUP:        s('Backup', 'neutral', Archive),
    EM_MANUTENCAO: s('Em manutenção', 'warning', Wrench),
  },
  ativo: {
    ATIVO:         s('Ativo', 'success', CircleCheck),
    EM_MANUTENCAO: s('Em manutenção', 'warning', Wrench),
    INATIVO:       s('Inativo', 'neutral', CircleOff),
    BAIXADO:       s('Baixado', 'neutral', ArchiveX),
    DESCARTADO:    s('Descartado', 'neutral', Trash2),
  },
  contrato: {
    ATIVO:     s('Ativo', 'success', CircleCheck),
    INATIVO:   s('Inativo', 'neutral', CircleOff),
    ENCERRADO: s('Encerrado', 'neutral', Lock),
    CANCELADO: s('Cancelado', 'danger', Ban),
  },
  // Projeto (bloco B03 — PRJ-03): as cinco situações do Novo OE; CONCLUIDO e PAUSADO só até a conversão.
  projeto: {
    ATIVO:     s('Ativo', 'success', CircleCheck),
    INATIVO:   s('Inativo', 'neutral', CircleOff),
    BLOQUEADO: s('Bloqueado', 'warning', Ban),
    ENCERRADO: s('Encerrado', 'neutral', Lock),
    CANCELADO: s('Cancelado', 'danger', CircleX),
    CONCLUIDO: s('Concluído', 'neutral', CheckCheck),
    PAUSADO:   s('Pausado', 'warning', Hourglass),
  },
  // Cadastros simples: clientes, localidades, filiais, fabricantes, tecnologias, tipos e modelos
  cadastro: {
    ATIVO:   s('Ativo', 'success', CircleCheck),
    INATIVO: s('Inativo', 'neutral', CircleOff),
  },
  // Vínculo de Cliente (bloco B07 — CLI-04/CLI-05): Ativo e Encerrado
  vinculoCliente: {
    ATIVO:     s('Ativo', 'success', CircleCheck),
    ENCERRADO: s('Encerrado', 'neutral', Lock),
  },
  // Filial (bloco B02 — FIL-01): Ativa e Inativa
  filial: {
    ATIVO:   s('Ativa', 'success', CircleCheck),
    INATIVO: s('Inativa', 'neutral', CircleOff),
  },
  // Empresa (bloco B01 — EMP-03)
  empresa: {
    ATIVA:     s('Ativa', 'success', CircleCheck),
    BLOQUEADA: s('Bloqueada', 'danger', Ban),
    INATIVA:   s('Inativa', 'neutral', CircleOff),
    ENCERRADA: s('Encerrada', 'neutral', Lock),
  },
  usuario: {
    ATIVO:     s('Ativo', 'success', CircleCheck),
    PENDENTE:  s('Pendente', 'warning', Clock),
    BLOQUEADO: s('Bloqueado', 'danger', Ban),
    INATIVO:   s('Inativo', 'neutral', CircleOff),
    REJEITADO: s('Rejeitado', 'danger', CircleX),
  },
  aprovacao: {
    PENDENTE:  s('Pendente', 'warning', Clock),
    APROVADO:  s('Aprovado', 'success', CircleCheck),
    REJEITADO: s('Rejeitado', 'danger', CircleX),
  },
  importacao: {
    RECEBIDO:                  s('Recebido', 'neutral', CircleDashed),
    PROCESSANDO:               s('Processando', 'info', Loader),
    PROCESSADO:                s('Processado', 'success', CircleCheck),
    PROCESSADO_COM_ERROS:      s('Processado com erros', 'warning', TriangleAlert),
    ERRO:                      s('Erro', 'danger', CircleX),
    IGNORADO_POR_IDEMPOTENCIA: s('Ignorado (duplicado)', 'neutral', Ban),
  },
  itemImportacao: {
    RECEBIDO:                s('Recebido', 'neutral', CircleDashed),
    VALIDADO:                s('Validado', 'info', CircleCheck),
    PARCIALMENTE_IMPLANTADO: s('Parcialmente implantado', 'info', Hourglass),
    IMPLANTADO:              s('Implantado', 'success', CheckCheck),
    CANCELADO:               s('Cancelado', 'neutral', Ban),
    ERRO:                    s('Erro', 'danger', CircleX),
  },
  entregaWebhook: {
    PENDING:         s('Pendente', 'neutral', Clock),
    IN_FLIGHT:       s('Enviando', 'info', Send),
    DELIVERED:       s('Entregue', 'success', CircleCheck),
    RETRY_SCHEDULED: s('Nova tentativa agendada', 'warning', RefreshCw),
    FAILED:          s('Falhou', 'danger', CircleX),
    DEAD_LETTER:     s('Tentativas esgotadas', 'danger', Skull),
    CANCELED:        s('Cancelada', 'neutral', Ban),
  },
  eventoDominio: {
    RECORDED:  s('Registrado', 'info', CircleDashed),
    PROCESSED: s('Processado', 'success', CircleCheck),
    ERROR:     s('Erro', 'danger', CircleX),
    IGNORED:   s('Ignorado', 'neutral', Ban),
  },
  auditoria: {
    success: s('Sucesso', 'success', CircleCheck),
    SUCCESS: s('Sucesso', 'success', CircleCheck),
    failure: s('Falha', 'danger', CircleX),
    FAILURE: s('Falha', 'danger', CircleX),
    error:   s('Falha', 'danger', CircleX),
    ERROR:   s('Falha', 'danger', CircleX),
  },
};

// ─── Classes por tom (contraste de texto ≥ 4,5:1) ────────────────────────────

export interface ToneClasses {
  /** Badge: fundo claro + texto escuro + borda. */
  badge: string;
  /** Ponto colorido do badge. */
  dot: string;
  /** Texto colorido sobre fundo branco. */
  text: string;
  /** Fundo sólido com texto branco. */
  solid: string;
}

export const TONE_CLASSES: Record<StatusTone, ToneClasses> = {
  success: {
    badge: 'bg-success-bg text-success-fg border border-success-border',
    dot: 'bg-success',
    text: 'text-success-fg',
    solid: 'bg-success-solid text-white',
  },
  warning: {
    badge: 'bg-warning-bg text-warning-fg border border-warning-border',
    dot: 'bg-warning',
    text: 'text-warning-fg',
    solid: 'bg-warning-solid text-white',
  },
  danger: {
    badge: 'bg-danger-bg text-danger-fg border border-danger-border',
    dot: 'bg-danger',
    text: 'text-danger-fg',
    solid: 'bg-danger-solid text-white',
  },
  info: {
    badge: 'bg-info-bg text-info-fg border border-info-border',
    dot: 'bg-info',
    text: 'text-info-fg',
    solid: 'bg-info-solid text-white',
  },
  neutral: {
    badge: 'bg-neutral-bg text-neutral-fg border border-neutral-border',
    dot: 'bg-slate-500',
    text: 'text-neutral-fg',
    solid: 'bg-neutral-solid text-white',
  },
};

// ─── API ──────────────────────────────────────────────────────────────────────

/** "EM_PROCESSO_DEVOLUCAO" → "Em processo devolucao" (último recurso para códigos desconhecidos). */
export function humanizeCode(code: string): string {
  if (!code) return '';
  const text = code.replace(/[_-]+/g, ' ').trim().toLowerCase();
  return text.charAt(0).toUpperCase() + text.slice(1);
}

/** Definição completa do status. Códigos desconhecidos viram rótulo legível em tom neutro. */
export function getStatus(domain: StatusDomain, code: string | null | undefined): StatusDefinition {
  const key = String(code ?? '');
  const found = STATUS_REGISTRY[domain]?.[key] ?? STATUS_REGISTRY[domain]?.[key.toUpperCase()];
  return found ?? { label: key ? humanizeCode(key) : '—', tone: 'neutral', icon: Circle };
}

export const statusLabel = (domain: StatusDomain, code: string | null | undefined): string =>
  getStatus(domain, code).label;

export const statusTone = (domain: StatusDomain, code: string | null | undefined): StatusTone =>
  getStatus(domain, code).tone;

/** Classes do badge para quem ainda não usa o componente <StatusBadge>. */
export const statusBadgeClasses = (domain: StatusDomain, code: string | null | undefined): string =>
  TONE_CLASSES[statusTone(domain, code)].badge;

/** Opções { value, label } para selects/filtros de status (valor = código da API). */
export function statusOptions(domain: StatusDomain, codes?: string[]): { value: string; label: string }[] {
  const list = codes ?? Object.keys(STATUS_REGISTRY[domain]).filter(c => c === c.toUpperCase());
  return list.map(code => ({ value: code, label: statusLabel(domain, code) }));
}
