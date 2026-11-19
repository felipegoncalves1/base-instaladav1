import React, { useCallback, useEffect, useState, Component } from 'react';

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
    return { error: err?.message ?? 'Erro inesperado no Dashboard.' };
  }
  render() {
    if (this.state.error) {
      return (
        <div className="flex flex-col items-center justify-center py-24 space-y-4">
          <div className="w-16 h-16 rounded-full bg-red-100 flex items-center justify-center">
            <span style={{ fontSize: 32 }}>⚠</span>
          </div>
          <p className="text-base font-semibold text-slate-700">Erro ao renderizar o Dashboard</p>
          <p className="text-sm text-slate-500 text-center max-w-sm">{this.state.error}</p>
          <button
            onClick={() => { this.setState({ error: null }); window.location.reload(); }}
            className="mt-2 px-4 py-2 text-sm font-semibold bg-primary text-white rounded-lg shadow-sm hover:shadow-md transition-shadow"
          >
            Recarregar
          </button>
        </div>
      );
    }
    return this.props.children;
  }
}
import {
  LayoutDashboard,
  RefreshCw,
  AlertTriangle,
  Package,
  FolderKanban,
  FileText,
  UserCheck,
  Database,
  Clock,
  ShieldOff,
  BarChart2,
  Activity,
} from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { dashboardService } from '../services/dashboardService';
import type { DashboardPayload, DashboardFilters } from '../services/dashboardService';
import { SkeletonKpiGrid } from '../components/ui/SkeletonKpiGrid';
import { FavoritePageButton } from '../components/FavoritePageButton';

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

// ─── helpers ──────────────────────────────────────────────────────────────────

function formatCurrency(value: number): string {
  return new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' }).format(value);
}

function formatNumber(value: number | null | undefined): string {
  if (value === null || value === undefined) return '—';
  return new Intl.NumberFormat('pt-BR').format(value);
}

// ─── sub-components ───────────────────────────────────────────────────────────

interface KpiCardProps {
  label: string;
  value: string;
  icon: React.ReactNode;
  colorClass?: string;
}

