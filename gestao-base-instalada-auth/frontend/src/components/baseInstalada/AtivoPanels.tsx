import React, { useState } from 'react';
import { Link } from 'react-router-dom';
import {
  ArrowLeft, ArrowRightLeft, Ban, BookOpen, ChevronDown, CircleStop, Eye, FileText, History, MoreHorizontal, Pencil, Plus,
} from 'lucide-react';
import {
  Button, DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuSeparator, DropdownMenuTrigger,
  EmptyState, IconButton, StatusBadge, Tabs, TabsContent, TabsList, TabsTrigger, notify,
} from '../ui';
import type { AtivoComCiclos, Ciclo } from '../../services/baseInstaladaService';
import { statusLabel } from '../../utils/statusRegistry';
import { podeCancelar, podeEncerrar } from '../../utils/cicloStatusHelpers';
import {
  ACAO_MOVIMENTACAO_LABELS, AVISO_DESTINO_ATIVO, MOTIVO_MOVIMENTACAO_LABELS, acoesDeMovimentacao, avisoDaTroca, destinoNaoEfetivado,
  type AcaoMovimentacao,
} from '../../utils/movimentacoes';
import { motivoMonitoramentoLabel, simNaoLabel, statusOperacionalLabel } from '../../utils/enumLabels';
import { formatDate, formatMoney } from '../../utils/format';
import { lojaTexto } from '../../utils/clientes';
import { cn } from '../../lib/utils';
import { TimelinePanel } from './TimelinePanel';
import {
  DETAIL_TABS, apiErrorMessage, ativoIdentifiers, currentCicloOf, openDanfe,
  type DetailTab, type ModulePermission, type TimelineState,
} from './shared';

// ─── Item da lista de ativos ──────────────────────────────────────────────────
// Duas linhas: nome + status; identificação + linha de apoio. O resto (modelo,
// cliente, contrato…) fica no detalhe, para não repetir a mesma informação.

/** Texto quando o ativo não tem número de série, série lógica nem patrimônio. */
export const SEM_IDENTIFICACAO = 'Sem identificação';

export const AtivoListItem: React.FC<{
  grupo: AtivoComCiclos;
  selected: boolean;
  onSelect: () => void;
  /** Linha de apoio (código do projeto na visão geral, fabricante no projeto). */
  meta?: string | null;
  /** Modo de seleção (ação em lote): mostra a caixa de seleção do item. */
  selectable?: boolean;
  checked?: boolean;
  onCheckedChange?: (checked: boolean) => void;
}> = ({ grupo, selected, onSelect, meta, selectable = false, checked = false, onCheckedChange }) => {
  const identifiers = ativoIdentifiers(grupo);
  return (
    <li className={cn(selectable && 'flex items-stretch')}>
      {selectable && (
        <label className="flex flex-shrink-0 cursor-pointer items-center border-b border-slate-200 pl-3 pr-1">
          <input
            type="checkbox"
            className="h-4 w-4"
            checked={checked}
            onChange={e => onCheckedChange?.(e.target.checked)}
            aria-label={`Selecionar ${grupo.descricao}`}
          />
        </label>
      )}
      <button
        type="button"
        onClick={onSelect}
        aria-current={selected ? 'true' : undefined}
        className={cn(
          'block w-full border-b border-l-[3px] border-b-slate-200 px-4 py-2.5 text-left transition-colors',
          selected ? 'border-l-primary bg-slate-100' : 'border-l-transparent hover:bg-slate-50',
        )}
      >
        <span className="flex items-start justify-between gap-2">
          <span className="line-clamp-2 min-w-0 text-sm font-semibold leading-snug text-slate-900" title={grupo.descricao}>
            {grupo.descricao}
          </span>
          <StatusBadge domain="ciclo" status={grupo.status_atual} className="flex-shrink-0" />
        </span>
        <span className="mt-0.5 flex min-w-0 items-center gap-1.5 text-xs text-slate-600">
          <span className="min-w-0 truncate" title={identifiers || undefined}>{identifiers || SEM_IDENTIFICACAO}</span>
          {meta && (
            <>
              <span aria-hidden="true">·</span>
              <span className="max-w-[45%] flex-shrink-0 truncate" title={meta}>{meta}</span>
            </>
          )}
        </span>
      </button>
    </li>
  );
};

