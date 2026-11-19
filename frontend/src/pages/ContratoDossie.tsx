import React, { useEffect, useState } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import { ArrowLeft, RefreshCw, FileText, Users, MapPin, Activity, BookOpen, Calendar, AlertCircle } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import api from '../services/api';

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
  };
  summary: {
    totalCiclos: number; ciclosAtivos: number; emImplantacao: number;
    emDevolucao: number; devolvidos: number; clientes: number;
    localidades: number; diasParaVencimento: number | null;
  };
  baseInstalada: CicloRow[];
  clientes: ClienteRow[];
  localidades: LocalidadeRow[];
  aditivos: any[];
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
  localidade_id: number | null; localidade_nome: string | null;
  // fiscal
  nf_saida: string | null; nf_saida_serie: string | null;
  filial_saida_codigo: string | null; data_nf_saida: string | null;
  total_anexos: number;
}

interface ClienteRow { id: number; nome: string | null; ciclosCount: number; }
interface LocalidadeRow { id: number; nome: string | null; ciclosCount: number; }

interface EventoRow {
  id: number; event_id: string; event_type: string; aggregate_type: string;
  aggregate_id: number | null; actor_user_id: number | null; actor_type: string;
  source: string; occurred_at: string; status: string;
}

interface AuditoriaRow {
  id: number; actor_user_id: number | null; action: string; entity: string;
  record_id: number | null; result: string; created_at: string;
}

// ─── Formatters ───────────────────────────────────────────────────────────────
function fmtDate(iso: string | null | undefined) {
  if (!iso) return '—';
  return new Date(iso).toLocaleDateString('pt-BR');
}

function fmtDt(iso: string | null | undefined) {
  if (!iso) return '—';
  return new Date(iso).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
}

const STATUS_CONTRATO_COLOR: Record<string, string> = {
  ATIVO:    'bg-green-100 text-green-700',
  INATIVO:  'bg-gray-100 text-gray-600',
  VENCIDO:  'bg-red-100 text-red-700',
  SUSPENSO: 'bg-yellow-100 text-yellow-700',
};

const STATUS_CICLO_LABEL: Record<string, string> = {
  PENDENTE: 'Pendente', EM_IMPLANTACAO: 'Em Implantação', ATIVO: 'Ativo',
  EM_PROCESSO_DEVOLUCAO: 'Em Devolução', DEVOLVIDO: 'Devolvido',
  ENCERRADO: 'Encerrado', CANCELADO: 'Cancelado',
};

const STATUS_CICLO_COLOR: Record<string, string> = {
  PENDENTE: 'bg-yellow-100 text-yellow-800',
  EM_IMPLANTACAO: 'bg-blue-100 text-blue-800',
  ATIVO: 'bg-green-100 text-green-800',
  EM_PROCESSO_DEVOLUCAO: 'bg-orange-100 text-orange-800',
  DEVOLVIDO: 'bg-gray-100 text-gray-700',
  ENCERRADO: 'bg-gray-100 text-gray-600',
  CANCELADO: 'bg-red-100 text-red-700',
};

