import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { Activity, BookOpen, FileText, FolderOpen, History, Lock, MapPin, Monitor, RefreshCw, Users } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { ativosService } from '../services/ativosService';
import { HistoryTimeline } from '../components/HistoryTimeline';
import { HISTORY_FIELD_LABELS, historyFormatter } from '../components/historyLabels';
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
import { lojaTexto } from '../utils/clientes';
import { enumLabel, motivoMonitoramentoLabel, ORIGEM_LABELS, simNaoLabel } from '../utils/enumLabels';

// ─── Permission helpers ───────────────────────────────────────────────────────
function useCanModule(mod: string) {
  const { permissions } = useAuth();
  return (Array.isArray(permissions) ? permissions : []).some(p => p.module_name === mod && p.can_read);
}

// ─── Types ────────────────────────────────────────────────────────────────────
interface AtivoDossieData {
  ativo: {
    id: number; descricao: string; numero_serie: string | null; patrimonio: string | null;
    status: string; codigo_terceiros: string | null; created_at: string;
    fabricante_nome: string | null; fabricante_codigo_terceiros: string | null;
    tecnologia_nome: string | null; tecnologia_codigo_terceiros: string | null;
    modelo_nome: string | null; modelo_part_number: string | null; modelo_codigo_terceiros: string | null;
    tipo_ativo_nome: string | null; tipo_ativo_codigo_terceiros: string | null;
  };
  summary: {
    totalCiclos: number; ciclosAtivos?: number; hasCicloAtual: boolean; clienteAtual: string | null;
    projetoAtual: string | null; contratoAtual: string | null;
    /** AJ-BI-01 (bloco B08): a loja (Cliente) do ciclo atual, no lugar da Localidade. */
    lojaAtual: string | null;
    ultimaMovimentacao: string | null;
    /** Status do ciclo atual (nome histórico do campo na API). */
    statusOperacionalAtual: string | null;
  };
  cicloAtual: CicloRow | null;
  historicoCiclos: CicloRow[];
  relacionamentos: { clientes: any[]; projetos: any[]; contratos: any[]; lojas: LojaRef[] };
  eventos: EventoRow[];
  auditoria: AuditoriaRow[];
}

interface CicloRow {
  id: number; ciclo_codigo: string | null; status: string; situacao: string;
  data_inicio: string | null; data_fim: string | null;
  monitoramento: string | number | boolean | null;
  motivo_monitoramento?: string | null; status_operacional?: string | null;
  valor_amortizacao: number | null; saldo_residual: number | null;
  parcela_total: number | null; parcela_atual: number | null;
  cliente_id: number | null; cliente_nome: string | null;
  projeto_id: number | null; codigo_projeto: string | null; nome_projeto: string | null;
  contrato_id: number | null; numero_contrato: string | null;
  cliente_codigo_terceiros: string | null; cliente_nome_fantasia: string | null;
  cliente_cidade: string | null; cliente_uf: string | null;
  ciclo_created_at: string;
  // fiscal
  nf_saida: string | null; nf_saida_serie: string | null;
  filial_saida_codigo: string | null; filial_saida_nome: string | null;
  data_nf_saida: string | null; chave_acesso_nf_saida: string | null;
  observacao_fiscal: string | null; total_anexos: number;
}

interface EventoRow {
  id: number; event_id: string; event_type: string; aggregate_type: string;
  aggregate_id: number | null; actor_user_id: number | null; actor_type: string;
  source: string; occurred_at: string; status: string;
}

interface AuditoriaRow {
  id: number; actor_user_id: number | null; action: string; entity: string;
  record_id: number | null; result: string; created_at: string;
}

type TabKey = 'overview' | 'ciclos' | 'relacionamentos' | 'eventos' | 'alteracoes' | 'auditoria';

// ─── Rótulos de exibição ──────────────────────────────────────────────────────
const ENTIDADE_LABELS = { ATIVO: 'Ativo', CICLO: 'Ciclo', CONTRATO: 'Contrato', PROJETO: 'Projeto', CLIENTE: 'Cliente', LOCALIDADE: 'Localidade' };
const AUTOR_LABELS = { USER: 'Usuário', SYSTEM: 'Sistema', INTEGRATION: 'Integração', WORKER: 'Processamento automático' };