// ─── Peças do painel de detalhe ───────────────────────────────────────────────

const InfoItem: React.FC<{ label: string; children: React.ReactNode; wide?: boolean }> = ({ label, children, wide }) => (
  <div className={wide ? 'col-span-full' : undefined}>
    <dt className="text-xs font-medium text-slate-600">{label}</dt>
    <dd className="mt-0.5 text-sm font-medium text-slate-900">{children}</dd>
  </div>
);

const Card: React.FC<{ title?: string; children: React.ReactNode; className?: string }> = ({ title, children, className }) => (
  <section className={cn('rounded-xl border border-slate-200 bg-white p-5', className)}>
    {title && <h3 className="mb-4 text-sm font-semibold text-slate-800">{title}</h3>}
    {children}
  </section>
);

/** Bloco do cartão com subtítulo; some quando não há nenhum valor. */
const InfoGroup: React.FC<{
  title: string;
  items: { label: string; value: React.ReactNode }[];
  className?: string;
  children?: React.ReactNode;
}> = ({ title, items, className, children }) => {
  const filled = items.filter(item => item.value);
  if (filled.length === 0 && !children) return null;
  return (
    <section className={className}>
      <h3 className="mb-3 text-sm font-semibold text-slate-800">{title}</h3>
      <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
        {filled.map(({ label, value }) => <InfoItem key={label} label={label}>{value}</InfoItem>)}
        {children}
      </dl>
    </section>
  );
};

const Situacao: React.FC<{ value: string }> = ({ value }) => (
  <span className="text-xs text-slate-600">
    Situação: <strong className="font-semibold text-slate-800">{statusLabel('situacao', value)}</strong>
  </span>
);

const percent = (ciclo: Ciclo) =>
  ciclo.parcela_total ? Math.min(100, Math.round(((ciclo.parcela_atual ?? 0) / ciclo.parcela_total) * 100)) : 0;

// ─── Painel de detalhe do ativo ───────────────────────────────────────────────

export interface AtivoDetailPanelProps {
  grupo: AtivoComCiclos;
  tab: DetailTab;
  onTabChange: (tab: DetailTab) => void;
  perm: ModulePermission;
  timelines: Map<number, TimelineState>;
  onToggleTimeline: (cicloId: number) => void;
  onRetryTimeline: (cicloId: number) => void;
  onOpenDetail: (cicloId: number) => void;
  onCreate: (ativoId: number) => void;
  onEdit: (ciclo: Ciclo) => void;
  onEncerrar: (ciclo: Ciclo) => void;
  onCancelar: (ciclo: Ciclo) => void;
  /** Bloco B12 (ABI-08, ABI-09, ABI-17): abre a movimentação do ciclo (Troca de Endereço, mudança de vínculo, troca técnica e as etapas). */
  onMovimentar?: (acao: AcaoMovimentacao, ciclo: Ciclo) => void;
  /** Volta para a lista (telas estreitas, onde lista e detalhe não cabem lado a lado). */
  onBack: () => void;
  /** Mostra o projeto do ciclo (visão geral; no projeto ele é fixo). */
  showProjeto?: boolean;
}