// ─── Component ────────────────────────────────────────────────────────────────
export const ContratoDossie: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const { activeBU } = useAuth();

  const canContratos     = useCanModule('contratos');
  const canBaseInstalada = useCanModule('base_instalada');
  const canAccess = canContratos && canBaseInstalada;

  const [data, setData]       = useState<ContratoDossieData | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError]     = useState<string | null>(null);
  const [tab, setTab]         = useState<'overview' | 'base' | 'relacionamentos' | 'eventos' | 'auditoria'>('overview');

  const buId = activeBU?.business_unit_id;

  async function load() {
    if (!buId || !canAccess || !id) return;
    setLoading(true); setError(null);
    try {
      const res = await api.get(`/v1/contratos/${id}/dossie`);
      setData(res.data.data);
    } catch (err: any) {
      setError(err?.response?.data?.error ?? 'Erro ao carregar dossiê do contrato.');
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => { load(); }, [id, buId, canAccess]);

  if (!canAccess) {
    return (
      <div className="p-8 text-center text-red-600 font-medium">
        Acesso negado. Permissões necessárias: <code>contratos.can_read</code> e <code>base_instalada.can_read</code>.
      </div>
    );
  }

  const s = data?.summary;
  const vencimentoAlert = s?.diasParaVencimento !== null && s?.diasParaVencimento !== undefined
    ? s.diasParaVencimento <= 0
      ? { type: 'danger', text: 'Contrato vencido' }
      : s.diasParaVencimento <= 30
        ? { type: 'warn', text: `Vence em ${s.diasParaVencimento} dia(s)` }
        : null
    : null;

  return (
    <div className="flex flex-col h-full bg-gray-50">
      {/* Header */}
      <div className="bg-white border-b border-gray-200 px-6 py-4">
        <div className="flex items-center gap-3">
          <button
            onClick={() => navigate(-1)}
            className="p-2 rounded-lg hover:bg-gray-100 text-gray-500 hover:text-gray-700 transition-colors"
          >
            <ArrowLeft size={18} />
          </button>
          <div className="flex-1 min-w-0">
            <div className="flex items-center gap-2">
              <BookOpen size={20} className="text-green-700 shrink-0" />
              <h1 className="text-lg font-semibold text-gray-900 truncate">
                {loading ? 'Carregando...' : data ? `Dossiê — ${data.contrato.numero_contrato}` : 'Dossiê do Contrato'}
              </h1>
              {data && (
                <span className={`text-xs px-2.5 py-1 rounded-full font-medium shrink-0 ${STATUS_CONTRATO_COLOR[data.contrato.status] ?? 'bg-gray-100 text-gray-600'}`}>
                  {data.contrato.status}
                </span>
              )}
            </div>
            {data && (
              <p className="text-xs text-gray-500 mt-0.5 ml-7">
                #{data.contrato.id} · {data.contrato.tipo} · {data.contrato.codigo_projeto} — {data.contrato.nome_projeto}
              </p>
            )}
          </div>
          {vencimentoAlert && (
            <div className={`flex items-center gap-1.5 text-xs px-3 py-1.5 rounded-full ${vencimentoAlert.type === 'danger' ? 'bg-red-100 text-red-700' : 'bg-yellow-100 text-yellow-700'}`}>
              <AlertCircle size={13} />
              {vencimentoAlert.text}
            </div>
          )}
          <button
            onClick={load}
            disabled={loading}
            className="p-2 rounded-lg hover:bg-gray-100 text-gray-500 hover:text-gray-700 transition-colors disabled:opacity-50"
          >
            <RefreshCw size={16} className={loading ? 'animate-spin' : ''} />
          </button>
        </div>
      </div>

      {error && (
        <div className="mx-6 mt-4 bg-red-50 border border-red-200 text-red-700 text-sm px-4 py-3 rounded-lg">
          {error}
        </div>
      )}

      {loading && !data && (
        <div className="p-8 text-center" data-skeleton>
          <div className="inline-block animate-spin rounded-full h-8 w-8 border-b-2 border-green-700" />
          <p className="mt-3 text-sm text-gray-500">Gerando dossiê...</p>
        </div>
      )}

      {data && (
        <div className="flex-1 overflow-auto">
          {/* Summary KPIs */}
          <div className="grid grid-cols-2 sm:grid-cols-4 lg:grid-cols-7 gap-3 px-6 py-4">
            <KpiCard label="Total"          value={s!.totalCiclos} />
            <KpiCard label="Ativos"         value={s!.ciclosAtivos}   color="green" />
            <KpiCard label="Em Implantação" value={s!.emImplantacao}  color="blue" />
            <KpiCard label="Em Devolução"   value={s!.emDevolucao}    color="orange" />
            <KpiCard label="Devolvidos"     value={s!.devolvidos}     />
            <KpiCard label="Clientes"       value={s!.clientes}       />
            <KpiCard label="Localidades"    value={s!.localidades}    />
          </div>

          {/* Contrato identity card */}
          <div className="mx-6 mb-4 bg-white rounded-xl border border-gray-200 shadow-sm">
            <div className="px-5 py-3 border-b border-gray-100 flex items-center gap-2">
              <FileText size={15} className="text-green-700" />
              <span className="text-sm font-semibold text-gray-700">Dados do Contrato</span>
            </div>
            <div className="px-5 py-4 grid grid-cols-2 sm:grid-cols-3 gap-4 text-sm">
              <Field label="Número"       value={data.contrato.numero_contrato} />
              <Field label="Tipo"         value={data.contrato.tipo} />
              <Field label="Status"       value={data.contrato.status} />
              <Field label="Projeto"      value={`${data.contrato.codigo_projeto} — ${data.contrato.nome_projeto}`} />
              <Field label="Início"       value={fmtDate(data.contrato.data_inicio)} />
              <Field label="Fim"          value={fmtDate(data.contrato.data_fim)} />
              {s!.diasParaVencimento !== null && (
                <Field label="Dias p/ Vencimento"
                  value={s!.diasParaVencimento! <= 0 ? 'Vencido' : `${s!.diasParaVencimento} dias`}
                />
              )}
              {data.contrato.descricao && <Field label="Descrição" value={data.contrato.descricao} />}
              <Field label="Cadastrado em" value={fmtDate(data.contrato.created_at)} />
            </div>
          </div>

          {/* Tabs */}
          <div className="mx-6 mb-1 flex gap-1 border-b border-gray-200">
            {([
              { key: 'overview',        label: `Base Instalada (${data.baseInstalada.length}${s!.totalCiclos > 50 ? '+' : ''})`, Icon: Activity },
              { key: 'relacionamentos', label: 'Vínculos',          Icon: Users },
              { key: 'eventos',         label: `Eventos (${data.eventos.length})`, Icon: Activity },
              { key: 'auditoria',       label: `Auditoria (${data.auditoria.length})`, Icon: BookOpen },
            ] as const).map(({ key, label, Icon }) => (
              <button
                key={key}
                onClick={() => setTab(key)}
                className={`flex items-center gap-1.5 px-4 py-2.5 text-sm font-medium border-b-2 transition-colors -mb-px ${
                  tab === key
                    ? 'border-green-600 text-green-700'
                    : 'border-transparent text-gray-500 hover:text-gray-700'
                }`}
              >
                <Icon size={14} />
                {label}
              </button>
            ))}
          </div>

          <div className="px-6 pb-6 pt-3">
            {/* ── Tab: Base Instalada ── */}
            {tab === 'overview' && (
              data.baseInstalada.length === 0 ? (
                <EmptyState label="Nenhum ativo vinculado a este contrato." />
              ) : (
                <div className="bg-white rounded-xl border border-gray-200 overflow-hidden shadow-sm">
                  <table className="min-w-full text-sm">
                    <thead className="bg-gray-50 text-xs text-gray-500 uppercase">
                      <tr>
                        <th className="text-left px-4 py-2.5">Ciclo</th>
                        <th className="text-left px-4 py-2.5">Ativo</th>
                        <th className="text-left px-4 py-2.5">Série / Patrimônio</th>
                        <th className="text-left px-4 py-2.5">Cliente</th>
                        <th className="text-left px-4 py-2.5">Localidade</th>
                        <th className="text-left px-4 py-2.5">Status</th>
                        <th className="text-left px-4 py-2.5">Início</th>
                        <th className="text-left px-4 py-2.5">Fim</th>
                        <th className="text-left px-4 py-2.5">NF / Docs</th>
                      </tr>
                    </thead>
                    <tbody>
                      {data.baseInstalada.map(c => (
                        <tr key={c.id} className="border-t border-gray-100 hover:bg-gray-50">
                          <td className="px-4 py-2.5 font-mono text-xs text-gray-600">{c.ciclo_codigo ?? `#${c.id}`}</td>
                          <td className="px-4 py-2.5 font-medium text-gray-800">{c.ativo_descricao ?? '—'}</td>
                          <td className="px-4 py-2.5 text-xs text-gray-500">
                            {c.numero_serie ?? '—'}{c.patrimonio ? ` / ${c.patrimonio}` : ''}
                          </td>
                          <td className="px-4 py-2.5 text-gray-600">{c.cliente_nome ?? '—'}</td>
                          <td className="px-4 py-2.5 text-gray-600">{c.localidade_nome ?? '—'}</td>
                          <td className="px-4 py-2.5">
                            <span className={`text-xs px-2 py-0.5 rounded-full ${STATUS_CICLO_COLOR[c.status] ?? 'bg-gray-100 text-gray-600'}`}>
                              {STATUS_CICLO_LABEL[c.status] ?? c.status}
                            </span>
                          </td>
                          <td className="px-4 py-2.5 text-gray-500 whitespace-nowrap">{fmtDate(c.data_inicio)}</td>
                          <td className="px-4 py-2.5 text-gray-500 whitespace-nowrap">{fmtDate(c.data_fim)}</td>
                          <td className="px-4 py-2.5 text-xs">
                            {c.nf_saida ? (
                              <span className="text-gray-700 font-mono">{c.nf_saida}{c.nf_saida_serie ? `/${c.nf_saida_serie}` : ''}</span>
                            ) : <span className="text-gray-400">—</span>}
                            {(c.total_anexos ?? 0) > 0 && (
                              <span className="ml-1.5 inline-flex items-center rounded-full bg-blue-50 border border-blue-200 px-1.5 py-0.5 text-[10px] font-semibold text-blue-700">
                                {c.total_anexos}
                              </span>
                            )}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                  {s!.totalCiclos > 50 && (
                    <p className="px-4 py-2 text-xs text-gray-400 border-t border-gray-100">
                      Exibindo 50 de {s!.totalCiclos} ciclos (ordenados por data de início, mais recentes primeiro).
                    </p>
                  )}
                </div>
              )
            )}

            {/* ── Tab: Vínculos ── */}
            {tab === 'relacionamentos' && (
              <div className="grid sm:grid-cols-2 gap-4">
                <RelCard
                  title="Clientes"
                  Icon={Users}
                  items={data.clientes.map(c => ({ label: c.nome ?? `#${c.id}`, count: c.ciclosCount }))}
                />
                <RelCard
                  title="Localidades"
                  Icon={MapPin}
                  items={data.localidades.map(l => ({ label: l.nome ?? `#${l.id}`, count: l.ciclosCount }))}
                />
                <div className="bg-white rounded-xl border border-gray-200 shadow-sm sm:col-span-2">
                  <div className="px-5 py-3 border-b border-gray-100 flex items-center gap-2">
                    <Calendar size={15} className="text-green-700" />
                    <span className="text-sm font-semibold text-gray-700">Aditivos</span>
                    <span className="ml-auto text-xs text-gray-400">{data.aditivos.length}</span>
                  </div>
                  <p className="px-5 py-4 text-sm text-gray-400 italic">
                    Gestão de aditivos contratuais será implementada em lote futuro.
                  </p>
                </div>
              </div>
            )}

            {/* ── Tab: Eventos ── */}
            {tab === 'eventos' && (
              data.eventos.length === 0 ? (
                <EmptyState label="Nenhum evento de domínio registrado para este contrato." />
              ) : (
                <div className="bg-white rounded-xl border border-gray-200 overflow-hidden shadow-sm">
                  <table className="min-w-full text-sm">
                    <thead className="bg-gray-50 text-xs text-gray-500 uppercase">
                      <tr>
                        <th className="text-left px-4 py-2.5">Tipo de Evento</th>
                        <th className="text-left px-4 py-2.5">Entidade</th>
                        <th className="text-left px-4 py-2.5">Ator</th>
                        <th className="text-left px-4 py-2.5">Fonte</th>
                        <th className="text-left px-4 py-2.5">Status</th>
                        <th className="text-left px-4 py-2.5">Ocorrido em</th>
                      </tr>
                    </thead>
                    <tbody>
                      {data.eventos.map(e => (
                        <tr key={e.id} className="border-t border-gray-100 hover:bg-gray-50">
                          <td className="px-4 py-2.5 font-mono text-xs text-green-800">{e.event_type}</td>
                          <td className="px-4 py-2.5 text-gray-600">{e.aggregate_type}</td>
                          <td className="px-4 py-2.5 text-gray-500">{e.actor_user_id ? `#${e.actor_user_id}` : e.actor_type}</td>
                          <td className="px-4 py-2.5 text-gray-500">{e.source}</td>
                          <td className="px-4 py-2.5">
                            <span className={`text-xs px-2 py-0.5 rounded-full ${e.status === 'PROCESSED' ? 'bg-green-100 text-green-700' : 'bg-yellow-100 text-yellow-700'}`}>
                              {e.status}
                            </span>
                          </td>
                          <td className="px-4 py-2.5 text-gray-500 whitespace-nowrap">{fmtDt(e.occurred_at)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )
            )}

            {/* ── Tab: Auditoria ── */}
            {tab === 'auditoria' && (
              data.auditoria.length === 0 ? (
                <EmptyState label="Nenhum registro de auditoria para este contrato." />
              ) : (
                <div className="bg-white rounded-xl border border-gray-200 overflow-hidden shadow-sm">
                  <table className="min-w-full text-sm">
                    <thead className="bg-gray-50 text-xs text-gray-500 uppercase">
                      <tr>
                        <th className="text-left px-4 py-2.5">Ação</th>
                        <th className="text-left px-4 py-2.5">Ator</th>
                        <th className="text-left px-4 py-2.5">Resultado</th>
                        <th className="text-left px-4 py-2.5">Data/Hora</th>
                      </tr>
                    </thead>
                    <tbody>
                      {data.auditoria.map(a => (
                        <tr key={a.id} className="border-t border-gray-100 hover:bg-gray-50">
                          <td className="px-4 py-2.5 font-medium text-gray-800">{a.action}</td>
                          <td className="px-4 py-2.5 text-gray-500">{a.actor_user_id ? `#${a.actor_user_id}` : '—'}</td>
                          <td className="px-4 py-2.5">
                            <span className={`text-xs px-2 py-0.5 rounded-full ${a.result === 'success' ? 'bg-green-100 text-green-700' : 'bg-red-100 text-red-700'}`}>
                              {a.result}
                            </span>
                          </td>
                          <td className="px-4 py-2.5 text-gray-500 whitespace-nowrap">{fmtDt(a.created_at)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )
            )}
          </div>
        </div>
      )}
    </div>
  );
};

// ─── Sub-components ───────────────────────────────────────────────────────────

function KpiCard({ label, value, color }: { label: string; value: number; color?: string }) {
  const colorClass = color === 'green'  ? 'text-green-700'
                   : color === 'blue'   ? 'text-blue-700'
                   : color === 'orange' ? 'text-orange-600'
                   : 'text-gray-900';
  return (
    <div className="bg-white rounded-xl border border-gray-200 px-4 py-3 shadow-sm">
      <p className="text-xs text-gray-500 mb-1 truncate">{label}</p>
      <p className={`text-lg font-semibold ${colorClass}`}>{value}</p>
    </div>
  );
}

function Field({ label, value }: { label: string; value: string | null | undefined }) {
  return (
    <div>
      <p className="text-xs text-gray-500">{label}</p>
      <p className="font-medium text-gray-800 mt-0.5">{value ?? '—'}</p>
    </div>
  );
}

function RelCard({ title, Icon, items }: { title: string; Icon: any; items: { label: string; count: number }[] }) {
  return (
    <div className="bg-white rounded-xl border border-gray-200 shadow-sm">
      <div className="px-5 py-3 border-b border-gray-100 flex items-center gap-2">
        <Icon size={15} className="text-green-700" />
        <span className="text-sm font-semibold text-gray-700">{title}</span>
        <span className="ml-auto text-xs text-gray-400">{items.length}</span>
      </div>
      {items.length === 0 ? (
        <p className="px-5 py-4 text-sm text-gray-400 italic">Nenhum</p>
      ) : (
        <ul className="divide-y divide-gray-50">
          {items.map((item, i) => (
            <li key={i} className="px-5 py-2.5 text-sm text-gray-700 flex justify-between">
              <span>{item.label}</span>
              <span className="text-xs text-gray-400">{item.count} ciclo(s)</span>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function EmptyState({ label }: { label: string }) {
  return (
    <div className="py-12 text-center text-sm text-gray-400 bg-white rounded-xl border border-gray-200 shadow-sm">
      {label}
    </div>
  );
}