function KpiCard({ label, value, icon, colorClass = 'bg-primary/10 text-primary' }: KpiCardProps) {
  const displayStr = String(value ?? '—');
  const isAmber  = colorClass.includes('amber') || colorClass.includes('yellow') || colorClass.includes('warning');
  const isDanger = colorClass.includes('red') || colorClass.includes('danger');
  const isBlue   = colorClass.includes('blue');
  const gradientClass = isDanger ? 'kpi-gradient-danger' : isAmber ? 'kpi-gradient-warning' : isBlue ? 'kpi-gradient-blue' : 'kpi-gradient-primary';
  const accentClass   = isDanger ? 'card-accent-danger'  : isAmber ? 'card-accent-warning'  : isBlue ? 'card-accent-blue'  : 'card-accent-primary';
  return (
    <div className={`card card-lift ${gradientClass} ${accentClass} p-4 rounded-lg flex items-center gap-3 overflow-hidden min-w-0`}>
      <div className={`w-10 h-10 rounded-lg flex items-center justify-center flex-shrink-0 shadow-sm ${colorClass}`}>
        {icon}
      </div>
      <div className="min-w-0 flex-1">
        <p className="text-[10px] font-semibold text-slate-400 uppercase tracking-wider truncate leading-tight"
           title={label}>
          {label}
        </p>
        <p className="text-base font-bold text-[#111827] mt-0.5 truncate leading-tight tabular-nums"
           title={displayStr}>
          {displayStr}
        </p>
      </div>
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
    <div className="bg-white rounded-lg border border-[#e5e7eb] shadow-sm overflow-hidden">
      <div className="px-4 py-3 border-b border-[#e5e7eb] flex items-center justify-between">
        <h3 className="text-sm font-semibold text-[#111827]">{title}</h3>
        {safeRows.length > 0 && (
          <span className="text-[10px] font-semibold text-slate-400 bg-slate-100 px-2 py-0.5 rounded-full">
            {safeRows.length} itens
          </span>
        )}
      </div>
      {safeRows.length === 0 ? (
        <div className="empty-state py-8">
          <p className="text-xs text-[#9ca3af]">Sem dados disponíveis</p>
        </div>
      ) : (
        <ul className="divide-y divide-[#f3f4f6]">
          {safeRows.map((row, i) => {
            const pct = max > 0 ? Math.round((row.total / max) * 100) : 0;
            return (
              <li key={i} className="px-4 py-2.5 hover:bg-[#f9fafb] transition-colors">
                <div className="flex items-center justify-between mb-1">
                  <span className="text-xs text-slate-700 truncate max-w-[160px]" title={row.label}>{row.label}</span>
                  <span className="text-xs font-semibold text-[#111827] tabular-nums ml-2 flex-shrink-0">{formatNumber(row.total)}</span>
                </div>
                <div className="h-1 w-full bg-slate-100 rounded-full overflow-hidden">
                  <div
                    className="h-full bg-primary/40 rounded-full transition-all duration-500"
                    style={{ width: `${pct}%` }}
                  />
                </div>
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}

function AlertList({ title, items, color }: { title: string; items: any[]; color: string }) {
  const safeItems = Array.isArray(items) ? items : [];
  const borderClass = color === 'amber' ? 'border-amber-200 bg-amber-50' : color === 'orange' ? 'border-orange-200 bg-orange-50' : 'border-red-200 bg-red-50';
  const headClass = color === 'amber' ? 'border-amber-200 text-amber-800' : color === 'orange' ? 'border-orange-200 text-orange-800' : 'border-red-200 text-red-800';
  const textClass = color === 'amber' ? 'text-amber-700' : color === 'orange' ? 'text-orange-700' : 'text-red-700';
  return (
    <div className={`rounded-lg border shadow-sm overflow-hidden ${borderClass}`}>
      <div className={`px-4 py-3 border-b ${headClass}`}>
        <h3 className="text-sm font-semibold">{title} ({safeItems.length})</h3>
      </div>
      {safeItems.length === 0 ? (
        <p className={`px-4 py-4 text-sm ${textClass}`}>Nenhum item.</p>
      ) : (
        <ul className="divide-y divide-white/50">
          {safeItems.slice(0, 5).map((item: any, i: number) => (
            <li key={i} className="px-4 py-2">
              <p className={`text-sm font-medium ${textClass}`}>{item.ciclo_codigo ?? `#${item.id}`}</p>
              {item.ativo_descricao && (
                <p className={`text-xs ${textClass} opacity-80`}>{item.ativo_descricao}</p>
              )}
            </li>
          ))}
          {safeItems.length > 5 && (
            <li className={`px-4 py-2 text-xs ${textClass}`}>+{safeItems.length - 5} mais</li>
          )}
        </ul>
      )}
    </div>
  );
}

// ─── main component ───────────────────────────────────────────────────────────

const DashboardInner: React.FC = () => {
  const { activeBU } = useAuth();
  const { canRead } = useModulePermission('dashboard');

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

  function handleApplyFilters() {
    setFilters(formFilters);
    load(formFilters);
  }

  function handleRefresh() {
    load(filters);
  }

  const kpis = data?.kpis;
  const dist = data?.distribuicoes;
  const alertas = data?.alertas;
  const recentes = data?.recentes;

  function toDistRows(raw: any): Array<{ label: string; total: number }> {
    if (!Array.isArray(raw)) return [];
    return raw.map((r) => ({
      label: String(r.label ?? r.status ?? r.status_operacional ?? r.tipo ?? r.fabricante ?? r.projeto ?? r.nome ?? '—'),
      total: Number(r.total ?? r.count ?? 0),
    }));
  }

  // ─── sem BU selecionada ─────────────────────────────────────────────────────
  if (!buId) {
    return (
      <div className="flex flex-col items-center justify-center py-24 space-y-4">
        <div className="w-16 h-16 rounded-full bg-[#f3f4f6] flex items-center justify-center">
          <LayoutDashboard className="w-8 h-8 text-[#9ca3af]" />
        </div>
        <p className="text-base font-semibold text-slate-700">Selecione uma Business Unit ativa</p>
        <p className="text-sm text-slate-500 text-center max-w-xs">
          Para visualizar os indicadores do Dashboard, selecione uma BU ativa no menu superior.
        </p>
      </div>
    );
  }

  // ─── sem permissão ──────────────────────────────────────────────────────────
  if (!canRead) {
    return (
      <div className="flex flex-col items-center justify-center py-24 space-y-4">
        <div className="w-16 h-16 rounded-full bg-[#fef3c7] flex items-center justify-center">
          <ShieldOff className="w-8 h-8 text-[#d97706]" />
        </div>
        <p className="text-base font-semibold text-slate-700">Sem permissão de acesso</p>
        <p className="text-sm text-slate-500 text-center max-w-xs">
          Seu papel não possui acesso de leitura ao módulo Dashboard. Solicite ao administrador.
        </p>
      </div>
    );
  }

  // ─── render ─────────────────────────────────────────────────────────────────
  return (
    <div className="space-y-6">
      {/* Header */}
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-3">
          <div className="w-9 h-9 rounded-lg bg-primary/10 flex items-center justify-center">
            <LayoutDashboard className="w-5 h-5 text-primary" />
          </div>
          <div>
            <h1 className="text-xl font-bold text-[#111827]">Dashboard da Base Instalada</h1>
            <p className="text-xs text-slate-500">Visão consolidada — {activeBU?.business_unit_name}</p>
          </div>
          <FavoritePageButton moduleName="dashboard" favoriteKey="dashboard" label="Dashboard" route="/dashboard" icon="layout-dashboard" />
        </div>
        <button
          onClick={handleRefresh}
          disabled={loading}
          className="flex items-center gap-2 px-3 py-2 text-sm font-medium bg-white border border-[#e5e7eb] rounded-lg hover:bg-[#f9fafb] transition-colors disabled:opacity-50 text-slate-700"
        >
          <RefreshCw className={`w-4 h-4 ${loading ? 'animate-spin' : ''}`} />
          {loading ? 'Carregando...' : 'Atualizar'}
        </button>
      </div>

      {/* Error banner */}
      {error && (
        <div className="flex items-center gap-3 bg-red-50 border border-red-200 text-red-700 px-4 py-3 rounded-lg text-sm">
          <AlertTriangle className="w-4 h-4 flex-shrink-0" />
          {error}
          <button onClick={handleRefresh} className="ml-auto text-xs underline">Tentar novamente</button>
        </div>
      )}

      {/* Filter section */}
      <div className="bg-white p-4 rounded-lg border border-[#e5e7eb] shadow-sm">
        <p className="text-xs font-semibold text-slate-500 uppercase tracking-wider mb-3">Filtros</p>
        <div className="grid grid-cols-2 md:grid-cols-4 gap-3">
          <div>
            <label className="block text-xs font-medium text-slate-500 mb-1">Data início (de)</label>
            <input
              type="date"
              value={formFilters.data_inicio ?? ''}
              onChange={(e) => handleFilterChange('data_inicio', e.target.value)}
              className="w-full border border-[#e5e7eb] rounded-md px-3 py-1.5 text-sm text-slate-700 focus:outline-none focus:ring-2 focus:ring-primary/50"
            />
          </div>
          <div>
            <label className="block text-xs font-medium text-slate-500 mb-1">Data início (até)</label>
            <input
              type="date"
              value={formFilters.data_fim ?? ''}
              onChange={(e) => handleFilterChange('data_fim', e.target.value)}
              className="w-full border border-[#e5e7eb] rounded-md px-3 py-1.5 text-sm text-slate-700 focus:outline-none focus:ring-2 focus:ring-primary/50"
            />
          </div>
          <div>
            <label className="block text-xs font-medium text-slate-500 mb-1">Situação</label>
            <select
              value={formFilters.situacao ?? ''}
              onChange={(e) => handleFilterChange('situacao', e.target.value)}
              className="w-full border border-[#e5e7eb] rounded-md px-3 py-1.5 text-sm text-slate-700 focus:outline-none focus:ring-2 focus:ring-primary/50"
            >
              <option value="">Todas</option>
              <option value="ATIVO">Ativo</option>
              <option value="ENCERRADO">Encerrado</option>
            </select>
          </div>
          <div>
            <label className="block text-xs font-medium text-slate-500 mb-1">Status do ciclo</label>
            <select
              value={formFilters.status_ciclo ?? ''}
              onChange={(e) => handleFilterChange('status_ciclo', e.target.value)}
              className="w-full border border-[#e5e7eb] rounded-md px-3 py-1.5 text-sm text-slate-700 focus:outline-none focus:ring-2 focus:ring-primary/50"
            >
              <option value="">Todos</option>
              <option value="ATIVO">Ativo</option>
              <option value="PENDENTE">Pendente</option>
              <option value="EM_IMPLANTACAO">Em Implantação</option>
              <option value="EM_PROCESSO_DEVOLUCAO">Em Devolução</option>
              <option value="DEVOLVIDO">Devolvido</option>
              <option value="INATIVO">Inativo</option>
              <option value="CANCELADO">Cancelado</option>
            </select>
          </div>
        </div>
        <div className="mt-3 flex gap-2 justify-end">
          <button
            onClick={() => { setFormFilters({}); setFilters({}); load({}); }}
            className="px-3 py-1.5 text-sm text-slate-500 border border-[#e5e7eb] rounded-md hover:bg-[#f9fafb] transition-colors"
          >
            Limpar
          </button>
          <button
            onClick={handleApplyFilters}
            className="px-4 py-1.5 text-sm font-medium bg-primary text-white rounded-md hover:bg-primary/90 transition-colors"
          >
            Aplicar
          </button>
        </div>
      </div>

      {/* Skeleton loading — KPI + distribuições + alertas */}
      {loading && !data && <SkeletonKpiGrid cards={9} />}

      {/* Sem dados (após carregamento) */}
      {!loading && !error && !data && (
        <div className="flex flex-col items-center justify-center py-20 space-y-4 bg-white rounded-lg border border-[#e5e7eb]">
          <div className="w-16 h-16 rounded-full bg-[#f3f4f6] flex items-center justify-center">
            <BarChart2 className="w-8 h-8 text-[#9ca3af]" />
          </div>
          <p className="text-base font-semibold text-slate-700">Ainda não há dados para exibir</p>
          <p className="text-sm text-slate-500 text-center max-w-sm">
            Quando houver ativos, ciclos ou contratos cadastrados na BU ativa, os indicadores aparecerão aqui.
          </p>
          <button
            onClick={handleRefresh}
            className="mt-2 flex items-center gap-2 px-4 py-2 text-sm font-semibold bg-primary text-white rounded-lg shadow-sm hover:shadow-md transition-shadow hover:bg-primary/90 transition-colors"
          >
            <RefreshCw className="w-4 h-4" />
            Tentar carregar
          </button>
        </div>
      )}

      {/* Data loaded */}
      {data && (
        <>
          {/* KPI grid — auto-fit para nunca ultrapassar cards */}
          {kpis && (
            <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-4 xl:grid-cols-5 gap-3">
              <KpiCard label="Total de Ativos" value={formatNumber(kpis.totalAtivos)} icon={<Database className="w-5 h-5" />} />
              <KpiCard label="Ciclos Ativos" value={formatNumber(kpis.ciclosAtivos)} icon={<Activity className="w-5 h-5" />} colorClass="bg-green-100 text-green-700" />
              <KpiCard label="Ciclos Encerrados" value={formatNumber(kpis.ciclosEncerrados)} icon={<FolderKanban className="w-5 h-5" />} colorClass="bg-slate-100 text-slate-600" />
              <KpiCard label="Em Devolução" value={formatNumber(kpis.ciclosEmDevolucao)} icon={<Package className="w-5 h-5" />} colorClass="bg-orange-100 text-orange-700" />
              <KpiCard label="Projetos Ativos" value={formatNumber(kpis.projetosAtivos)} icon={<FolderKanban className="w-5 h-5" />} colorClass="bg-blue-100 text-blue-700" />
              <KpiCard label="Contratos Ativos" value={formatNumber(kpis.contratosAtivos)} icon={<FileText className="w-5 h-5" />} colorClass="bg-purple-100 text-purple-700" />
              <KpiCard label="Clientes Ativos" value={formatNumber(kpis.clientesAtivos)} icon={<UserCheck className="w-5 h-5" />} colorClass="bg-teal-100 text-teal-700" />
              <KpiCard label="Tempo Médio (dias)" value={kpis.tempoMedioCicloDias > 0 ? formatNumber(kpis.tempoMedioCicloDias) : '—'} icon={<Clock className="w-5 h-5" />} colorClass="bg-amber-100 text-amber-700" />
              <KpiCard label="Amortização Total" value={formatCurrency(kpis.valorAmortizacaoTotal)} icon={<Database className="w-5 h-5" />} colorClass="bg-indigo-100 text-indigo-700" />
              <KpiCard label="Saldo Residual" value={formatCurrency(kpis.saldoResidualTotal)} icon={<Database className="w-5 h-5" />} colorClass="bg-rose-100 text-rose-700" />
            </div>
          )}

          {/* Distributions */}
          {dist && (
            <div>
              <h2 className="text-sm font-semibold text-slate-500 uppercase tracking-wider mb-3">Distribuições</h2>
              <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 gap-4">
                <DistTable title="Ativos por Status" rows={toDistRows(dist.ativosPorStatus)} />
                <DistTable title="Ciclos por Status" rows={toDistRows(dist.ciclosPorStatus)} />
                <DistTable title="Ciclos por Status Operacional" rows={toDistRows(dist.ciclosPorStatusOperacional)} />
                <DistTable title="Ativos por Tipo" rows={toDistRows(dist.ativosPorTipo)} />
                <DistTable title="Ativos por Fabricante" rows={toDistRows(dist.ativosPorFabricante)} />
                <DistTable title="Ciclos por Projeto" rows={toDistRows(dist.ciclosPorProjeto)} />
              </div>
            </div>
          )}

          {/* Alerts */}
          {alertas && (
            <div>
              <h2 className="text-sm font-semibold text-slate-500 uppercase tracking-wider mb-3 flex items-center gap-2">
                <AlertTriangle className="w-4 h-4 text-amber-500" />
                Alertas Operacionais
              </h2>
              <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                <AlertList title="Em Devolução" items={alertas.ativosEmDevolucao} color="amber" />
                <AlertList title="Sem Vínculo Completo" items={alertas.ciclosSemVinculoCompleto} color="orange" />
                <AlertList title="Inconsistências" items={alertas.ativosComInconsistencia} color="red" />
              </div>
              {(alertas.ativosEmDevolucao?.length ?? 0) === 0 &&
                (alertas.ciclosSemVinculoCompleto?.length ?? 0) === 0 &&
                (alertas.ativosComInconsistencia?.length ?? 0) === 0 && (
                  <p className="text-sm text-slate-500 text-center py-4 bg-white rounded-lg border border-[#e5e7eb]">
                    ✓ Nenhum alerta operacional no momento.
                  </p>
                )}
            </div>
          )}

          {/* Recents */}
          {recentes && (
            <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
              {/* Ciclos recentes */}
              <div className="bg-white rounded-lg border border-[#e5e7eb] shadow-sm overflow-hidden">
                <div className="px-4 py-3 border-b border-[#e5e7eb] flex items-center gap-2">
                  <FolderKanban className="w-4 h-4 text-primary" />
                  <h3 className="text-sm font-semibold text-[#111827]">Ciclos Recentes</h3>
                </div>
                {(!Array.isArray(recentes.ciclosRecentes) || recentes.ciclosRecentes.length === 0) ? (
                  <p className="px-4 py-6 text-sm text-[#9ca3af] text-center">Nenhum ciclo recente.</p>
                ) : (
                  <ul className="divide-y divide-[#f3f4f6]">
                    {recentes.ciclosRecentes.slice(0, 8).map((c: any, i: number) => (
                      <li key={i} className="px-4 py-2 flex items-center justify-between hover:bg-[#f9fafb] transition-colors">
                        <div className="min-w-0">
                          <p className="text-sm font-medium text-[#111827] truncate">
                            {c.ciclo_codigo}
                            {c.ativo_descricao && <span className="text-slate-500 font-normal"> — {c.ativo_descricao}</span>}
                          </p>
                        </div>
                        <span className={`ml-3 text-xs px-2 py-0.5 rounded-full font-medium flex-shrink-0 ${c.situacao === 'ATIVO' ? 'bg-green-100 text-green-700' : 'bg-slate-100 text-slate-600'}`}>
                          {c.situacao}
                        </span>
                      </li>
                    ))}
                  </ul>
                )}
              </div>

              {/* Ativos recentes */}
              <div className="bg-white rounded-lg border border-[#e5e7eb] shadow-sm overflow-hidden">
                <div className="px-4 py-3 border-b border-[#e5e7eb] flex items-center gap-2">
                  <Package className="w-4 h-4 text-primary" />
                  <h3 className="text-sm font-semibold text-[#111827]">Ativos Recentes</h3>
                </div>
                {(!Array.isArray(recentes.ativosRecentes) || recentes.ativosRecentes.length === 0) ? (
                  <p className="px-4 py-6 text-sm text-[#9ca3af] text-center">Nenhum ativo recente.</p>
                ) : (
                  <ul className="divide-y divide-[#f3f4f6]">
                    {recentes.ativosRecentes.slice(0, 8).map((a: any, i: number) => (
                      <li key={i} className="px-4 py-2 flex items-center justify-between hover:bg-[#f9fafb] transition-colors">
                        <div className="min-w-0">
                          <p className="text-sm font-medium text-[#111827] truncate">{a.descricao}</p>
                          {a.numero_serie && <p className="text-xs text-slate-500 truncate">{a.numero_serie}</p>}
                        </div>
                        <span className={`ml-3 text-xs px-2 py-0.5 rounded-full font-medium flex-shrink-0 ${a.status === 'ATIVO' ? 'bg-green-100 text-green-700' : 'bg-slate-100 text-slate-600'}`}>
                          {a.status}
                        </span>
                      </li>
                    ))}
                  </ul>
                )}
              </div>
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
