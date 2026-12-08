import React, { Component, useCallback, useEffect, useId, useState } from 'react';
import {
  Activity,
  BarChart2,
  Building2,
  Clock,
  FileText,
  FolderKanban,
  HardDrive,
  Info,
  LayoutDashboard,
  Lock,
  Package,
  RefreshCw,
  ShieldOff,
  TrendingDown,
  Undo2,
  Wallet,
} from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { dashboardService } from '../services/dashboardService';
import type { DashboardPayload, DashboardFilters } from '../services/dashboardService';
import { SkeletonKpiGrid } from '../components/ui/SkeletonKpiGrid';
import { FavoritePageButton } from '../components/FavoritePageButton';
import {
  Badge,
  Button,
  DateRangeFilter,
  EmptyState,
  ErrorState,
  Field,
  IconButton,
  PageHeader,
  Select,
  StatusBadge,
} from '../components/ui';
import type { StatusTone } from '../utils/statusRegistry';
import { statusLabel, statusOptions } from '../utils/statusRegistry';
import { SITUACAO_LABELS, enumOptions, statusOperacionalLabel } from '../utils/enumLabels';
import { formatMoney, formatNumber, pluralize } from '../utils/format';
import { cn } from '../lib/utils';

const PAGE_TITLE = 'Dashboard da Base Instalada';

// ─── error boundary ───────────────────────────────────────────────────────────

class DashboardErrorBoundary extends Component<
  { children: React.ReactNode },
  { error: string | null }
> {
  constructor(props: { children: React.ReactNode }) {
    super(props);
    this.state = { error: null };
  }
  static getDerivedStateFromError(err: Error) {
    return { error: err?.message ?? 'Erro inesperado ao exibir os indicadores.' };
  }
  render() {
    if (this.state.error) {
      return (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState
            title="Não foi possível exibir os indicadores."
            description={this.state.error}
            retryLabel="Recarregar página"
            onRetry={() => { this.setState({ error: null }); window.location.reload(); }}
          />
        </div>
      );
    }
    return this.props.children;
  }
}

// ─── permission hook ──────────────────────────────────────────────────────────

function useModulePermission(moduleName: string) {
  const { permissions } = useAuth();
  const safePerm = Array.isArray(permissions) ? permissions : [];
  const perm = safePerm.find((p) => p.module_name === moduleName);
  return {
    canRead: perm?.can_read ?? false,
    canCreate: perm?.can_create ?? false,
    canUpdate: perm?.can_update ?? false,
    canDelete: perm?.can_delete ?? false,
  };
}

// ─── options ──────────────────────────────────────────────────────────────────

const SITUACAO_OPTIONS = enumOptions(SITUACAO_LABELS);
const STATUS_CICLO_OPTIONS = statusOptions('ciclo', [
  'PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'ENCERRADO', 'INATIVO', 'CANCELADO',
]);

// ─── sub-components ───────────────────────────────────────────────────────────

const cardClass = 'rounded-xl border border-slate-200 bg-white shadow-sm';

interface KpiDefinition {
  id: string;
  label: string;
  value: string;
  /** O que o indicador conta (UX-039). */
  definition: string;
  icon: React.ReactNode;
  /** Tom semântico só quando o número pede ação (D-08). */
  tone?: StatusTone;
  toneLabel?: string;
}

/** Indicador principal: número em destaque e definição sempre visível. */
function PrimaryKpi({ kpi }: { kpi: KpiDefinition }) {
  const toneText = kpi.tone === 'warning' ? 'text-warning-fg' : kpi.tone === 'danger' ? 'text-danger-fg' : 'text-slate-900';
  return (
    <div className={cn(cardClass, 'flex min-w-0 flex-col gap-2 p-4')}>
      <div className="flex items-center gap-2 text-slate-600">
        <span className="flex h-8 w-8 flex-shrink-0 items-center justify-center rounded-lg bg-slate-100 text-slate-600">{kpi.icon}</span>
        <p className="text-sm font-medium leading-snug text-slate-700">{kpi.label}</p>
      </div>
      <div className="flex flex-wrap items-baseline gap-2">
        <p className={cn('text-3xl font-semibold leading-tight tabular-nums', toneText)}>{kpi.value}</p>
        {kpi.tone && kpi.toneLabel && <Badge tone={kpi.tone}>{kpi.toneLabel}</Badge>}
      </div>
      <p className="text-xs leading-relaxed text-slate-600">{kpi.definition}</p>
    </div>
  );
}

