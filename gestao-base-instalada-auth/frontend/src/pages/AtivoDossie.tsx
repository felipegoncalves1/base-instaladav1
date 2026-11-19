import React, { useEffect, useState } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import { ArrowLeft, RefreshCw, Monitor, History, Users, FolderOpen, FileText, MapPin, Activity, BookOpen } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import api from '../services/api';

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
    totalCiclos: number; hasCicloAtual: boolean; clienteAtual: string | null;
    projetoAtual: string | null; contratoAtual: string | null; localidadeAtual: string | null;
    ultimaMovimentacao: string | null; statusOperacionalAtual: string | null;
  };
  cicloAtual: CicloRow | null;
  historicoCiclos: CicloRow[];
  relacionamentos: { clientes: any[]; projetos: any[]; contratos: any[]; localidades: any[] };
  eventos: EventoRow[];
  auditoria: AuditoriaRow[];
}

interface CicloRow {
  id: number; ciclo_codigo: string | null; status: string; situacao: string;
  data_inicio: string | null; data_fim: string | null; monitoramento: string | null;
  valor_amortizacao: number | null; saldo_residual: number | null;
  parcela_total: number | null; parcela_atual: number | null;
  cliente_id: number | null; cliente_nome: string | null;
  projeto_id: number | null; codigo_projeto: string | null; nome_projeto: string | null;
  contrato_id: number | null; numero_contrato: string | null;
  localidade_id: number | null; localidade_nome: string | null;
  localidade_cidade: string | null; localidade_estado: string | null;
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

// ─── Formatters ───────────────────────────────────────────────────────────────
function fmtDate(iso: string | null | undefined) {
  if (!iso) return '—';
  return new Date(iso).toLocaleDateString('pt-BR');
}

function fmtDt(iso: string | null | undefined) {
  if (!iso) return '—';
  return new Date(iso).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
}

const STATUS_LABEL: Record<string, string> = {
  ATIVO: 'Ativo', INATIVO: 'Inativo', ESTOQUE: 'Estoque', MANUTENCAO: 'Manutenção',
  DESCARTADO: 'Descartado',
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
export const AtivoDossie: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const { activeBU } = useAuth();

  const canAtivos        = useCanModule('ativos');
  const canBaseInstalada = useCanModule('base_instalada');
  const canAccess = canAtivos && canBaseInstalada;

  const [data, setData]       = useState<AtivoDossieData | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError]     = useState<string | null>(null);
  const [tab, setTab]         = useState<'overview' | 'ciclos' | 'relacionamentos' | 'eventos' | 'auditoria'>('overview');

  const buId = activeBU?.business_unit_id;