export const AtivoDetailPanel: React.FC<AtivoDetailPanelProps> = ({
  grupo, tab, onTabChange, perm, timelines, onToggleTimeline, onRetryTimeline, onOpenDetail,
  onCreate, onEdit, onEncerrar, onCancelar, onMovimentar, onBack, showProjeto = false,
}) => {
  const [loadingDanfeId, setLoadingDanfeId] = useState<number | null>(null);
  const current = currentCicloOf(grupo);
  const currentExtra = current as (Ciclo & Record<string, any>) | null;
  const currentIsOpen = current?.situacao === 'ATIVO';
  const financeiros = grupo.ciclos.filter(c => c.parcela_total != null || c.valor_amortizacao != null);

  // Ações do ciclo: uma à vista (editar; sem ciclo aberto, novo ciclo) e o resto
  // em "Mais ações". Encerrar e cancelar ficam neutros, separados por uma linha;
  // o vermelho só aparece no diálogo de confirmação (D-09).
  const canEdit = !!current && currentIsOpen && perm.canUpdate;
  // Bloco B11 (ABI-07): encerrar a partir de Pendente, Em implantação, Ativo, Em processo de devolução e Devolvido; cancelar só em Pendente e Em
  // implantação, com base_instalada excluir (depois de Ativo, o ciclo é encerrado).
  // Bloco B12 (ABI-08): o destino de uma Troca de Endereço ainda não efetivada não é encerrado nem cancelado (conclua ou desista da troca).
  const destinoTravado = !!current && destinoNaoEfetivado(current, grupo.ciclos);
  const canClose = canEdit && !!current && podeEncerrar(current.status) && !destinoTravado;
  const canCancel = !!current && currentIsOpen && perm.canDelete && podeCancelar(current.status) && !destinoTravado;
  const mainAction: 'edit' | 'create' | null = canEdit ? 'edit' : perm.canCreate ? 'create' : null;
  const menuCreate = perm.canCreate && mainAction !== 'create';
  // Bloco B12: as movimentações do ciclo atual e da origem Em movimentação (o ciclo atual pode ser o destino da Troca de Endereço).
  const origemEmMovimentacao = grupo.ciclos.find(c => c.status === 'EM_MOVIMENTACAO' && c.id !== current?.id) ?? null;
  const movimentacoes: { acao: AcaoMovimentacao; ciclo: Ciclo }[] = [];
  if (onMovimentar) {
    for (const ciclo of [current, origemEmMovimentacao]) {
      if (!ciclo) continue;
      for (const acao of acoesDeMovimentacao(ciclo, grupo.ciclos, perm))
        if (!movimentacoes.some(m => m.acao === acao)) movimentacoes.push({ acao, ciclo });
    }
  }
  const aviso = avisoDaTroca(grupo.ciclos);
  const hasMenu = menuCreate || canClose || canCancel || movimentacoes.length > 0;

  const viewDanfe = async (cicloId: number) => {
    setLoadingDanfeId(cicloId);
    try {
      await openDanfe(cicloId);
    } catch (err) {
      notify.error(apiErrorMessage(err, 'Não foi possível gerar a DANFE.'));
    } finally {
      setLoadingDanfeId(null);
    }
  };

  const semCicloAtivo = (
    <EmptyState compact title="Nenhum ciclo em andamento" description="Este ativo não possui ciclo registrado." />
  );

  return (
    <div className="flex min-h-0 flex-1 flex-col overflow-hidden bg-slate-50">
      {/* Cabeçalho do ativo */}
      <div className="flex-shrink-0 border-b border-slate-200 bg-white px-5 py-4">
        <Button variant="ghost" size="sm" className="-ml-2 mb-2 md:hidden" onClick={onBack} leftIcon={<ArrowLeft className="h-4 w-4" aria-hidden="true" />}>
          Voltar para a lista
        </Button>
        {/* Cabeçalho enxuto: nome, status, identificação e ações. Cliente, contrato,
            fabricante, loja e datas ficam só na Visão geral (sem repetição). */}
        <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-2">
          <div className="min-w-0 flex-1">
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-lg font-semibold leading-snug text-slate-900">{grupo.descricao}</h2>
              {current && <StatusBadge domain="ciclo" status={current.status} />}
            </div>
            <p className="mt-0.5 break-all text-sm text-slate-600">{ativoIdentifiers(grupo) || SEM_IDENTIFICACAO}</p>
          </div>
          <div className="flex flex-shrink-0 flex-wrap items-center gap-2">
            <Button asChild variant="ghost" size="sm">
              <Link to={`/ativos/${grupo.ativo_id}/dossie`}>
                <BookOpen className="h-4 w-4" aria-hidden="true" />
                Ver dossiê do ativo
              </Link>
            </Button>
            {(mainAction || hasMenu) && (
              <div role="group" aria-label="Ações do ciclo" className="flex items-center gap-2">
                {mainAction === 'edit' && current && (
                  <Button variant="secondary" size="sm" onClick={() => onEdit(current)} leftIcon={<Pencil className="h-4 w-4" aria-hidden="true" />}>
                    Editar ciclo
                  </Button>
                )}
                {mainAction === 'create' && (
                  <Button variant="secondary" size="sm" onClick={() => onCreate(grupo.ativo_id)} leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />}>
                    Novo ciclo deste ativo
                  </Button>
                )}
                {hasMenu && (
                  <DropdownMenu modal={false}>
                    <DropdownMenuTrigger asChild>
                      <Button variant="secondary" size="sm" rightIcon={<ChevronDown className="h-4 w-4" aria-hidden="true" />}>
                        Mais ações
                      </Button>
                    </DropdownMenuTrigger>
                    <DropdownMenuContent align="end">
                      {menuCreate && (
                        <DropdownMenuItem icon={<Plus aria-hidden="true" />} onSelect={() => onCreate(grupo.ativo_id)}>
                          Novo ciclo deste ativo
                        </DropdownMenuItem>
                      )}
                      {menuCreate && (canClose || canCancel) && <DropdownMenuSeparator />}
                      {canClose && current && (
                        <DropdownMenuItem icon={<CircleStop aria-hidden="true" />} onSelect={() => onEncerrar(current)}>
                          Encerrar ciclo
                        </DropdownMenuItem>
                      )}
                      {canCancel && current && (
                        <DropdownMenuItem icon={<Ban aria-hidden="true" />} onSelect={() => onCancelar(current)}>
                          Cancelar ciclo
                        </DropdownMenuItem>
                      )}
                      {movimentacoes.length > 0 && (menuCreate || canClose || canCancel) && <DropdownMenuSeparator />}
                      {movimentacoes.map(({ acao, ciclo }) => (
                        <DropdownMenuItem key={acao} icon={<ArrowRightLeft aria-hidden="true" />} onSelect={() => onMovimentar?.(acao, ciclo)}>
                          {ACAO_MOVIMENTACAO_LABELS[acao]}{ciclo.id !== current?.id ? ` (${ciclo.ciclo_codigo})` : ''}
                        </DropdownMenuItem>
                      ))}
                    </DropdownMenuContent>
                  </DropdownMenu>
                )}
              </div>
            )}
          </div>
        </div>
      </div>

      {/* Abas (UX-010, aba guardada no endereço — UX-006) */}
      <Tabs value={tab} onValueChange={v => onTabChange(v as DetailTab)} className="flex min-h-0 flex-1 flex-col">
        <div className="flex-shrink-0 border-b border-slate-200 bg-white px-5">
          <TabsList aria-label="Seções do ativo" className="border-b-0">
            {DETAIL_TABS.map(t => (
              <TabsTrigger
                key={t.value}
                value={t.value}
                onClick={() => onTabChange(t.value)}
                count={t.value === 'ciclos' ? grupo.total_ciclos : undefined}
              >
                {t.label}
              </TabsTrigger>
            ))}
          </TabsList>
        </div>

        <div className="min-h-0 flex-1 overflow-y-auto">
          {/* Visão geral */}
          <TabsContent value="visao-geral" className="p-5">
            {aviso && (
              <div role="status" className="mb-4 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
                <span>
                  <strong className="font-semibold">{AVISO_DESTINO_ATIVO}</strong>
                  <span className="ml-1">({aviso.origem.ciclo_codigo} → {aviso.destino.ciclo_codigo})</span>
                </span>
                {onMovimentar && perm.canUpdate && (
                  <Button variant="secondary" size="sm" onClick={() => onMovimentar('concluir-troca', aviso.origem)}>
                    {ACAO_MOVIMENTACAO_LABELS['concluir-troca']}
                  </Button>
                )}
              </div>
            )}
            {current ? (
              <div className="space-y-4">
                <Card>
                  <InfoGroup
                    title="Equipamento"
                    items={[
                      { label: 'Tipo de ativo', value: grupo.tipo_ativo },
                      { label: 'Fabricante', value: grupo.fabricante },
                      { label: 'Modelo', value: grupo.modelo },
                    ]}
                  />
                  <InfoGroup
                    title="Ciclo atual"
                    className="mt-5 border-t border-slate-200 pt-5 first:mt-0 first:border-t-0 first:pt-0"
                    items={[
                      { label: 'Cliente', value: current.cliente_razao_social },
                      ...(showProjeto ? [{
                        label: 'Projeto',
                        value: grupo.projeto_codigo_atual
                          ? `${grupo.projeto_codigo_atual}${grupo.projeto_nome_atual ? ` — ${grupo.projeto_nome_atual}` : ''}`
                          : undefined,
                      }] : []),
                      { label: 'Contrato', value: current.numero_contrato },
                      { label: 'Loja', value: lojaTexto({ codigo_terceiros: currentExtra?.cliente_codigo_terceiros, nome_fantasia: currentExtra?.cliente_nome_fantasia, cidade: currentExtra?.cliente_cidade, uf: currentExtra?.cliente_uf }, true) ?? undefined },
                      { label: 'Localização', value: current.localizacao },
                      { label: 'Início do ciclo', value: current.data_inicio ? formatDate(current.data_inicio) : undefined },
                      {
                        label: 'Parcelas',
                        value: current.parcela_total != null ? `${current.parcela_atual ?? 0}/${current.parcela_total}` : undefined,
                      },
                      {
                        label: 'Valor da parcela',
                        value: current.valor_amortizacao != null ? formatMoney(current.valor_amortizacao) : undefined,
                      },
                      { label: 'Status operacional', value: current.status_operacional ? statusOperacionalLabel(current.status_operacional) : undefined },
                      {
                        label: 'Monitoramento',
                        value: current.monitoramento
                          ? `${simNaoLabel(current.monitoramento)}${current.monitoramento === 'NAO' && current.motivo_monitoramento ? ` (motivo: ${motivoMonitoramentoLabel(current.motivo_monitoramento)})` : ''}`
                          : undefined,
                      },
                      { label: 'ID Pricing', value: current.id_pricing || undefined },
                    ]}
                  >
                    {current.observacao && <InfoItem label="Observação" wide>{current.observacao}</InfoItem>}
                  </InfoGroup>
                </Card>
                {current.troca_tecnica === 'SIM' && (
                  <Card>
                    <p className="text-sm font-semibold text-slate-800">Troca técnica registrada</p>
                    {current.ciclo_substituto_id && (
                      <p className="mt-0.5 text-sm text-slate-600">
                        Substitui o ciclo {currentExtra?.ciclo_substituido_codigo ?? `#${current.ciclo_substituto_id}`}
                      </p>
                    )}
                  </Card>
                )}
                {current.motivo_movimentacao && (
                  <Card>
                    <p className="text-sm font-semibold text-slate-800">{MOTIVO_MOVIMENTACAO_LABELS[current.motivo_movimentacao]}</p>
                    <p className="mt-0.5 text-sm text-slate-600">
                      Ciclo de origem: {grupo.ciclos.find(c => c.id === current.ciclo_origem_id)?.ciclo_codigo ?? `#${current.ciclo_origem_id}`}
                      {current.data_saida_localidade_origem ? ` · Data de Saída: ${formatDate(current.data_saida_localidade_origem)}` : ''}
                    </p>
                  </Card>
                )}
              </div>
            ) : semCicloAtivo}
          </TabsContent>

          {/* Ciclos */}
          <TabsContent value="ciclos" className="space-y-3 p-5">
            {grupo.ciclos.length === 0 ? (
              <EmptyState compact title="Nenhum ciclo registrado" description="Crie o primeiro ciclo para este ativo." />
            ) : grupo.ciclos.map(ciclo => {
              const code = ciclo.ciclo_codigo;
              const timeline = timelines.get(ciclo.id);
              const isOpenCiclo = ciclo.situacao === 'ATIVO';
              const travado = destinoNaoEfetivado(ciclo, grupo.ciclos);
              const acoesDoCiclo = onMovimentar ? acoesDeMovimentacao(ciclo, grupo.ciclos, perm) : [];
              const origemDoCiclo = ciclo.ciclo_origem_id ? grupo.ciclos.find(c => c.id === ciclo.ciclo_origem_id) : undefined;
              return (
                <article key={ciclo.id} className="overflow-hidden rounded-xl border border-slate-200 bg-white">
                  <div className="flex flex-wrap items-start justify-between gap-3 px-5 py-4">
                    <div className="min-w-0">
                      <div className="flex flex-wrap items-center gap-2">
                        <Button variant="link" className="font-mono text-sm" onClick={() => onOpenDetail(ciclo.id)}>
                          {code}
                        </Button>
                        <StatusBadge domain="ciclo" status={ciclo.status} />
                        <Situacao value={ciclo.situacao} />
                      </div>
                      <p className="mt-1 flex flex-wrap gap-x-4 gap-y-0.5 text-sm text-slate-600">
                        <span>Início: {formatDate(ciclo.data_inicio)}</span>
                        {ciclo.data_fim && <span>Fim: {formatDate(ciclo.data_fim)}</span>}
                        {ciclo.parcela_total != null && <span>Parcelas: {ciclo.parcela_atual ?? 0}/{ciclo.parcela_total}</span>}
                      </p>
                      <p className="mt-0.5 flex flex-wrap gap-x-3 text-sm text-slate-600">
                        {ciclo.cliente_razao_social && <span className="max-w-[16rem] truncate" title={ciclo.cliente_razao_social}>{ciclo.cliente_razao_social}</span>}
                        {showProjeto && ciclo.codigo_projeto && <span className="font-mono">{ciclo.codigo_projeto}</span>}
                        {ciclo.numero_contrato && <span>{ciclo.numero_contrato}</span>}
                      </p>
                      {ciclo.motivo_movimentacao && (
                        <p className="mt-0.5 text-sm text-slate-600">
                          {MOTIVO_MOVIMENTACAO_LABELS[ciclo.motivo_movimentacao]} · origem {origemDoCiclo?.ciclo_codigo ?? `#${ciclo.ciclo_origem_id}`}
                        </p>
                      )}
                    </div>
                    <div className="flex flex-shrink-0 items-center gap-1">
                      <IconButton
                        label={timeline ? `Ocultar histórico do ciclo ${code}` : `Ver histórico do ciclo ${code}`}
                        icon={<History />}
                        aria-expanded={!!timeline}
                        aria-controls={timeline ? `historico-ciclo-${ciclo.id}` : undefined}
                        className={timeline ? 'bg-slate-100 text-slate-900' : undefined}
                        onClick={() => onToggleTimeline(ciclo.id)}
                      />
                      {perm.canUpdate && isOpenCiclo && (
                        <>
                          <IconButton label={`Editar ciclo ${code}`} icon={<Pencil />} onClick={() => onEdit(ciclo)} />
                          {podeEncerrar(ciclo.status) && !travado && (
                            <IconButton label={`Encerrar ciclo ${code}`} icon={<CircleStop />} onClick={() => onEncerrar(ciclo)} />
                          )}
                        </>
                      )}
                      {perm.canDelete && isOpenCiclo && podeCancelar(ciclo.status) && !travado && (
                        <IconButton label={`Cancelar ciclo ${code}`} icon={<Ban />} onClick={() => onCancelar(ciclo)} />
                      )}
                      {acoesDoCiclo.length > 0 && (
                        <DropdownMenu modal={false}>
                          <DropdownMenuTrigger asChild>
                            <IconButton label={`Movimentações do ciclo ${code}`} icon={<MoreHorizontal />} />
                          </DropdownMenuTrigger>
                          <DropdownMenuContent align="end">
                            {acoesDoCiclo.map(acao => (
                              <DropdownMenuItem key={acao} icon={<ArrowRightLeft aria-hidden="true" />} onSelect={() => onMovimentar?.(acao, ciclo)}>
                                {ACAO_MOVIMENTACAO_LABELS[acao]}
                              </DropdownMenuItem>
                            ))}
                          </DropdownMenuContent>
                        </DropdownMenu>
                      )}
                    </div>
                  </div>
                  {timeline && (
                    <div id={`historico-ciclo-${ciclo.id}`} className="border-t border-slate-200">
                      <p className="flex items-center gap-2 border-b border-slate-200 bg-white px-4 py-2 text-sm font-semibold text-slate-700">
                        <History className="h-4 w-4 text-slate-500" aria-hidden="true" />
                        Histórico do ciclo {code}
                      </p>
                      <TimelinePanel state={timeline} cicloCode={code} onRetry={() => onRetryTimeline(ciclo.id)} />
                    </div>
                  )}
                </article>
              );
            })}
          </TabsContent>

          {/* Histórico */}
          <TabsContent value="historico" className="space-y-4 p-5">
            {grupo.ciclos.length === 0 ? (
              <EmptyState compact title="Sem histórico disponível" description="Nenhum ciclo registrado para este ativo." />
            ) : grupo.ciclos.map(ciclo => (
              <article key={ciclo.id} className="overflow-hidden rounded-xl border border-slate-200 bg-white">
                <div className="flex flex-wrap items-center gap-2 border-b border-slate-200 bg-white px-5 py-3">
                  <h3 className="font-mono text-sm font-semibold text-slate-900">{ciclo.ciclo_codigo}</h3>
                  <StatusBadge domain="ciclo" status={ciclo.status} />
                </div>
                <TimelinePanel
                  state={timelines.get(ciclo.id) ?? { loading: true, data: null, error: null }}
                  cicloCode={ciclo.ciclo_codigo}
                  onRetry={() => onRetryTimeline(ciclo.id)}
                />
              </article>
            ))}
          </TabsContent>

          {/* Documentos */}
          <TabsContent value="documentos" className="space-y-4 p-5">
            {!current ? (
              <EmptyState compact title="Sem documentos" description="Nenhum ciclo para exibir documentos." />
            ) : (
              <>
                {(current.nf_saida || current.xml_nf) && (
                  <Card title="NF de envio ao cliente">
                    <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                      {current.nf_saida && (
                        <InfoItem label="Número">{current.nf_saida}{current.nf_saida_serie ? ` / Série ${current.nf_saida_serie}` : ''}</InfoItem>
                      )}
                      {current.data_nf_saida && <InfoItem label="Data de emissão">{formatDate(current.data_nf_saida)}</InfoItem>}
                      {current.chave_acesso_nf_saida && (
                        <InfoItem label="Chave de acesso" wide><span className="break-all font-mono text-xs">{current.chave_acesso_nf_saida}</span></InfoItem>
                      )}
                      {current.observacao_fiscal && <InfoItem label="Observação fiscal" wide>{current.observacao_fiscal}</InfoItem>}
                    </dl>
                    {current.xml_nf && (
                      <Button
                        variant="secondary"
                        size="sm"
                        className="mt-4"
                        loading={loadingDanfeId === current.id}
                        loadingText="Gerando DANFE..."
                        leftIcon={<Eye className="h-4 w-4" aria-hidden="true" />}
                        onClick={() => viewDanfe(current.id)}
                      >
                        Visualizar DANFE
                      </Button>
                    )}
                  </Card>
                )}
                {(current.nf_devolucao_numero || current.nf_devolucao) && (
                  <Card title="NF de devolução/retorno">
                    <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                      <InfoItem label="Número">
                        {current.nf_devolucao_numero || current.nf_devolucao}
                        {current.nf_devolucao_serie ? ` / Série ${current.nf_devolucao_serie}` : ''}
                      </InfoItem>
                      {current.nf_devolucao_data_emissao && <InfoItem label="Data de emissão">{formatDate(current.nf_devolucao_data_emissao)}</InfoItem>}
                      {current.nf_devolucao_chave_acesso && (
                        <InfoItem label="Chave de acesso" wide><span className="break-all font-mono text-xs">{current.nf_devolucao_chave_acesso}</span></InfoItem>
                      )}
                      {current.nf_devolucao_observacao && <InfoItem label="Observação" wide>{current.nf_devolucao_observacao}</InfoItem>}
                    </dl>
                  </Card>
                )}
                {!current.nf_saida && !current.xml_nf && !current.nf_devolucao_numero && !current.nf_devolucao && (
                  <EmptyState
                    compact
                    icon={<FileText className="h-6 w-6" />}
                    title="Nenhum documento fiscal"
                    description="As NFs de envio e de devolução aparecem aqui quando registradas."
                  />
                )}
              </>
            )}
          </TabsContent>

          {/* Financeiro */}
          <TabsContent value="financeiro" className="space-y-4 p-5">
            {financeiros.length === 0 ? (
              <EmptyState compact title="Sem informações financeiras" description="Os ciclos deste ativo não têm valores registrados." />
            ) : financeiros.map(ciclo => (
              <Card key={ciclo.id}>
                <div className="mb-4 flex flex-wrap items-center gap-2">
                  <h3 className="font-mono text-sm font-semibold text-slate-900">{ciclo.ciclo_codigo}</h3>
                  <StatusBadge domain="ciclo" status={ciclo.status} />
                </div>
                <dl className="grid grid-cols-1 gap-4 sm:grid-cols-3">
                  {ciclo.valor_amortizacao != null && <InfoItem label="Valor da parcela">{formatMoney(ciclo.valor_amortizacao)}</InfoItem>}
                  {ciclo.parcela_total != null && <InfoItem label="Parcelas">{ciclo.parcela_atual ?? 0}/{ciclo.parcela_total}</InfoItem>}
                  {ciclo.saldo_residual != null && <InfoItem label="Saldo residual">{formatMoney(ciclo.saldo_residual)}</InfoItem>}
                </dl>
                {ciclo.parcela_total != null && ciclo.parcela_total > 0 && (
                  <div className="mt-4 border-t border-slate-200 pt-4">
                    <div className="mb-1.5 flex items-center justify-between text-xs">
                      <span id={`progresso-${ciclo.id}`} className="font-medium text-slate-600">Parcelas pagas</span>
                      <span className="font-semibold text-slate-800">{percent(ciclo)}%</span>
                    </div>
                    <div
                      role="progressbar"
                      aria-labelledby={`progresso-${ciclo.id}`}
                      aria-valuemin={0}
                      aria-valuemax={100}
                      aria-valuenow={percent(ciclo)}
                      className="h-1.5 overflow-hidden rounded-full bg-slate-200"
                    >
                      <div className="h-full rounded-full bg-slate-600" style={{ width: `${percent(ciclo)}%` }} />
                    </div>
                  </div>
                )}
              </Card>
            ))}
          </TabsContent>
        </div>
      </Tabs>
    </div>
  );
};