/** Indicador complementar: compacto, com a definição na dica (mouse e teclado). */
function SecondaryKpi({ kpi }: { kpi: KpiDefinition }) {
  const defId = useId();
  return (
    <div className="min-w-0 px-4 py-3">
      <dt className="flex items-center gap-1.5 text-sm text-slate-700">
        <span className="flex-shrink-0 text-slate-500">{kpi.icon}</span>
        <span>{kpi.label}</span>
        <IconButton
          label={`Sobre o indicador ${kpi.label}`}
          icon={<Info />}
          size="sm"
          tooltipContent={kpi.definition}
          aria-describedby={defId}
        />
        <span id={defId} className="sr-only">{kpi.definition}</span>
      </dt>
      <dd className="pl-[1.375rem] text-lg font-semibold tabular-nums text-slate-900">{kpi.value}</dd>
    </div>
  );
}

interface DistTableProps {
  title: string;
  rows: Array<{ label: string; total: number }> | undefined;
}

function DistTable({ title, rows }: DistTableProps) {
  const safeRows = Array.isArray(rows) ? rows : [];
  const max = safeRows.length > 0 ? Math.max(...safeRows.map(r => r.total)) : 1;
  return (
    <div className={cn(cardClass, 'overflow-hidden')}>
      <div className="flex items-center justify-between gap-2 border-b border-slate-200 px-4 py-3">
        <h3 className="text-sm font-semibold text-slate-900">{title}</h3>
        {safeRows.length > 0 && <Badge>{pluralize(safeRows.length, 'item', 'itens')}</Badge>}
      </div>
      {safeRows.length === 0 ? (
        <p className="px-4 py-8 text-center text-sm text-slate-600">Sem dados disponíveis</p>
      ) : (
        <ul className="divide-y divide-slate-100">
          {safeRows.map((row, i) => {
            const pct = max > 0 ? Math.round((row.total / max) * 100) : 0;
            return (
              <li key={`${row.label}-${i}`} className="px-4 py-2.5">
                <div className="mb-1 flex items-start justify-between gap-2">
                  <span className="min-w-0 break-words text-sm text-slate-700">{row.label}</span>
                  <span className="flex-shrink-0 text-sm font-semibold tabular-nums text-slate-900">{formatNumber(row.total)}</span>
                </div>
                {/* Barra decorativa (o número acima é a informação); contraste ≥ 3:1 com o trilho. */}
                <div className="h-1.5 w-full overflow-hidden rounded-full bg-slate-100" aria-hidden="true">
                  <div className="h-full rounded-full bg-slate-600" style={{ width: `${pct}%` }} />
                </div>
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}

interface AlertItem {
  id: number;
  ciclo_codigo?: string | null;
  ativo_descricao?: string | null;
}

function AlertList({ title, description, items, tone }: { title: string; description: string; items: AlertItem[] | undefined; tone: StatusTone }) {
  const safeItems = Array.isArray(items) ? items : [];
  const hasItems = safeItems.length > 0;
  return (
    <div className={cn(cardClass, 'overflow-hidden')}>
      <div className="border-b border-slate-200 px-4 py-3">
        <div className="flex items-center justify-between gap-2">
          <h3 className="text-sm font-semibold text-slate-900">{title}</h3>
          <Badge tone={hasItems ? tone : 'neutral'}>{pluralize(safeItems.length, 'ciclo', 'ciclos')}</Badge>
        </div>
        <p className="mt-0.5 text-xs text-slate-600">{description}</p>
      </div>
      {!hasItems ? (
        <p className="px-4 py-4 text-sm text-slate-600">Nenhum item.</p>
      ) : (
        <ul className="divide-y divide-slate-100">
          {safeItems.slice(0, 5).map((item) => (
            <li key={item.id} className="px-4 py-2">
              <p className="text-sm font-medium text-slate-900">{item.ciclo_codigo ?? `#${item.id}`}</p>
              {item.ativo_descricao && <p className="text-xs text-slate-600">{item.ativo_descricao}</p>}
            </li>
          ))}
          {safeItems.length > 5 && (
            <li className="px-4 py-2 text-xs text-slate-600">+{safeItems.length - 5} mais</li>
          )}
        </ul>
      )}
    </div>
  );
}

// ─── main component ───────────────────────────────────────────────────────────

const DashboardInner: React.FC = () => {
  const { activeBU, activeProject } = useAuth();
  // AJ-BI-02 (bloco B09): com Projeto ativo, os números são só dele (o servidor aplica o contexto); com "Todos os Projetos", a abrangência.
  const projetoAtivoTexto = activeProject ? `${activeProject.codigo} — ${activeProject.nome}` : null;
  const { canRead } = useModulePermission('dashboard');
  const filtersHelpId = useId();

  const buId = activeBU?.business_unit_id ?? null;
  const [data, setData] = useState<DashboardPayload | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [formFilters, setFormFilters] = useState<DashboardFilters>({});
  const [filters, setFilters] = useState<DashboardFilters>({});

  const load = useCallback(async (f: DashboardFilters) => {
    if (!buId) return;
    setLoading(true);
    setError(null);
    try {
      const res = await dashboardService.get(f);
      setData((res.data as any)?.data ?? res.data ?? null);
    } catch (err: any) {
      setError(err?.response?.data?.message ?? err?.message ?? 'Erro ao carregar indicadores.');
    } finally {
      setLoading(false);
    }
  }, [buId]);

  useEffect(() => {
    if (buId && canRead) {
      load(filters);
    }
     
  }, [buId, canRead]);

  function handleFilterChange(field: keyof DashboardFilters, value: string) {
    setFormFilters((prev) => ({ ...prev, [field]: value || undefined }));
  }

  function handleApplyFilters(e?: React.FormEvent) {
    e?.preventDefault();
    setFilters(formFilters);
    load(formFilters);
  }

  function handleClearFilters() {
    setFormFilters({});
    setFilters({});
    load({});
  }

  function handleRefresh() {
    load(filters);
  }

  const kpis = data?.kpis;
  const dist = data?.distribuicoes;
  const alertas = data?.alertas;
  const recentes = data?.recentes;
  const hasFilters = Object.values(formFilters).some(v => v !== undefined && v !== '');

  const header = (
    <PageHeader
      title={PAGE_TITLE}
      description={activeBU?.business_unit_name
        ? `Visão consolidada da empresa ${activeBU.business_unit_name}${projetoAtivoTexto ? ` — só o Projeto ativo ${projetoAtivoTexto}` : ''}`
        : undefined}
      meta={<FavoritePageButton moduleName="dashboard" favoriteKey="dashboard" label="Dashboard" route="/dashboard" icon="layout-dashboard" />}
      actions={buId && canRead ? (
        <Button
          variant="secondary"
          onClick={handleRefresh}
          loading={loading}
          loadingText="Atualizando..."
          leftIcon={<RefreshCw className="h-4 w-4" aria-hidden="true" />}
        >
          Atualizar
        </Button>
      ) : undefined}
    />
  );

  // ─── sem BU selecionada ─────────────────────────────────────────────────────
  if (!buId) {
    return (
      <div className="space-y-6">
        {header}
        <div className={cardClass}>
          <EmptyState
            icon={<LayoutDashboard className="h-6 w-6" />}
            title="Selecione uma unidade de negócio (BU) ativa"
            description="Para ver os indicadores, selecione uma BU no seletor do cabeçalho."
          />
        </div>
      </div>
    );
  }

  // ─── sem permissão ──────────────────────────────────────────────────────────
  if (!canRead) {
    return (
      <div className="space-y-6">
        {header}
        <div className={cardClass}>
          <EmptyState
            icon={<ShieldOff className="h-6 w-6" />}
            title="Sem permissão de acesso"
            description="Seu perfil não tem acesso de leitura a estes indicadores. Solicite ao administrador."
          />
        </div>
      </div>
    );
  }

  const primaryKpis: KpiDefinition[] = kpis ? [
    {
      id: 'ciclosAtivos',
      label: 'Ciclos ativos',
      value: formatNumber(kpis.ciclosAtivos),
      definition: 'Ciclos com status Ativo: equipamento implantado e em operação no cliente. Não inclui pendentes, em implantação nem em devolução.',
      icon: <Activity className="h-4 w-4" aria-hidden="true" />,
    },
    {
      id: 'ciclosEmDevolucao',
      label: 'Em devolução',
      value: formatNumber(kpis.ciclosEmDevolucao),
      definition: 'Ciclos não encerrados que já têm NF de devolução informada.',
      icon: <Undo2 className="h-4 w-4" aria-hidden="true" />,
      tone: kpis.ciclosEmDevolucao > 0 ? 'warning' : undefined,
      toneLabel: 'Requer acompanhamento',
    },
    {
      id: 'totalAtivos',
      label: 'Total de ativos',
      value: formatNumber(kpis.totalAtivos),
      definition: projetoAtivoTexto ? 'Equipamentos com ciclo no Projeto ativo, em qualquer status.' : 'Equipamentos cadastrados na empresa, em qualquer status.',
      icon: <HardDrive className="h-4 w-4" aria-hidden="true" />,
    },
    {
      id: 'saldoResidualTotal',
      label: 'Saldo residual',
      value: formatMoney(kpis.saldoResidualTotal),
      definition: 'Soma do saldo residual dos ciclos não encerrados (situação Ativo).',
      icon: <Wallet className="h-4 w-4" aria-hidden="true" />,
    },
  ] : [];

  const secondaryKpis: KpiDefinition[] = kpis ? [
    {
      id: 'ciclosEncerrados',
      label: 'Ciclos encerrados',
      value: formatNumber(kpis.ciclosEncerrados),
      definition: 'Ciclos com situação Encerrado.',
      icon: <Lock className="h-4 w-4" aria-hidden="true" />,
    },
    {
      id: 'tempoMedioCicloDias',
      label: 'Tempo médio de ciclo (dias)',
      value: kpis.tempoMedioCicloDias > 0 ? formatNumber(kpis.tempoMedioCicloDias) : '—',
      definition: 'Média de dias entre o início e o fim dos ciclos encerrados.',
      icon: <Clock className="h-4 w-4" aria-hidden="true" />,
    },
    {
      id: 'valorAmortizacaoTotal',
      label: 'Amortização total',
      value: formatMoney(kpis.valorAmortizacaoTotal),
      definition: 'Soma do valor de amortização dos ciclos não encerrados (situação Ativo).',
      icon: <TrendingDown className="h-4 w-4" aria-hidden="true" />,
    },
    {
      id: 'projetosAtivos',
      label: 'Projetos ativos',
      value: formatNumber(kpis.projetosAtivos),
      definition: projetoAtivoTexto ? 'O Projeto ativo, quando está com status Ativo.' : 'Projetos com status Ativo na empresa.',
      icon: <FolderKanban className="h-4 w-4" aria-hidden="true" />,
    },
    {
      id: 'contratosAtivos',
      label: 'Contratos ativos',
      value: formatNumber(kpis.contratosAtivos),
      definition: projetoAtivoTexto ? 'Contratos com status Ativo do Projeto ativo.' : 'Contratos com status Ativo na empresa.',
      icon: <FileText className="h-4 w-4" aria-hidden="true" />,
    },
    {
      id: 'clientesAtivos',
      label: 'Clientes ativos',
      value: formatNumber(kpis.clientesAtivos),
      definition: projetoAtivoTexto ? 'Clientes com status Ativo e Vínculo de Cliente Ativo no Projeto ativo.' : 'Clientes com status Ativo na empresa.',
      icon: <Building2 className="h-4 w-4" aria-hidden="true" />,
    },
  ] : [];

  const rowsOf = <T,>(raw: T[] | undefined, label: (r: T) => string, total: (r: T) => number) =>
    (Array.isArray(raw) ? raw : []).map(r => ({ label: label(r), total: Number(total(r) ?? 0) }));

  const alertCount =
    (alertas?.ativosEmDevolucao?.length ?? 0) +
    (alertas?.ciclosSemVinculoCompleto?.length ?? 0) +
    (alertas?.ativosComInconsistencia?.length ?? 0);

  // ─── render ─────────────────────────────────────────────────────────────────
  return (
    <div className="space-y-6">
      {header}

      {/* Erro ao carregar */}
      {error && (
        <div className={cardClass}>
          <ErrorState compact title="Não foi possível carregar os indicadores." description={error} onRetry={handleRefresh} retrying={loading} />
        </div>
      )}

      {/* Filtros (o Dashboard mantém "Aplicar": exceção documentada da UX-031) */}
      <section aria-labelledby="dash-filtros" className={cn(cardClass, 'p-4')}>
        <h2 id="dash-filtros" className="mb-3 text-base font-semibold text-slate-900">Filtros</h2>
        <form onSubmit={handleApplyFilters} noValidate>
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
            <DateRangeFilter
              className="sm:col-span-2"
              legend="Período de início do ciclo"
              hideLegend
              fromLabel="Data início (de)"
              toLabel="Data início (até)"
              value={{ from: formFilters.data_inicio ?? '', to: formFilters.data_fim ?? '' }}
              onChange={(range) => setFormFilters(prev => ({ ...prev, data_inicio: range.from || undefined, data_fim: range.to || undefined }))}
            />
            <Field label="Situação">
              <Select
                placeholder="Todas"
                options={SITUACAO_OPTIONS}
                value={formFilters.situacao ?? ''}
                onChange={(e) => handleFilterChange('situacao', e.target.value)}
                aria-describedby={filtersHelpId}
              />
            </Field>
            <Field label="Status do ciclo">
              <Select
                placeholder="Todos"
                options={STATUS_CICLO_OPTIONS}
                value={formFilters.status_ciclo ?? ''}
                onChange={(e) => handleFilterChange('status_ciclo', e.target.value)}
                aria-describedby={filtersHelpId}
              />
            </Field>
          </div>
          <p id={filtersHelpId} className="mt-3 flex items-start gap-1.5 text-xs text-slate-600">
            <Info className="mt-px h-3.5 w-3.5 flex-shrink-0 text-slate-500" aria-hidden="true" />
            <span>
              <strong className="font-semibold text-slate-700">Situação</strong> indica se o ciclo está em aberto (Ativo) ou encerrado.{' '}
              <strong className="font-semibold text-slate-700">Status</strong> indica a etapa do ciclo (Pendente, Em implantação, Ativo, Em processo de devolução…).
              Um ciclo em situação Ativo pode estar com status Pendente ou Em implantação.
            </span>
          </p>
          <div className="mt-3 flex flex-wrap justify-end gap-2">
            {hasFilters && (
              <Button variant="secondary" onClick={handleClearFilters}>Limpar filtros</Button>
            )}
            <Button type="submit" variant="primary">Aplicar filtros</Button>
          </div>
        </form>
      </section>

      {/* Skeleton loading — KPI + distribuições + alertas */}
      {loading && !data && (
        <>
          <p role="status" className="sr-only">Carregando indicadores...</p>
          <SkeletonKpiGrid cards={9} />
        </>
      )}

      {/* Sem dados (após carregamento) */}
      {!loading && !error && !data && (
        <div className={cardClass}>
          <EmptyState
            icon={<BarChart2 className="h-6 w-6" />}
            title="Ainda não há dados para exibir"
            description="Quando houver ativos, ciclos ou contratos cadastrados na empresa ativa, os indicadores aparecerão aqui."
            action={
              <Button variant="secondary" onClick={handleRefresh} leftIcon={<RefreshCw className="h-4 w-4" aria-hidden="true" />}>
                Tentar carregar
              </Button>
            }
          />
        </div>
      )}

      {/* Data loaded */}
      {data && (
        <>
          {/* Indicadores: 4 principais em destaque + complementares (UX-040) */}
          {kpis && (
            <section aria-labelledby="dash-indicadores" className="space-y-3">
              <h2 id="dash-indicadores" className="text-base font-semibold text-slate-900">Indicadores principais</h2>
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-4">
                {primaryKpis.map(kpi => <PrimaryKpi key={kpi.id} kpi={kpi} />)}
              </div>
              <div className={cardClass}>
                <h3 className="border-b border-slate-200 px-4 py-3 text-sm font-semibold text-slate-900">Outros indicadores</h3>
                <dl className="grid grid-cols-1 divide-y divide-slate-100 sm:grid-cols-2 sm:divide-y-0 lg:grid-cols-3">
                  {secondaryKpis.map(kpi => <SecondaryKpi key={kpi.id} kpi={kpi} />)}
                </dl>
              </div>
            </section>
          )}

          {/* Distributions */}
          {dist && (
            <section aria-labelledby="dash-distribuicoes">
              <h2 id="dash-distribuicoes" className="mb-3 text-base font-semibold text-slate-900">Distribuições</h2>
              <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
                <DistTable title="Ativos por status" rows={rowsOf(dist.ativosPorStatus, r => statusLabel('ativo', r.status), r => r.total)} />
                <DistTable title="Ciclos por status" rows={rowsOf(dist.ciclosPorStatus, r => statusLabel('ciclo', r.status), r => r.total)} />
                <DistTable
                  title="Ciclos por status operacional"
                  rows={rowsOf(dist.ciclosPorStatusOperacional, r => (r.status_operacional === 'Sem status' ? 'Sem status' : statusOperacionalLabel(r.status_operacional)), r => r.total)}
                />
                <DistTable title="Ativos por tipo" rows={rowsOf(dist.ativosPorTipo, r => r.tipo, r => r.total)} />
                <DistTable title="Ativos por fabricante" rows={rowsOf(dist.ativosPorFabricante, r => r.fabricante, r => r.total)} />
                <DistTable title="Ciclos por projeto" rows={rowsOf(dist.ciclosPorProjeto, r => r.projeto, r => r.total)} />
              </div>
            </section>
          )}

          {/* Alerts: sem alertas, só a mensagem neutra (UX-040) */}
          {alertas && (
            <section aria-labelledby="dash-alertas">
              <h2 id="dash-alertas" className="mb-3 text-base font-semibold text-slate-900">Alertas operacionais</h2>
              {alertCount === 0 ? (
                <p role="status" className={cn(cardClass, 'px-4 py-4 text-center text-sm text-slate-700')}>
                  ✓ Nenhum alerta operacional no momento.
                </p>
              ) : (
                <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
                  <AlertList
                    title="Em devolução"
                    description="Ciclos não encerrados com NF de devolução informada."
                    items={alertas.ativosEmDevolucao}
                    tone="warning"
                  />
                  <AlertList
                    title="Sem vínculo completo"
                    description="Ciclos não encerrados sem cliente, projeto ou contrato."
                    items={alertas.ciclosSemVinculoCompleto}
                    tone="warning"
                  />
                  <AlertList
                    title="Inconsistências"
                    description="Ciclos não encerrados cujo ativo não está com status Ativo."
                    items={alertas.ativosComInconsistencia}
                    tone="danger"
                  />
                </div>
              )}
            </section>
          )}

          {/* Recents */}
          {recentes && (
            <div className="grid grid-cols-1 gap-6 md:grid-cols-2">
              <section aria-labelledby="dash-ciclos-recentes" className={cn(cardClass, 'overflow-hidden')}>
                <div className="flex items-center gap-2 border-b border-slate-200 px-4 py-3">
                  <FolderKanban className="h-4 w-4 text-slate-500" aria-hidden="true" />
                  <h3 id="dash-ciclos-recentes" className="text-sm font-semibold text-slate-900">Ciclos recentes</h3>
                </div>
                {(!Array.isArray(recentes.ciclosRecentes) || recentes.ciclosRecentes.length === 0) ? (
                  <p className="px-4 py-6 text-center text-sm text-slate-600">Nenhum ciclo recente.</p>
                ) : (
                  <ul className="divide-y divide-slate-100">
                    {recentes.ciclosRecentes.slice(0, 8).map((c) => (
                      <li key={c.id} className="flex items-center justify-between gap-3 px-4 py-2">
                        <p className="min-w-0 truncate text-sm font-medium text-slate-900">
                          {c.ciclo_codigo}
                          {c.ativo_descricao && <span className="font-normal text-slate-600"> — {c.ativo_descricao}</span>}
                        </p>
                        <StatusBadge domain="ciclo" status={c.status} className="flex-shrink-0" />
                      </li>
                    ))}
                  </ul>
                )}
              </section>

              <section aria-labelledby="dash-ativos-recentes" className={cn(cardClass, 'overflow-hidden')}>
                <div className="flex items-center gap-2 border-b border-slate-200 px-4 py-3">
                  <Package className="h-4 w-4 text-slate-500" aria-hidden="true" />
                  <h3 id="dash-ativos-recentes" className="text-sm font-semibold text-slate-900">Ativos recentes</h3>
                </div>
                {(!Array.isArray(recentes.ativosRecentes) || recentes.ativosRecentes.length === 0) ? (
                  <p className="px-4 py-6 text-center text-sm text-slate-600">Nenhum ativo recente.</p>
                ) : (
                  <ul className="divide-y divide-slate-100">
                    {recentes.ativosRecentes.slice(0, 8).map((a) => (
                      <li key={a.id} className="flex items-center justify-between gap-3 px-4 py-2">
                        <div className="min-w-0">
                          <p className="truncate text-sm font-medium text-slate-900">{a.descricao}</p>
                          {a.numero_serie && <p className="truncate text-xs text-slate-600">{a.numero_serie}</p>}
                        </div>
                        <StatusBadge domain="ativo" status={a.status} className="flex-shrink-0" />
                      </li>
                    ))}
                  </ul>
                )}
              </section>
            </div>
          )}
        </>
      )}
    </div>
  );
};

export const Dashboard: React.FC = () => (
  <DashboardErrorBoundary>
    <DashboardInner />
  </DashboardErrorBoundary>
);
