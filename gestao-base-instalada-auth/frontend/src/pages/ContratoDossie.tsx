import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { Activity, BookOpen, Calendar, FileText, History, Lock, MapPin, RefreshCw, Users } from 'lucide-react';
import { HistoryTimeline } from '../components/HistoryTimeline';
import { HISTORY_FIELD_LABELS, historyFormatter } from '../components/historyLabels';
import { useAuth } from '../context/AuthContext';
import { contratosService } from '../services/contratosService';
import {
  Badge,
  Button,
  DataTable,
  EmptyState,
  ErrorState,
  NotFoundState,
  PageHeader,
  StatusBadge,
  Tabs,
  TabsContent,
  TabsList,
  TabsTrigger,
} from '../components/ui';
import { SkeletonKpiGrid } from '../components/ui/SkeletonKpiGrid';
import { formatDate, formatDateTime, pluralize } from '../utils/format';
import { enumLabel, ORIGEM_LABELS, TIPO_CONTRATO_LABELS } from '../utils/enumLabels';

// ─── Permission helpers ───────────────────────────────────────────────────────
function useCanModule(mod: string) {
  const { permissions } = useAuth();
  return (Array.isArray(permissions) ? permissions : []).some(p => p.module_name === mod && p.can_read);
}

// ─── Types ────────────────────────────────────────────────────────────────────
interface ContratoDossieData {
  contrato: {
    id: number; numero_contrato: string; tipo: string; status: string;
    descricao: string | null; data_inicio: string | null; data_fim: string | null;
    projeto_id: number; codigo_projeto: string; nome_projeto: string;
    business_unit_id: number; created_at: string;
    /** Bloco B11 (ABI-13): o Contrato pai do Aditivo. */
    contrato_pai_id?: number | null; numero_contrato_pai?: string | null;
  };
  summary: {
    /** D-15: só ciclos com status ATIVO. */
    totalCiclos: number; ciclosAtivos: number; emImplantacao: number;
    emDevolucao: number; devolvidos: number; clientes: number;
    /** AJ-BI-01 (bloco B08): lojas (Clientes) distintas dos ciclos, no lugar das Localidades. */
    lojas: number; diasParaVencimento: number | null;
  };
  baseInstalada: CicloRow[];
  clientes: ClienteRow[];
  lojas: LojaRow[];
  /** Bloco B11 (ABI-13): os Aditivos do Contrato (os que têm este Contrato como pai). */
  aditivos: AditivoRow[];
  eventos: EventoRow[];
  auditoria: AuditoriaRow[];
}

interface CicloRow {
  id: number; ciclo_codigo: string | null; status: string; situacao: string;
  data_inicio: string | null; data_fim: string | null;
  ativo_id: number | null; ativo_descricao: string | null;
  numero_serie: string | null; patrimonio: string | null;
  cliente_id: number | null; cliente_nome: string | null;
  projeto_id: number | null; codigo_projeto: string | null; nome_projeto: string | null;
  cliente_codigo_terceiros: string | null; cliente_nome_fantasia: string | null;
  // fiscal
  nf_saida: string | null; nf_saida_serie: string | null;
  filial_saida_codigo: string | null; data_nf_saida: string | null;
  total_anexos: number;
}

interface ClienteRow { id: number; nome: string | null; ciclosCount: number; }
interface AditivoRow {
  id: number; numero_contrato: string; status: string; descricao: string | null; data_inicio: string | null; data_fim: string | null;
}
interface LojaRow { id: number; nome: string | null; ciclosCount: number; }

interface EventoRow {
  id: number; event_id: string; event_type: string; aggregate_type: string;
  aggregate_id: number | null; actor_user_id: number | null; actor_type: string;
  source: string; occurred_at: string; status: string;
}

interface AuditoriaRow {
  id: number; actor_user_id: number | null; action: string; entity: string;
  record_id: number | null; result: string; created_at: string;
}

type TabKey = 'overview' | 'relacionamentos' | 'eventos' | 'alteracoes' | 'auditoria';

// ─── Rótulos de exibição ──────────────────────────────────────────────────────
const ENTIDADE_LABELS = { ATIVO: 'Ativo', CICLO: 'Ciclo', CONTRATO: 'Contrato', PROJETO: 'Projeto', CLIENTE: 'Cliente', LOCALIDADE: 'Localidade' };
const AUTOR_LABELS = { USER: 'Usuário', SYSTEM: 'Sistema', INTEGRATION: 'Integração', WORKER: 'Processamento automático' };

