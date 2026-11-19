import React, { useState, useCallback, useEffect } from 'react';
import { useAuth } from '../context/AuthContext';
import { integracoesService } from '../services/integracoesService';
import type { IntegrationImport, EscopoItem } from '../services/integracoesService';
import { Pagination } from '../components/ui/Pagination';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { RefreshCw, Search, X, ChevronRight, AlertCircle, CheckCircle2, Clock, Ban, Zap } from 'lucide-react';
import { sanitizeDisplayData } from '../utils/security';

// ─── Permission hook ────────────────────────────────────────────────────────────

function useModulePermission(moduleName: string) {
  const { permissions } = useAuth();
  const perm = permissions.find((p: any) => p.module_name === moduleName);
  return {
    canRead: !!perm?.can_read,
    canCreate: !!perm?.can_create,
    canUpdate: !!perm?.can_update,
    canDelete: !!perm?.can_delete,
  };
}

// ─── Status helpers ─────────────────────────────────────────────────────────────

function importStatusBadge(status: string) {
  const map: Record<string, string> = {
    RECEBIDO: 'bg-slate-100 text-slate-600 border-slate-200',
    PROCESSANDO: 'bg-blue-50 text-blue-700 border-blue-200',
    PROCESSADO: 'bg-emerald-50 text-emerald-700 border-emerald-200',
    PROCESSADO_COM_ERROS: 'bg-amber-50 text-amber-700 border-amber-200',
    ERRO: 'bg-red-50 text-red-700 border-red-200',
    IGNORADO_POR_IDEMPOTENCIA: 'bg-purple-50 text-purple-700 border-purple-200',
  };
  return map[status] ?? 'bg-slate-100 text-slate-600 border-slate-200';
}

function importStatusLabel(status: string) {
  const map: Record<string, string> = {
    RECEBIDO: 'Recebido',
    PROCESSANDO: 'Processando',
    PROCESSADO: 'Processado',
    PROCESSADO_COM_ERROS: 'Processado c/ Erros',
    ERRO: 'Erro',
    IGNORADO_POR_IDEMPOTENCIA: 'Ignorado (Idempotência)',
  };
  return map[status] ?? status;
}

function importStatusIcon(status: string) {
  if (status === 'PROCESSADO') return <CheckCircle2 className="w-3 h-3" />;
  if (status === 'PROCESSANDO' || status === 'RECEBIDO') return <Clock className="w-3 h-3" />;
  if (status === 'ERRO') return <AlertCircle className="w-3 h-3" />;
  if (status === 'PROCESSADO_COM_ERROS') return <AlertCircle className="w-3 h-3" />;
  if (status === 'IGNORADO_POR_IDEMPOTENCIA') return <Ban className="w-3 h-3" />;
  return null;
}

function itemStatusBadge(status: string) {
  const map: Record<string, string> = {
    RECEBIDO: 'bg-slate-100 text-slate-600',
    VALIDADO: 'bg-emerald-50 text-emerald-700',
    PARCIALMENTE_IMPLANTADO: 'bg-blue-50 text-blue-700',
    IMPLANTADO: 'bg-primary/10 text-primary',
    CANCELADO: 'bg-slate-100 text-slate-500',
    ERRO: 'bg-red-50 text-red-700',
  };
  return map[status] ?? 'bg-slate-100 text-slate-500';
}

// ─── Component ─────────────────────────────────────────────────────────────────