/** Monitoramento chega como 'SIM'/'NAO' ou booleano (0/1). */
function monitoramentoLabel(v: CicloRow['monitoramento']): string | null {
  if (v === null || v === undefined || v === '') return null;
  if (v === true || v === 1 || v === '1') return 'Sim';
  if (v === false || v === 0 || v === '0') return 'Não';
  return simNaoLabel(String(v));
}

/** Motivo: código do enum (D-14) ou texto livre legado (exibido como veio). */
function motivoLabel(v: string | null | undefined): string | null {
  if (!v) return null;
  return /^[A-Z_]+$/.test(v) ? motivoMonitoramentoLabel(v) : v;
}

function autorLabel(userId: number | null, actorType?: string | null): string {
  if (userId) return `Usuário #${userId}`;
  return actorType ? enumLabel(AUTOR_LABELS, actorType) : '—';
}

/** Loja do dossiê (AJ-BI-01): Código de Terceiros, Nome Fantasia, cidade e UF. */
interface LojaRef { id: number; codigo_terceiros: string | null; nome_fantasia: string | null; cidade: string | null; uf: string | null }

// ─── Component ────────────────────────────────────────────────────────────────
export const AtivoDossie: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const { activeBU } = useAuth();

  const canAtivos        = useCanModule('ativos');
  const canBaseInstalada = useCanModule('base_instalada');
  const canAccess = canAtivos && canBaseInstalada;

  const [data, setData]         = useState<AtivoDossieData | null>(null);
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
      const res = await ativosService.getDossie(id);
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

  const back = { to: '/ativos', label: 'Voltar para Ativos' };

  if (!canAccess) {
    return (
      <div className="space-y-6">
        <PageHeader title="Dossiê do ativo" back={back} />
        <EmptyState
          icon={<Lock className="h-6 w-6" />}
          title="Acesso negado"
          description="Para ver o dossiê, seu perfil precisa de permissão de leitura em Ativos e em Base Instalada."
        />
      </div>
    );
  }

  if (notFound && !data) {
    return (
      <NotFoundState
        headingLevel="h1"
        title="Ativo não encontrado"
        description={error ?? 'O ativo não existe ou não pertence à unidade de negócio (BU) ativa.'}
        action={<Button asChild variant="secondary"><Link to={back.to}>{back.label}</Link></Button>}
      />
    );
  }

  const ativo = data?.ativo;
  const summary = data?.summary;

  return (
    <div className="space-y-6">
      <PageHeader
        title={ativo ? `Dossiê — ${ativo.descricao}` : 'Dossiê do ativo'}
        documentTitle={ativo ? `Dossiê do ativo ${ativo.descricao}` : 'Dossiê do ativo'}
        back={back}
        meta={ativo && <StatusBadge domain="ativo" status={ativo.status} size="md" />}
        description={ativo && (
          <>#{ativo.id} · Nº de série: {ativo.numero_serie ?? '—'} · Patrimônio: {ativo.patrimonio ?? '—'}</>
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
          title="Não foi possível carregar o dossiê do ativo."
          description={error}
          onRetry={load}
          retrying={loading}
          className={data ? 'rounded-xl border border-danger-border bg-danger-bg' : undefined}
        />
      )}

      {loading && !data && (
        <div data-skeleton role="status" aria-label="Carregando dossiê do ativo" className="space-y-4">
          <SkeletonKpiGrid cards={4} />
        </div>
      )}

      {data && ativo && summary && (
        <>
          {/* Resumo */}
          <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
            <KpiCard label="Total de ciclos" value={summary.totalCiclos} />
            <KpiCard
              label="Status do ciclo atual"
              value={summary.statusOperacionalAtual
                ? <StatusBadge domain="ciclo" status={summary.statusOperacionalAtual} size="md" />
                : '—'}
              hint="Ciclo ainda não encerrado"
            />
            <KpiCard label="Cliente atual" value={summary.clienteAtual ?? '—'} small />
            <KpiCard label="Loja atual" value={summary.lojaAtual ?? '—'} small />
          </dl>

          {/* Dados cadastrais */}
          <section aria-labelledby="dossie-ativo-cadastro" className="rounded-xl border border-slate-200 bg-white">
            <SectionTitle id="dossie-ativo-cadastro" icon={<Monitor className="h-4 w-4" />}>Dados cadastrais</SectionTitle>
            <div className="space-y-4 px-5 py-4 text-sm">
              <dl className="grid grid-cols-2 gap-4 sm:grid-cols-3">
                <InfoItem label="Descrição" value={ativo.descricao} />
                <InfoItem label="Status" value={<StatusBadge domain="ativo" status={ativo.status} />} />
                <InfoItem label="Nº de série" value={ativo.numero_serie} mono />
                <InfoItem label="Patrimônio" value={ativo.patrimonio} mono />
                <InfoItem label="Código de terceiros (ativo)" value={ativo.codigo_terceiros} mono />
                <InfoItem label="Cadastrado em" value={formatDate(ativo.created_at)} />
                <InfoItem label="Última movimentação" value={formatDateTime(summary.ultimaMovimentacao)} />
              </dl>

              <div className="border-t border-slate-100 pt-4">
                <h3 className="mb-3 text-sm font-semibold text-slate-700">Produto e modelo</h3>
                <dl className="grid grid-cols-2 gap-4 sm:grid-cols-3">
                  <InfoItem label="Modelo" value={ativo.modelo_nome} code={ativo.modelo_codigo_terceiros} />
                  {ativo.modelo_part_number && <InfoItem label="Part number" value={ativo.modelo_part_number} mono />}
                  <InfoItem label="Fabricante" value={ativo.fabricante_nome} code={ativo.fabricante_codigo_terceiros} />
                  <InfoItem label="Tipo de ativo" value={ativo.tipo_ativo_nome} code={ativo.tipo_ativo_codigo_terceiros} />
                  {(ativo.tecnologia_nome || ativo.tecnologia_codigo_terceiros) && (
                    <InfoItem label="Tecnologia" value={ativo.tecnologia_nome} code={ativo.tecnologia_codigo_terceiros} />
                  )}
                </dl>
              </div>
            </div>
          </section>

          {/* Abas */}
          <Tabs value={tab} onValueChange={v => setTab(v as TabKey)}>
            <TabsList aria-label="Seções do dossiê do ativo">
              <TabsTrigger value="overview" icon={<Activity aria-hidden="true" />}>Ciclo atual</TabsTrigger>
              <TabsTrigger value="ciclos" icon={<History aria-hidden="true" />} count={data.historicoCiclos.length}>Histórico</TabsTrigger>
              <TabsTrigger value="relacionamentos" icon={<Users aria-hidden="true" />}>Vínculos</TabsTrigger>
              <TabsTrigger value="eventos" icon={<Activity aria-hidden="true" />} count={data.eventos.length}>Eventos</TabsTrigger>
              <TabsTrigger value="alteracoes" icon={<History aria-hidden="true" />}>Alterações</TabsTrigger>
              <TabsTrigger value="auditoria" icon={<BookOpen aria-hidden="true" />} count={data.auditoria.length}>Auditoria</TabsTrigger>
            </TabsList>

            <TabsContent value="alteracoes">
              <HistoryTimeline
                resource="ativos"
                recordId={ativo.id}
                fieldLabels={HISTORY_FIELD_LABELS.ativos}
                formatValue={historyFormatter('ativos')}
              />
            </TabsContent>

            <TabsContent value="overview">
              {data.cicloAtual ? (
                <CicloCard ciclo={data.cicloAtual} />
              ) : (
                <SectionEmpty title="Nenhum ciclo em andamento no momento." />
              )}
            </TabsContent>

            <TabsContent value="ciclos">
              {data.historicoCiclos.length === 0 ? (
                <SectionEmpty title="Nenhum ciclo registrado para este ativo." />
              ) : (
                <div className="space-y-3">
                  {data.historicoCiclos.map(c => (
                    <CicloCard key={c.id} ciclo={c} isCurrent={c.situacao === 'ATIVO'} />
                  ))}
                </div>
              )}
            </TabsContent>

            <TabsContent value="relacionamentos">
              <div className="grid gap-4 sm:grid-cols-2">
                <RelCard title="Clientes" icon={<Users className="h-4 w-4" />} items={data.relacionamentos.clientes.map(c => c.nome ?? `#${c.id}`)} />
                <RelCard title="Projetos" icon={<FolderOpen className="h-4 w-4" />} items={data.relacionamentos.projetos.map(p => `${p.codigo ?? ''} — ${p.nome ?? `#${p.id}`}`.trim())} />
                <RelCard title="Contratos" icon={<FileText className="h-4 w-4" />} items={data.relacionamentos.contratos.map(c => c.numero ?? `#${c.id}`)} />
                <RelCard title="Lojas" icon={<MapPin className="h-4 w-4" />} items={(data.relacionamentos.lojas ?? []).map(l => lojaTexto(l, true) ?? `#${l.id}`)} />
              </div>
            </TabsContent>

            <TabsContent value="eventos">
              <DataTable
                caption="Eventos de domínio do ativo"
                data={data.eventos}
                getRowId={e => String(e.id)}
                emptyState={<EmptyState compact title="Nenhum evento de domínio registrado para este ativo." />}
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
                caption="Registros de auditoria do ativo"
                data={data.auditoria}
                getRowId={a => String(a.id)}
                emptyState={<EmptyState compact title="Nenhum registro de auditoria para este ativo." />}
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

function SectionTitle({ id, icon, children }: { id: string; icon: React.ReactNode; children: React.ReactNode }) {
  return (
    <div className="flex items-center gap-2 border-b border-slate-100 px-5 py-3">
      <span className="text-slate-500" aria-hidden="true">{icon}</span>
      <h2 id={id} className="text-sm font-semibold text-slate-800">{children}</h2>
    </div>
  );
}

function KpiCard({ label, value, hint, small }: { label: string; value: React.ReactNode; hint?: string; small?: boolean }) {
  const text = typeof value === 'string' || typeof value === 'number' ? String(value) : undefined;
  return (
    <div data-kpi className="min-w-0 rounded-xl border border-slate-200 bg-white px-4 py-3">
      <dt className="text-xs font-medium text-slate-600">{label}</dt>
      <dd className={`mt-1 truncate font-semibold text-slate-900 ${small ? 'text-sm' : 'text-lg'}`} title={text}>{value}</dd>
      {hint && <dd className="mt-0.5 text-xs text-slate-600">{hint}</dd>}
    </div>
  );
}

function InfoItem({ label, value, mono, code }: {
  label: string;
  value: React.ReactNode;
  mono?: boolean;
  /** Código de terceiros exibido abaixo do valor. */
  code?: string | null;
}) {
  const empty = value === null || value === undefined || value === '';
  return (
    <div className="min-w-0">
      <dt className="text-xs text-slate-600">{label}</dt>
      <dd className={`mt-0.5 break-words font-medium text-slate-800 ${mono ? 'font-mono text-sm' : ''}`}>
        {empty ? '—' : value}
      </dd>
      {code && (
        <dd className="mt-1">
          <span className="inline-block rounded bg-slate-100 px-1.5 py-0.5 font-mono text-xs text-slate-700">
            <span className="sr-only">Código de terceiros: </span>{code}
          </span>
        </dd>
      )}
    </div>
  );
}

function CicloCard({ ciclo, isCurrent }: { ciclo: CicloRow; isCurrent?: boolean }) {
  const monitoramento = monitoramentoLabel(ciclo.monitoramento);
  const motivo = motivoLabel(ciclo.motivo_monitoramento);
  const temFiscal = !!(ciclo.nf_saida || ciclo.filial_saida_codigo || ciclo.data_nf_saida || ciclo.chave_acesso_nf_saida || (ciclo.total_anexos ?? 0) > 0);
  return (
    <article className={`overflow-hidden rounded-xl border bg-white ${isCurrent ? 'border-slate-300' : 'border-slate-200'}`}>
      <header className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-100 bg-slate-50 px-5 py-2.5">
        <div className="flex min-w-0 items-center gap-2">
          <h3 className="break-all font-mono text-sm font-semibold text-slate-800">{ciclo.ciclo_codigo ?? `Ciclo #${ciclo.id}`}</h3>
          {isCurrent && <Badge tone="neutral">Ciclo atual</Badge>}
        </div>
        <StatusBadge domain="ciclo" status={ciclo.status} size="md" />
      </header>
      <dl className="grid grid-cols-2 gap-3 px-5 py-4 text-sm sm:grid-cols-3">
        <InfoItem label="Cliente" value={ciclo.cliente_nome} />
        <InfoItem label="Projeto" value={ciclo.nome_projeto ? `${ciclo.codigo_projeto ?? ''} — ${ciclo.nome_projeto}` : null} />
        <InfoItem label="Contrato" value={ciclo.numero_contrato} />
        <InfoItem label="Loja" value={lojaTexto({ codigo_terceiros: ciclo.cliente_codigo_terceiros, nome_fantasia: ciclo.cliente_nome_fantasia, cidade: ciclo.cliente_cidade, uf: ciclo.cliente_uf }, true)} />
        <InfoItem label="Início" value={formatDate(ciclo.data_inicio)} />
        <InfoItem label="Fim" value={formatDate(ciclo.data_fim)} />
        {ciclo.status_operacional && (
          <InfoItem label="Status operacional" value={<StatusBadge domain="statusOperacional" status={ciclo.status_operacional} />} />
        )}
        {monitoramento && <InfoItem label="Monitoramento" value={monitoramento} />}
        {motivo && <InfoItem label="Motivo do monitoramento" value={motivo} />}
        {ciclo.parcela_total !== null && ciclo.parcela_total !== undefined && (
          <InfoItem label="Parcelas" value={`${ciclo.parcela_atual ?? '?'} de ${ciclo.parcela_total}`} />
        )}
      </dl>
      {temFiscal && (
        <div className="border-t border-slate-100 px-5 pb-4 pt-3">
          <h4 className="mb-2 text-sm font-semibold text-slate-700">Dados fiscais</h4>
          <dl className="grid grid-cols-2 gap-3 text-sm sm:grid-cols-3">
            {ciclo.nf_saida && <InfoItem label="NF de saída" value={ciclo.nf_saida_serie ? `${ciclo.nf_saida} / ${ciclo.nf_saida_serie}` : ciclo.nf_saida} />}
            {ciclo.filial_saida_codigo && (
              <InfoItem label="Filial de saída" value={ciclo.filial_saida_nome ? `${ciclo.filial_saida_codigo} — ${ciclo.filial_saida_nome}` : ciclo.filial_saida_codigo} />
            )}
            {ciclo.data_nf_saida && <InfoItem label="Data da NF" value={formatDate(ciclo.data_nf_saida)} />}
            {ciclo.chave_acesso_nf_saida && (
              <div className="col-span-2 sm:col-span-3">
                <InfoItem label="Chave de acesso da NF-e" value={<span className="break-all text-xs text-slate-700">{ciclo.chave_acesso_nf_saida}</span>} mono />
              </div>
            )}
            {ciclo.observacao_fiscal && (
              <div className="col-span-2 sm:col-span-3">
                <InfoItem label="Observação fiscal" value={ciclo.observacao_fiscal} />
              </div>
            )}
            {(ciclo.total_anexos ?? 0) > 0 && (
              <InfoItem label="Documentos" value={<Badge tone="neutral">{pluralize(ciclo.total_anexos, 'anexo', 'anexos')}</Badge>} />
            )}
          </dl>
        </div>
      )}
    </article>
  );
}

function RelCard({ title, icon, items }: { title: string; icon: React.ReactNode; items: string[] }) {
  return (
    <section className="rounded-xl border border-slate-200 bg-white" aria-label={title}>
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
            <li key={i} className="break-words px-5 py-2.5 text-sm text-slate-700">{item}</li>
          ))}
        </ul>
      )}
    </section>
  );
}

function SectionEmpty({ title }: { title: string }) {
  return <EmptyState compact title={title} className="rounded-xl border border-slate-200 bg-white" />;
}