function autorLabel(userId: number | null, actorType?: string | null): string {
  if (userId) return `Usuário #${userId}`;
  return actorType ? enumLabel(AUTOR_LABELS, actorType) : '—';
}

/** Alerta de vencimento: vencido (≤ 0 dia) ou próximo (≤ 30 dias). */
function vencimentoAlerta(dias: number | null | undefined): { tone: 'danger' | 'warning'; text: string } | null {
  if (dias === null || dias === undefined) return null;
  if (dias <= 0) return { tone: 'danger', text: 'Contrato vencido' };
  if (dias <= 30) return { tone: 'warning', text: `Vence em ${pluralize(dias, 'dia', 'dias')}` };
  return null;
}

// ─── Component ────────────────────────────────────────────────────────────────
export const ContratoDossie: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const { activeBU } = useAuth();

  const canContratos     = useCanModule('contratos');
  const canBaseInstalada = useCanModule('base_instalada');
  const canAtivos        = useCanModule('ativos');
  const canAccess = canContratos && canBaseInstalada;

  const [data, setData]         = useState<ContratoDossieData | null>(null);
  const [loading, setLoading]   = useState(false);
  const [error, setError]       = useState<string | null>(null);
  const [notFound, setNotFound] = useState(false);
  const [tab, setTab]           = useState<TabKey>('overview');
  const requestRef = useRef(0);

  const buId = activeBU?.business_unit_id;

  const load = useCallback(async () => {
    if (!buId || !canAccess || !id) return;
    const requestId = ++requestRef.current;
    setLoading(true); setError(null); setNotFound(false);
    try {
      const res = await contratosService.getDossie(id);
      if (requestId === requestRef.current) setData(res.data.data);
    } catch (err: any) {
      if (requestId !== requestRef.current) return;
      if (err?.response?.status === 404) setNotFound(true);
      setError(err?.response?.data?.error ?? 'Verifique a conexão e tente novamente.');
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [id, buId, canAccess]);

  useEffect(() => { load(); }, [load]);

  const back = { to: '/contratos', label: 'Voltar para Contratos' };

  if (!canAccess) {
    return (
      <div className="space-y-6">
        <PageHeader title="Dossiê do contrato" back={back} />
        <EmptyState
          icon={<Lock className="h-6 w-6" />}
          title="Acesso negado"
          description="Para ver o dossiê, seu perfil precisa de permissão de leitura em Contratos e em Base Instalada."
        />
      </div>
    );
  }

  if (notFound && !data) {
    return (
      <NotFoundState
        headingLevel="h1"
        title="Contrato não encontrado"
        description={error ?? 'O contrato não existe ou não pertence à unidade de negócio (BU) ativa.'}
        action={<Button asChild variant="secondary"><Link to={back.to}>{back.label}</Link></Button>}
      />
    );
  }

  const contrato = data?.contrato;
  const s = data?.summary;
  const alerta = vencimentoAlerta(s?.diasParaVencimento);
  const tipoLabel = contrato ? enumLabel(TIPO_CONTRATO_LABELS, contrato.tipo) : '';

  return (
    <div className="space-y-6">
      <PageHeader
        title={contrato ? `Dossiê — ${contrato.numero_contrato}` : 'Dossiê do contrato'}
        documentTitle={contrato ? `Dossiê do contrato ${contrato.numero_contrato}` : 'Dossiê do contrato'}
        back={back}
        meta={contrato && (
          <>
            <StatusBadge domain="contrato" status={contrato.status} size="md" />
            {alerta && <Badge tone={alerta.tone} size="md">{alerta.text}</Badge>}
          </>
        )}
        description={contrato && (
          <>#{contrato.id} · {tipoLabel} · {contrato.codigo_projeto} — {contrato.nome_projeto}</>
        )}
        actions={
          <Button
            variant="secondary"
            size="sm"
            onClick={load}
            loading={loading && !!data}
            loadingText="Atualizando..."
            disabled={loading}
            leftIcon={<RefreshCw className="h-4 w-4" aria-hidden="true" />}
          >
            Atualizar dossiê
          </Button>
        }
      />

      {error && (
        <ErrorState
          compact={!!data}
          title="Não foi possível carregar o dossiê do contrato."
          description={error}
          onRetry={load}
          retrying={loading}
          className={data ? 'rounded-xl border border-danger-border bg-danger-bg' : undefined}
        />
      )}

      {loading && !data && (
        <div data-skeleton role="status" aria-label="Carregando dossiê do contrato" className="space-y-4">
          <SkeletonKpiGrid cards={4} />
        </div>
      )}

      {data && contrato && s && (
        <>
          {/* Resumo — cores neutras; a definição de cada número fica junto dele */}
          <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4 lg:grid-cols-7">
            <KpiCard label="Total de ciclos" value={s.totalCiclos} hint="Todos os status" />
            <KpiCard label="Ciclos ativos" value={s.ciclosAtivos} hint="Só ciclos com status Ativo" />
            <KpiCard label="Em implantação" value={s.emImplantacao} />
            <KpiCard label="Em devolução" value={s.emDevolucao} />
            <KpiCard label="Devolvidos" value={s.devolvidos} />
            <KpiCard label="Clientes" value={s.clientes} />
            <KpiCard label="Lojas" value={s.lojas} />
          </dl>

          {/* Dados do contrato */}
          <section aria-labelledby="dossie-contrato-dados" className="rounded-xl border border-slate-200 bg-white">
            <div className="flex items-center gap-2 border-b border-slate-100 px-5 py-3">
              <FileText className="h-4 w-4 text-slate-500" aria-hidden="true" />
              <h2 id="dossie-contrato-dados" className="text-sm font-semibold text-slate-800">Dados do contrato</h2>
            </div>
            <dl className="grid grid-cols-2 gap-4 px-5 py-4 text-sm sm:grid-cols-3">
              <InfoItem label="Número" value={contrato.numero_contrato} mono />
              <InfoItem label="Tipo" value={tipoLabel} />
              {contrato.tipo === 'ADITIVO' && (
                <InfoItem
                  label="Contrato pai"
                  value={contrato.contrato_pai_id
                    ? <Link to={`/contratos/${contrato.contrato_pai_id}/dossie`} className="font-mono font-medium text-primary hover:underline">{contrato.numero_contrato_pai ?? `#${contrato.contrato_pai_id}`}</Link>
                    : <Badge tone="warning">Sem Contrato pai</Badge>}
                />
              )}
              <InfoItem label="Status" value={<StatusBadge domain="contrato" status={contrato.status} />} />
              <InfoItem label="Projeto" value={`${contrato.codigo_projeto} — ${contrato.nome_projeto}`} />
              <InfoItem label="Início" value={formatDate(contrato.data_inicio)} />
              <InfoItem label="Fim" value={formatDate(contrato.data_fim)} />
              {s.diasParaVencimento !== null && (
                <InfoItem
                  label="Dias para o vencimento"
                  value={s.diasParaVencimento <= 0 ? 'Vencido' : pluralize(s.diasParaVencimento, 'dia', 'dias')}
                />
              )}
              {contrato.descricao && <InfoItem label="Descrição" value={contrato.descricao} />}
              <InfoItem label="Cadastrado em" value={formatDate(contrato.created_at)} />
            </dl>
          </section>

          {/* Abas */}
          <Tabs value={tab} onValueChange={v => setTab(v as TabKey)}>
            <TabsList aria-label="Seções do dossiê do contrato">
              <TabsTrigger value="overview" icon={<Activity aria-hidden="true" />} count={s.totalCiclos}>Base instalada</TabsTrigger>
              <TabsTrigger value="relacionamentos" icon={<Users aria-hidden="true" />}>Vínculos</TabsTrigger>
              <TabsTrigger value="eventos" icon={<Activity aria-hidden="true" />} count={data.eventos.length}>Eventos</TabsTrigger>
              <TabsTrigger value="alteracoes" icon={<History aria-hidden="true" />}>Alterações</TabsTrigger>
              <TabsTrigger value="auditoria" icon={<BookOpen aria-hidden="true" />} count={data.auditoria.length}>Auditoria</TabsTrigger>
            </TabsList>

            <TabsContent value="alteracoes">
              <HistoryTimeline
                resource="contratos"
                recordId={contrato.id}
                fieldLabels={HISTORY_FIELD_LABELS.contratos}
                formatValue={historyFormatter('contratos')}
              />
            </TabsContent>

            <TabsContent value="overview" className="space-y-2">
              <DataTable
                caption="Ciclos da base instalada vinculados ao contrato"
                data={data.baseInstalada}
                getRowId={c => String(c.id)}
                emptyState={<EmptyState compact title="Nenhum ativo vinculado a este contrato." />}
                columns={[
                  {
                    id: 'ciclo', header: 'Ciclo',
                    cell: c => <span className="break-all font-mono text-xs text-slate-700">{c.ciclo_codigo ?? `#${c.id}`}</span>,
                  },
                  {
                    id: 'ativo', header: 'Ativo',
                    cell: c => c.ativo_id && canAtivos ? (
                      <Link to={`/ativos/${c.ativo_id}/dossie`} className="font-medium text-primary hover:underline">
                        {c.ativo_descricao ?? `Ativo #${c.ativo_id}`}
                      </Link>
                    ) : (
                      <span className="font-medium text-slate-800">{c.ativo_descricao ?? '—'}</span>
                    ),
                  },
                  {
                    id: 'serie', header: 'Nº de série / patrimônio',
                    cell: c => <span className="font-mono text-xs text-slate-700">{c.numero_serie ?? '—'}{c.patrimonio ? ` / ${c.patrimonio}` : ''}</span>,
                  },
                  { id: 'cliente', header: 'Cliente', cell: c => c.cliente_nome ?? '—' },
                  { id: 'loja', header: 'Loja', cell: c => [c.cliente_codigo_terceiros, c.cliente_nome_fantasia].filter(Boolean).join(' — ') || '—' },
                  { id: 'status', header: 'Status', cell: c => <StatusBadge domain="ciclo" status={c.status} /> },
                  { id: 'inicio', header: 'Início', cell: c => <span className="whitespace-nowrap">{formatDate(c.data_inicio)}</span> },
                  { id: 'fim', header: 'Fim', cell: c => <span className="whitespace-nowrap">{formatDate(c.data_fim)}</span> },
                  {
                    id: 'nf', header: 'NF / documentos',
                    cell: c => (
                      <span className="inline-flex flex-wrap items-center gap-1.5 text-xs">
                        {c.nf_saida
                          ? <span className="font-mono text-slate-700">{c.nf_saida}{c.nf_saida_serie ? `/${c.nf_saida_serie}` : ''}</span>
                          : <span className="text-slate-600">—</span>}
                        {(c.total_anexos ?? 0) > 0 && (
                          <Badge tone="neutral">{pluralize(c.total_anexos, 'anexo', 'anexos')}</Badge>
                        )}
                      </span>
                    ),
                  },
                ]}
              />
              {s.totalCiclos > data.baseInstalada.length && (
                <p className="text-xs text-slate-600">
                  Exibindo {data.baseInstalada.length} de {s.totalCiclos} ciclos (ordenados por data de início, mais recentes primeiro).
                </p>
              )}
            </TabsContent>

            <TabsContent value="relacionamentos">
              <div className="grid gap-4 sm:grid-cols-2">
                <RelCard
                  title="Clientes"
                  icon={<Users className="h-4 w-4" />}
                  items={data.clientes.map(c => ({ label: c.nome ?? `#${c.id}`, count: c.ciclosCount }))}
                />
                <RelCard
                  title="Lojas"
                  icon={<MapPin className="h-4 w-4" />}
                  items={(data.lojas ?? []).map(l => ({ label: l.nome ?? `#${l.id}`, count: l.ciclosCount }))}
                />
                <section aria-label="Aditivos" className="rounded-xl border border-slate-200 bg-white sm:col-span-2">
                  <div className="flex items-center gap-2 border-b border-slate-100 px-5 py-3">
                    <Calendar className="h-4 w-4 text-slate-500" aria-hidden="true" />
                    <h3 className="text-sm font-semibold text-slate-800">Aditivos</h3>
                    <span className="ml-auto text-xs text-slate-600">{data.aditivos.length}</span>
                  </div>
                  {data.aditivos.length === 0 ? (
                    <p className="px-5 py-4 text-sm text-slate-600">
                      {contrato.tipo === 'ADITIVO' ? 'O Aditivo não tem Aditivos próprios.' : 'Nenhum Aditivo tem este Contrato como pai.'}
                    </p>
                  ) : (
                    <ul className="divide-y divide-slate-100">
                      {data.aditivos.map(a => (
                        <li key={a.id} className="flex flex-wrap items-center gap-x-3 gap-y-1 px-5 py-2.5 text-sm">
                          <Link to={`/contratos/${a.id}/dossie`} className="font-mono font-medium text-primary hover:underline">{a.numero_contrato}</Link>
                          <StatusBadge domain="contrato" status={a.status} />
                          <span className="text-xs text-slate-600">{formatDate(a.data_inicio)} → {a.data_fim ? formatDate(a.data_fim) : 'Em aberto'}</span>
                          {a.descricao && <span className="w-full truncate text-xs text-slate-600" title={a.descricao}>{a.descricao}</span>}
                        </li>
                      ))}
                    </ul>
                  )}
                </section>
              </div>
            </TabsContent>

            <TabsContent value="eventos">
              <DataTable
                caption="Eventos de domínio do contrato"
                data={data.eventos}
                getRowId={e => String(e.id)}
                emptyState={<EmptyState compact title="Nenhum evento de domínio registrado para este contrato." />}
                columns={[
                  { id: 'tipo', header: 'Tipo de evento', cell: e => <span className="font-mono text-xs text-slate-800">{e.event_type}</span> },
                  { id: 'entidade', header: 'Entidade', cell: e => enumLabel(ENTIDADE_LABELS, e.aggregate_type) },
                  { id: 'autor', header: 'Responsável', cell: e => autorLabel(e.actor_user_id, e.actor_type) },
                  { id: 'origem', header: 'Origem', cell: e => enumLabel(ORIGEM_LABELS, e.source) },
                  { id: 'status', header: 'Status', cell: e => <StatusBadge domain="eventoDominio" status={e.status} /> },
                  { id: 'data', header: 'Ocorrido em', cell: e => <span className="whitespace-nowrap">{formatDateTime(e.occurred_at)}</span> },
                ]}
              />
            </TabsContent>

            <TabsContent value="auditoria">
              <DataTable
                caption="Registros de auditoria do contrato"
                data={data.auditoria}
                getRowId={a => String(a.id)}
                emptyState={<EmptyState compact title="Nenhum registro de auditoria para este contrato." />}
                columns={[
                  { id: 'acao', header: 'Ação', cell: a => <span className="font-mono text-xs text-slate-800">{a.action}</span> },
                  { id: 'autor', header: 'Responsável', cell: a => autorLabel(a.actor_user_id) },
                  { id: 'resultado', header: 'Resultado', cell: a => <StatusBadge domain="auditoria" status={a.result} /> },
                  { id: 'data', header: 'Data e hora', cell: a => <span className="whitespace-nowrap">{formatDateTime(a.created_at)}</span> },
                ]}
              />
            </TabsContent>
          </Tabs>
        </>
      )}
    </div>
  );
};

// ─── Sub-components ───────────────────────────────────────────────────────────

function KpiCard({ label, value, hint }: { label: string; value: number; hint?: string }) {
  return (
    <div data-kpi className="min-w-0 rounded-xl border border-slate-200 bg-white px-4 py-3">
      <dt className="text-xs font-medium text-slate-600">{label}</dt>
      <dd className="mt-1 text-lg font-semibold tabular-nums text-slate-900">{value}</dd>
      {hint && <dd className="mt-0.5 text-xs text-slate-600">{hint}</dd>}
    </div>
  );
}

function InfoItem({ label, value, mono }: { label: string; value: React.ReactNode; mono?: boolean }) {
  const empty = value === null || value === undefined || value === '';
  return (
    <div className="min-w-0">
      <dt className="text-xs text-slate-600">{label}</dt>
      <dd className={`mt-0.5 break-words font-medium text-slate-800 ${mono ? 'font-mono text-sm' : ''}`}>{empty ? '—' : value}</dd>
    </div>
  );
}

function RelCard({ title, icon, items }: { title: string; icon: React.ReactNode; items: { label: string; count: number }[] }) {
  return (
    <section aria-label={title} className="rounded-xl border border-slate-200 bg-white">
      <div className="flex items-center gap-2 border-b border-slate-100 px-5 py-3">
        <span className="text-slate-500" aria-hidden="true">{icon}</span>
        <h3 className="text-sm font-semibold text-slate-800">{title}</h3>
        <span className="ml-auto text-xs text-slate-600">{items.length}</span>
      </div>
      {items.length === 0 ? (
        <p className="px-5 py-4 text-sm text-slate-600">Nenhum vínculo.</p>
      ) : (
        <ul className="divide-y divide-slate-100">
          {items.map((item, i) => (
            <li key={i} className="flex justify-between gap-3 px-5 py-2.5 text-sm text-slate-700">
              <span className="min-w-0 break-words">{item.label}</span>
              <span className="shrink-0 text-xs text-slate-600">{pluralize(item.count, 'ciclo', 'ciclos')}</span>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