  async function load() {
    if (!buId || !canAccess || !id) return;
    setLoading(true); setError(null);
    try {
      const res = await api.get(`/v1/ativos/${id}/dossie`);
      setData(res.data.data);
    } catch (err: any) {
      setError(err?.response?.data?.error ?? 'Erro ao carregar dossiê do ativo.');
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => { load(); }, [id, buId, canAccess]);

  if (!canAccess) {
    return (
      <div className="p-8 text-center text-red-600 font-medium">
        Acesso negado. Permissões necessárias: <code>ativos.can_read</code> e <code>base_instalada.can_read</code>.
      </div>
    );
  }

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
                {loading ? 'Carregando...' : data ? `Dossiê — ${data.ativo.descricao}` : 'Dossiê do Ativo'}
              </h1>
            </div>
            {data && (
              <p className="text-xs text-gray-500 mt-0.5 ml-7">
                #{data.ativo.id} · S/N: {data.ativo.numero_serie ?? '—'} · Patrimônio: {data.ativo.patrimonio ?? '—'}
              </p>
            )}
          </div>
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
          <div className="grid grid-cols-2 sm:grid-cols-4 gap-4 px-6 py-4">
            <KpiCard label="Total de Ciclos" value={data.summary.totalCiclos} />
            <KpiCard label="Status Atual" value={STATUS_CICLO_LABEL[data.summary.statusOperacionalAtual ?? ''] ?? '—'} />
            <KpiCard label="Cliente Atual" value={data.summary.clienteAtual ?? '—'} small />
            <KpiCard label="Localidade Atual" value={data.summary.localidadeAtual ?? '—'} small />
          </div>

          {/* Ativo identity card */}
          <div className="mx-6 mb-4 bg-white rounded-xl border border-gray-200 shadow-sm">
            <div className="px-5 py-3 border-b border-gray-100 flex items-center gap-2">
              <Monitor size={15} className="text-green-700" />
              <span className="text-sm font-semibold text-gray-700">Dados Cadastrais</span>
            </div>
            <div className="px-5 py-4 space-y-4 text-sm">
              {/* Identification */}
              <div className="grid grid-cols-2 sm:grid-cols-3 gap-4">
                <Field label="Descrição"   value={data.ativo.descricao} />
                <Field label="Status"      value={STATUS_LABEL[data.ativo.status] ?? data.ativo.status} />
                <Field label="N° de Série" value={data.ativo.numero_serie} />
                <Field label="Patrimônio"  value={data.ativo.patrimonio} />
                <Field label="Cód. Terceiros (Ativo)" value={data.ativo.codigo_terceiros} />
                <Field label="Cadastrado em" value={fmtDate(data.ativo.created_at)} />
                <Field label="Última Movimentação" value={fmtDt(data.summary.ultimaMovimentacao)} />
              </div>

              {/* Product / Model section */}
              <div className="border-t border-gray-100 pt-4">
                <p className="text-[10px] font-bold uppercase tracking-widest text-gray-400 mb-3">Produto / Modelo</p>
                <div className="grid grid-cols-2 sm:grid-cols-3 gap-4">
                  <div>
                    <p className="text-xs text-gray-500">Modelo</p>
                    <p className="font-medium text-gray-800 mt-0.5">{data.ativo.modelo_nome ?? '—'}</p>
                    {data.ativo.modelo_codigo_terceiros && (
                      <span className="font-mono text-[10px] bg-slate-100 text-slate-600 px-1.5 py-0.5 rounded mt-0.5 inline-block">
                        {data.ativo.modelo_codigo_terceiros}
                      </span>
                    )}
                  </div>
                  {data.ativo.modelo_part_number && (
                    <div>
                      <p className="text-xs text-gray-500">Part Number</p>
                      <p className="font-mono font-medium text-blue-700 mt-0.5">{data.ativo.modelo_part_number}</p>
                    </div>
                  )}
                  <div>
                    <p className="text-xs text-gray-500">Fabricante</p>
                    <p className="font-medium text-gray-800 mt-0.5">{data.ativo.fabricante_nome ?? '—'}</p>
                    {data.ativo.fabricante_codigo_terceiros && (
                      <span className="font-mono text-[10px] bg-slate-100 text-slate-600 px-1.5 py-0.5 rounded mt-0.5 inline-block">
                        {data.ativo.fabricante_codigo_terceiros}
                      </span>
                    )}
                  </div>
                  <div>
                    <p className="text-xs text-gray-500">Tipo de Ativo</p>
                    <p className="font-medium text-gray-800 mt-0.5">{data.ativo.tipo_ativo_nome ?? '—'}</p>
                    {data.ativo.tipo_ativo_codigo_terceiros && (
                      <span className="font-mono text-[10px] bg-slate-100 text-slate-600 px-1.5 py-0.5 rounded mt-0.5 inline-block">
                        {data.ativo.tipo_ativo_codigo_terceiros}
                      </span>
                    )}
                  </div>
                  {(data.ativo.tecnologia_nome || data.ativo.tecnologia_codigo_terceiros) && (
                    <div>
                      <p className="text-xs text-gray-500">Tecnologia</p>
                      <p className="font-medium text-gray-800 mt-0.5">{data.ativo.tecnologia_nome ?? '—'}</p>
                      {data.ativo.tecnologia_codigo_terceiros && (
                        <span className="font-mono text-[10px] bg-slate-100 text-slate-600 px-1.5 py-0.5 rounded mt-0.5 inline-block">
                          {data.ativo.tecnologia_codigo_terceiros}
                        </span>
                      )}
                    </div>
                  )}
                </div>
              </div>
            </div>
          </div>

          {/* Tabs */}
          <div className="mx-6 mb-1 flex gap-1 border-b border-gray-200">
            {([
              { key: 'overview',        label: 'Ciclo Atual',     Icon: Activity },
              { key: 'ciclos',          label: `Histórico (${data.historicoCiclos.length})`, Icon: History },
              { key: 'relacionamentos', label: 'Vínculos',        Icon: Users },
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
            {/* ── Tab: Ciclo Atual ── */}
            {tab === 'overview' && (
              data.cicloAtual ? (
                <CicloCard ciclo={data.cicloAtual} highlight />
              ) : (
                <EmptyState label="Nenhum ciclo ativo no momento." />
              )
            )}

            {/* ── Tab: Histórico ── */}
            {tab === 'ciclos' && (
              data.historicoCiclos.length === 0 ? (
                <EmptyState label="Nenhum ciclo registrado para este ativo." />
              ) : (
                <div className="space-y-3">
                  {data.historicoCiclos.map(c => (
                    <CicloCard key={c.id} ciclo={c} highlight={c.situacao === 'ATIVO'} />
                  ))}
                </div>
              )
            )}

            {/* ── Tab: Vínculos ── */}
            {tab === 'relacionamentos' && (
              <div className="grid sm:grid-cols-2 gap-4">
                <RelCard title="Clientes" Icon={Users} items={data.relacionamentos.clientes.map(c => c.nome ?? `#${c.id}`)} />
                <RelCard title="Projetos" Icon={FolderOpen} items={data.relacionamentos.projetos.map(p => `${p.codigo ?? ''} — ${p.nome ?? `#${p.id}`}`.trim())} />
                <RelCard title="Contratos" Icon={FileText} items={data.relacionamentos.contratos.map(c => c.numero ?? `#${c.id}`)} />
                <RelCard title="Localidades" Icon={MapPin} items={data.relacionamentos.localidades.map(l => `${l.nome}${l.cidade ? ` · ${l.cidade}/${l.estado}` : ''}`)} />
              </div>
            )}

            {/* ── Tab: Eventos ── */}
            {tab === 'eventos' && (
              data.eventos.length === 0 ? (
                <EmptyState label="Nenhum evento de domínio registrado para este ativo." />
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
                <EmptyState label="Nenhum registro de auditoria para este ativo." />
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

function KpiCard({ label, value, small }: { label: string; value: string | number; small?: boolean }) {
  return (
    <div className="bg-white rounded-xl border border-gray-200 px-4 py-3 shadow-sm">
      <p className="text-xs text-gray-500 mb-1">{label}</p>
      <p className={`font-semibold text-gray-900 truncate ${small ? 'text-sm' : 'text-lg'}`}>{value}</p>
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

function CicloCard({ ciclo, highlight }: { ciclo: CicloRow; highlight?: boolean }) {
  const statusColor = STATUS_CICLO_COLOR[ciclo.status] ?? 'bg-gray-100 text-gray-600';
  return (
    <div className={`bg-white rounded-xl border shadow-sm overflow-hidden ${highlight ? 'border-green-200' : 'border-gray-200'}`}>
      <div className={`px-5 py-2.5 flex items-center justify-between ${highlight ? 'bg-green-50' : 'bg-gray-50'}`}>
        <span className="text-sm font-semibold text-gray-800">{ciclo.ciclo_codigo ?? `Ciclo #${ciclo.id}`}</span>
        <span className={`text-xs px-2.5 py-1 rounded-full font-medium ${statusColor}`}>
          {STATUS_CICLO_LABEL[ciclo.status] ?? ciclo.status}
        </span>
      </div>
      <div className="px-5 py-4 grid grid-cols-2 sm:grid-cols-3 gap-3 text-sm">
        <Field label="Cliente"    value={ciclo.cliente_nome} />
        <Field label="Projeto"    value={ciclo.nome_projeto ? `${ciclo.codigo_projeto ?? ''} — ${ciclo.nome_projeto}` : null} />
        <Field label="Contrato"   value={ciclo.numero_contrato} />
        <Field label="Localidade" value={ciclo.localidade_nome ? `${ciclo.localidade_nome}${ciclo.localidade_cidade ? ` · ${ciclo.localidade_cidade}/${ciclo.localidade_estado}` : ''}` : null} />
        <Field label="Início"     value={fmtDate(ciclo.data_inicio)} />
        <Field label="Fim"        value={fmtDate(ciclo.data_fim)} />
        {ciclo.monitoramento && <Field label="Monitoramento" value={ciclo.monitoramento} />}
        {ciclo.parcela_total !== null && <Field label="Parcelas" value={`${ciclo.parcela_atual ?? '?'} / ${ciclo.parcela_total}`} />}
      </div>
      {(ciclo.nf_saida || ciclo.filial_saida_codigo || ciclo.data_nf_saida || ciclo.chave_acesso_nf_saida || (ciclo.total_anexos ?? 0) > 0) && (
        <div className="px-5 pb-4 border-t border-gray-100 pt-3">
          <p className="text-[10px] font-bold uppercase tracking-widest text-gray-400 mb-2">Dados Fiscais</p>
          <div className="grid grid-cols-2 sm:grid-cols-3 gap-3 text-sm">
            {ciclo.nf_saida && <Field label="NF Saída" value={ciclo.nf_saida_serie ? `${ciclo.nf_saida} / ${ciclo.nf_saida_serie}` : ciclo.nf_saida} />}
            {ciclo.filial_saida_codigo && <Field label="Filial" value={ciclo.filial_saida_nome ? `${ciclo.filial_saida_codigo} — ${ciclo.filial_saida_nome}` : ciclo.filial_saida_codigo} />}
            {ciclo.data_nf_saida && <Field label="Data NF" value={fmtDate(ciclo.data_nf_saida)} />}
            {ciclo.chave_acesso_nf_saida && (
              <div className="col-span-2 sm:col-span-3">
                <p className="text-xs text-gray-400 mb-0.5">Chave de Acesso NFe</p>
                <p className="font-mono text-xs text-gray-600 break-all">{ciclo.chave_acesso_nf_saida}</p>
              </div>
            )}
            {ciclo.observacao_fiscal && (
              <div className="col-span-2 sm:col-span-3">
                <Field label="Obs. Fiscal" value={ciclo.observacao_fiscal} />
              </div>
            )}
            {(ciclo.total_anexos ?? 0) > 0 && (
              <div>
                <p className="text-xs text-gray-400 mb-0.5">Documentos</p>
                <span className="inline-flex items-center gap-1 rounded-full bg-blue-50 border border-blue-200 px-2 py-0.5 text-xs font-semibold text-blue-700">
                  {ciclo.total_anexos} anexo{ciclo.total_anexos !== 1 ? 's' : ''}
                </span>
              </div>
            )}
          </div>
        </div>
      )}
    </div>
  );
}

function RelCard({ title, Icon, items }: { title: string; Icon: any; items: string[] }) {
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
            <li key={i} className="px-5 py-2.5 text-sm text-gray-700">{item}</li>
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