export const IntegracoesEscopo: React.FC = () => {
  const perm = useModulePermission('integracoes');

  // List state
  const [imports, setImports] = useState<IntegrationImport[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize] = useState(20);
  const [loading, setLoading] = useState(false);

  // Filters
  const [search, setSearch] = useState('');
  const [filterStatus, setFilterStatus] = useState('');
  const [filterSource, setFilterSource] = useState('');
  const [filterDataInicio, setFilterDataInicio] = useState('');
  const [filterDataFim, setFilterDataFim] = useState('');

  // Detail panel
  const [selectedImport, setSelectedImport] = useState<IntegrationImport | null>(null);
  const [detailItems, setDetailItems] = useState<EscopoItem[]>([]);
  const [detailItemsTotal, setDetailItemsTotal] = useState(0);
  const [detailPage, setDetailPage] = useState(1);
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailTab, setDetailTab] = useState<'itens' | 'info'>('itens');

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  // ── Load imports ────────────────────────────────────────────────────────────
  const loadImports = useCallback(async () => {
    if (!perm.canRead) return;
    setLoading(true);
    try {
      const res = await integracoesService.listImports({
        page,
        pageSize,
        source_system: filterSource || undefined,
        status: filterStatus || undefined,
        external_id: search || undefined,
        data_inicio: filterDataInicio || undefined,
        data_fim: filterDataFim || undefined,
      });
      const result = res.data?.data;
      setImports(result?.data ?? []);
      setTotal(result?.total ?? 0);
    } catch {
      setImports([]);
      setTotal(0);
    } finally {
      setLoading(false);
    }
  }, [page, pageSize, filterSource, filterStatus, search, filterDataInicio, filterDataFim, perm.canRead]);

  useEffect(() => { loadImports(); }, [loadImports]);

  // ── Load detail items ────────────────────────────────────────────────────────
  const loadDetailItems = useCallback(async (importId: number, p = 1) => {
    setDetailLoading(true);
    try {
      const res = await integracoesService.listEscopoItens({ import_id: importId, page: p, pageSize: 20 });
      const result = res.data?.data;
      setDetailItems(result?.data ?? []);
      setDetailItemsTotal(result?.total ?? 0);
    } catch {
      setDetailItems([]);
      setDetailItemsTotal(0);
    } finally {
      setDetailLoading(false);
    }
  }, []);

  const openDetail = (imp: IntegrationImport) => {
    setSelectedImport(imp);
    setDetailPage(1);
    setDetailTab('itens');
    loadDetailItems(imp.id, 1);
  };

  const closeDetail = () => {
    setSelectedImport(null);
    setDetailItems([]);
  };

  const handleDetailPage = (p: number) => {
    setDetailPage(p);
    if (selectedImport) loadDetailItems(selectedImport.id, p);
  };

  const handleFilter = () => { setPage(1); loadImports(); };
  const clearFilters = () => {
    setSearch(''); setFilterStatus(''); setFilterSource('');
    setFilterDataInicio(''); setFilterDataFim('');
    setPage(1);
  };

  const detailTotalPages = Math.max(1, Math.ceil(detailItemsTotal / 20));

  if (!perm.canRead) {
    return (
      <div className="flex items-center justify-center h-64">
        <div className="text-center">
          <AlertCircle className="w-10 h-10 text-slate-300 mx-auto mb-3" />
          <p className="text-sm text-slate-500">Sem permissão para visualizar integrações.</p>
        </div>
      </div>
    );
  }

  return (
    <div className="flex flex-col h-full min-h-0 animate-fade-in">
      {/* ── Header ─────────────────────────────────────────────────────────────── */}
      <div className="flex items-center justify-between px-6 pt-6 pb-4 flex-shrink-0">
        <div>
          <h1 className="text-xl font-bold text-foreground">Integrações — Escopo Contratado</h1>
          <p className="text-xs text-muted-foreground mt-0.5">
            Rastreabilidade de lotes recebidos via API externa por qualquer origem.
          </p>
        </div>
        <button
          type="button"
          onClick={loadImports}
          className="flex items-center gap-1.5 px-3 py-2 text-xs font-semibold text-slate-600 border border-slate-200 rounded-lg hover:bg-slate-50 transition"
        >
          <RefreshCw className="w-3.5 h-3.5" />
          Atualizar
        </button>
      </div>

      {/* ── Filter bar ──────────────────────────────────────────────────────────── */}
      <div className="px-6 pb-4 flex-shrink-0">
        <div className="flex flex-wrap gap-2 items-end">
          <div className="relative">
            <Search className="absolute left-2.5 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400 pointer-events-none" />
            <input
              type="text"
              placeholder="External ID..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              onKeyDown={(e) => e.key === 'Enter' && handleFilter()}
              className="pl-8 pr-3 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:ring-0 w-52"
            />
          </div>
          <input
            type="text"
            placeholder="Source system..."
            value={filterSource}
            onChange={(e) => setFilterSource(e.target.value)}
            onKeyDown={(e) => e.key === 'Enter' && handleFilter()}
            className="px-3 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:ring-0 w-44"
          />
          <select
            value={filterStatus}
            onChange={(e) => { setFilterStatus(e.target.value); setPage(1); }}
            className="px-3 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:ring-0 w-48"
          >
            <option value="">Todos os status</option>
            <option value="RECEBIDO">Recebido</option>
            <option value="PROCESSANDO">Processando</option>
            <option value="PROCESSADO">Processado</option>
            <option value="PROCESSADO_COM_ERROS">Processado c/ Erros</option>
            <option value="ERRO">Erro</option>
            <option value="IGNORADO_POR_IDEMPOTENCIA">Ignorado</option>
          </select>
          <input
            type="date"
            value={filterDataInicio}
            onChange={(e) => setFilterDataInicio(e.target.value)}
            className="px-3 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:ring-0"
          />
          <span className="text-xs text-slate-400">até</span>
          <input
            type="date"
            value={filterDataFim}
            onChange={(e) => setFilterDataFim(e.target.value)}
            className="px-3 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:ring-0"
          />
          <button
            type="button"
            onClick={handleFilter}
            className="px-3 py-1.5 text-xs font-semibold bg-primary text-white rounded-lg hover:bg-primary/90 transition"
          >
            Filtrar
          </button>
          {(search || filterStatus || filterSource || filterDataInicio || filterDataFim) && (
            <button
              type="button"
              onClick={clearFilters}
              className="flex items-center gap-1 px-2.5 py-1.5 text-xs text-slate-500 border border-slate-200 rounded-lg hover:bg-slate-50 transition"
            >
              <X className="w-3 h-3" /> Limpar
            </button>
          )}
        </div>
      </div>

      {/* ── Content ─────────────────────────────────────────────────────────────── */}
      <div className="flex-1 flex min-h-0 px-6 pb-6 gap-4">

        {/* Import list */}
        <div className={`flex flex-col bg-white border border-border rounded-xl shadow-sm overflow-hidden transition-all duration-200 ${selectedImport ? 'w-2/5 flex-shrink-0' : 'flex-1'}`}>
          <div className="flex-1 overflow-y-auto min-h-0">
            {loading ? (
              <SkeletonTable rows={8} columns={5} />
            ) : imports.length === 0 ? (
              <div className="flex flex-col items-center justify-center py-16 text-center">
                <Zap className="w-10 h-10 text-slate-200 mb-3" />
                <p className="text-sm font-medium text-slate-400">Nenhuma importação encontrada</p>
                <p className="text-xs text-slate-400 mt-1">Ainda não há lotes de escopo contratado registrados.</p>
              </div>
            ) : (
              <table className="w-full text-xs">
                <thead className="bg-slate-50 border-b border-border sticky top-0">
                  <tr>
                    <th className="px-4 py-3 text-left font-semibold text-slate-500 uppercase tracking-wide text-[10px]">ID</th>
                    <th className="px-4 py-3 text-left font-semibold text-slate-500 uppercase tracking-wide text-[10px]">Origem</th>
                    <th className="px-4 py-3 text-left font-semibold text-slate-500 uppercase tracking-wide text-[10px]">External ID</th>
                    <th className="px-4 py-3 text-left font-semibold text-slate-500 uppercase tracking-wide text-[10px]">Itens</th>
                    <th className="px-4 py-3 text-left font-semibold text-slate-500 uppercase tracking-wide text-[10px]">Status</th>
                    <th className="px-4 py-3 text-left font-semibold text-slate-500 uppercase tracking-wide text-[10px]">Recebido</th>
                    <th className="px-1 py-3"></th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-border">
                  {imports.map((imp) => (
                    <tr
                      key={imp.id}
                      onClick={() => openDetail(imp)}
                      className={`cursor-pointer transition hover:bg-slate-50 ${selectedImport?.id === imp.id ? 'bg-primary/5' : ''}`}
                    >
                      <td className="px-4 py-3 font-mono text-slate-500">#{imp.id}</td>
                      <td className="px-4 py-3">
                        <span className="font-medium text-foreground">{imp.source_system}</span>
                        {imp.flow_type && (
                          <div className="text-[10px] text-slate-400 mt-0.5">{imp.flow_type}</div>
                        )}
                      </td>
                      <td className="px-4 py-3 max-w-[10rem] truncate text-slate-500 font-mono text-[10px]">
                        {imp.external_id ?? <span className="italic text-slate-300">—</span>}
                      </td>
                      <td className="px-4 py-3">
                        <div className="flex items-center gap-2">
                          <span className="text-emerald-600 font-semibold">{imp.processed_items}</span>
                          <span className="text-slate-300">/</span>
                          <span className="text-slate-500">{imp.total_items}</span>
                          {imp.failed_items > 0 && (
                            <span className="text-red-500 font-semibold ml-1">({imp.failed_items} erro{imp.failed_items > 1 ? 's' : ''})</span>
                          )}
                        </div>
                      </td>
                      <td className="px-4 py-3">
                        <span className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold border ${importStatusBadge(imp.status)}`}>
                          {importStatusIcon(imp.status)}
                          {importStatusLabel(imp.status)}
                        </span>
                      </td>
                      <td className="px-4 py-3 text-slate-400 whitespace-nowrap">
                        {imp.received_at ? new Date(imp.received_at).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }) : '—'}
                      </td>
                      <td className="px-2 py-3">
                        <ChevronRight className="w-3.5 h-3.5 text-slate-300" />
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>

          {/* Pagination */}
          {!loading && total > 0 && (
            <div className="px-4 py-3 border-t border-border flex-shrink-0">
              <Pagination
                page={page}
                totalPages={totalPages}
                total={total}
                pageSize={pageSize}
                onPageChange={setPage}
                showGoTo
              />
            </div>
          )}
        </div>

        {/* Detail panel */}
        {selectedImport && (
          <div className="flex-1 bg-white border border-border rounded-xl shadow-sm overflow-hidden flex flex-col animate-fade-in">
            {/* Detail header */}
            <div className="px-5 py-4 border-b border-border flex-shrink-0 flex items-start justify-between">
              <div>
                <div className="flex items-center gap-2">
                  <span className="text-xs font-mono text-slate-400">#{selectedImport.id}</span>
                  <span className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold border ${importStatusBadge(selectedImport.status)}`}>
                    {importStatusIcon(selectedImport.status)}
                    {importStatusLabel(selectedImport.status)}
                  </span>
                </div>
                <h2 className="text-sm font-bold text-foreground mt-1">{selectedImport.source_system}</h2>
                {selectedImport.external_id && (
                  <p className="text-[11px] font-mono text-slate-500 mt-0.5">{selectedImport.external_id}</p>
                )}
              </div>
              <button type="button" onClick={closeDetail} className="p-1.5 rounded-lg text-slate-400 hover:text-slate-600 hover:bg-slate-100 transition">
                <X className="w-4 h-4" />
              </button>
            </div>

            {/* KPI bar */}
            <div className="grid grid-cols-5 divide-x divide-border border-b border-border flex-shrink-0">
              <div className="px-3 py-3 text-center">
                <div className="text-lg font-bold text-foreground">{selectedImport.total_items}</div>
                <div className="text-[10px] text-slate-500 uppercase tracking-wide">Total</div>
              </div>
              <div className="px-3 py-3 text-center">
                <div className="text-lg font-bold text-emerald-600">{selectedImport.processed_items}</div>
                <div className="text-[10px] text-slate-500 uppercase tracking-wide">Processados</div>
              </div>
              <div className="px-3 py-3 text-center">
                <div className={`text-lg font-bold ${selectedImport.failed_items > 0 ? 'text-red-500' : 'text-slate-300'}`}>
                  {selectedImport.failed_items}
                </div>
                <div className="text-[10px] text-slate-500 uppercase tracking-wide">Erros</div>
              </div>
              <div className="px-3 py-3 text-center">
                <div className="text-lg font-bold text-blue-600">{selectedImport.total_ativos_criados ?? 0}</div>
                <div className="text-[10px] text-slate-500 uppercase tracking-wide">Ativos</div>
              </div>
              <div className="px-3 py-3 text-center">
                <div className="text-lg font-bold text-indigo-600">{selectedImport.total_ciclos_criados ?? 0}</div>
                <div className="text-[10px] text-slate-500 uppercase tracking-wide">Ciclos</div>
              </div>
            </div>

            {/* Tabs */}
            <div className="flex border-b border-border flex-shrink-0">
              {(['itens', 'info'] as const).map((tab) => (
                <button
                  key={tab}
                  type="button"
                  onClick={() => setDetailTab(tab)}
                  className={`px-5 py-2.5 text-xs font-semibold capitalize transition border-b-2 ${detailTab === tab ? 'border-primary text-primary' : 'border-transparent text-slate-500 hover:text-foreground'}`}
                >
                  {tab === 'itens' ? `Itens (${detailItemsTotal})` : 'Informações'}
                </button>
              ))}
            </div>

            {detailTab === 'itens' && (
              <div className="flex-1 flex flex-col min-h-0">
                <div className="flex-1 overflow-y-auto min-h-0">
                  {detailLoading ? (
                    <SkeletonTable rows={5} columns={6} />
                  ) : detailItems.length === 0 ? (
                    <div className="flex items-center justify-center py-12 text-sm text-slate-400">Nenhum item registrado.</div>
                  ) : (
                    <table className="w-full text-xs">
                      <thead className="bg-slate-50 border-b border-border sticky top-0">
                        <tr>
                          <th className="px-4 py-2.5 text-left font-semibold text-slate-500 text-[10px] uppercase tracking-wide">Item ID</th>
                          <th className="px-4 py-2.5 text-left font-semibold text-slate-500 text-[10px] uppercase tracking-wide">Modelo</th>
                          <th className="px-4 py-2.5 text-left font-semibold text-slate-500 text-[10px] uppercase tracking-wide">Localidade</th>
                          <th className="px-4 py-2.5 text-left font-semibold text-slate-500 text-[10px] uppercase tracking-wide">Qtd</th>
                          <th className="px-4 py-2.5 text-left font-semibold text-slate-500 text-[10px] uppercase tracking-wide">Pendente</th>
                          <th className="px-4 py-2.5 text-center font-semibold text-slate-500 text-[10px] uppercase tracking-wide">Ativos</th>
                          <th className="px-4 py-2.5 text-center font-semibold text-slate-500 text-[10px] uppercase tracking-wide">Ciclos</th>
                          <th className="px-4 py-2.5 text-left font-semibold text-slate-500 text-[10px] uppercase tracking-wide">Status</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-border">
                        {detailItems.map((item) => (
                          <tr key={item.id} className="hover:bg-slate-50 transition">
                            <td className="px-4 py-2.5">
                              <span className="font-mono text-[10px] text-slate-400">{item.external_item_id ?? `#${item.id}`}</span>
                            </td>
                            <td className="px-4 py-2.5">
                              <div className="font-medium text-foreground">{item.modelo_nome ?? '—'}</div>
                              {item.part_number && (
                                <div className="text-[10px] text-slate-400 font-mono">{item.part_number}</div>
                              )}
                              {item.fabricante_nome && (
                                <div className="text-[10px] text-slate-400">{item.fabricante_nome}</div>
                              )}
                            </td>
                            <td className="px-4 py-2.5">
                              <div className="text-foreground">{item.localidade_nome ?? '—'}</div>
                              {(item.cidade || item.estado) && (
                                <div className="text-[10px] text-slate-400">{[item.cidade, item.estado].filter(Boolean).join(' / ')}</div>
                              )}
                            </td>
                            <td className="px-4 py-2.5 text-center font-semibold text-foreground">{item.quantidade_contratada}</td>
                            <td className="px-4 py-2.5 text-center">
                              <span className={`font-semibold ${item.quantidade_pendente > 0 ? 'text-amber-600' : 'text-emerald-600'}`}>
                                {item.quantidade_pendente}
                              </span>
                            </td>
                            <td className="px-4 py-2.5 text-center">
                              <span className="font-semibold text-blue-600">{item.ativos_count ?? 0}</span>
                            </td>
                            <td className="px-4 py-2.5 text-center">
                              <span className="font-semibold text-indigo-600">{item.ciclos_count ?? 0}</span>
                            </td>
                            <td className="px-4 py-2.5">
                              <span className={`inline-block px-2 py-0.5 rounded-full text-[10px] font-semibold ${itemStatusBadge(item.status)}`}>
                                {item.status}
                              </span>
                              {item.error_message && (
                                <div className="text-[10px] text-red-500 mt-0.5 max-w-[14rem] truncate" title={String(sanitizeDisplayData(item.error_message))}>
                                  {String(sanitizeDisplayData(item.error_message))}
                                </div>
                              )}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  )}
                </div>
                {!detailLoading && detailItemsTotal > 20 && (
                  <div className="px-4 py-3 border-t border-border flex-shrink-0">
                    <Pagination
                      page={detailPage}
                      totalPages={detailTotalPages}
                      total={detailItemsTotal}
                      onPageChange={handleDetailPage}
                      compact
                    />
                  </div>
                )}
              </div>
            )}

            {detailTab === 'info' && (
              <div className="flex-1 overflow-y-auto min-h-0 p-5">
                <dl className="space-y-3 text-xs">
                  {[
                    { label: 'Flow Type', value: selectedImport.flow_type },
                    { label: 'Source System', value: selectedImport.source_system },
                    { label: 'External ID', value: selectedImport.external_id ?? '—' },
                    { label: 'Correlation ID', value: selectedImport.correlation_id ?? '—' },
                    { label: 'Descrição', value: selectedImport.description ?? '—' },
                    { label: 'Recebido em', value: selectedImport.received_at ? new Date(selectedImport.received_at).toLocaleString('pt-BR') : '—' },
                    { label: 'Processado em', value: selectedImport.processed_at ? new Date(selectedImport.processed_at).toLocaleString('pt-BR') : '—' },
                    { label: 'Criado em', value: new Date(selectedImport.created_at).toLocaleString('pt-BR') },
                  ].map(({ label, value }) => (
                    <div key={label} className="flex items-start gap-3">
                      <dt className="w-32 flex-shrink-0 font-semibold text-slate-500">{label}</dt>
                      <dd className="text-foreground font-mono break-all">{String(sanitizeDisplayData(value))}</dd>
                    </div>
                  ))}
                </dl>
              </div>
            )}
          </div>
        )}
      </div>
    </div>
  );
};
