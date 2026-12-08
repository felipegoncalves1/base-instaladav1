import React, { useState, useCallback, useEffect, useRef } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import { integracoesService } from '../services/integracoesService';
import type { IntegrationImport, EscopoItem } from '../services/integracoesService';
import { RefreshCw, X, Eye, Zap, ShieldOff, Wrench } from 'lucide-react';
import {
  Button, DataTable, DateRangeFilter, EmptyState, ErrorState, Field, FilterBar, IconButton, PageHeader, Pagination, Select,
  StatusBadge, Tabs, TabsContent, TabsList, TabsTrigger, notify,
} from '../components/ui';
import type { DataTableColumn } from '../components/ui';
import { sanitizeDisplayData } from '../utils/security';
import { statusOptions } from '../utils/statusRegistry';
import { enumLabel } from '../utils/enumLabels';
import { formatDateTime, formatNumber, pluralize } from '../utils/format';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { cn } from '../lib/utils';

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

// ─── Rótulos (UX-037) ─────────────────────────────────────────────────────────

const FLOW_LABELS: Record<string, string> = {
  ESCOPO_CONTRATADO: 'Escopo contratado',
};

const IMPORT_STATUS_OPTIONS = statusOptions('importacao');
const PAGE_SIZE = 20;
const ITEMS_PAGE_SIZE = 20;

const cardClass = 'rounded-xl border border-slate-200 bg-white shadow-sm';

// ─── Component ─────────────────────────────────────────────────────────────────

export const IntegracoesEscopo: React.FC = () => {
  const perm = useModulePermission('integracoes');
  // AJ-API-02 (bloco B09): a lista de importações e os itens seguem o Projeto ativo (o servidor aplica o contexto).
  const { activeProject } = useAuth();

  // List state
  const [imports, setImports] = useState<IntegrationImport[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Filters (texto com debounce de 300 ms, seleção aplicada na mudança — UX-031)
  const [search, setSearch] = useState('');
  const [filterStatus, setFilterStatus] = useState('');
  const [filterDataInicio, setFilterDataInicio] = useState('');
  const [filterDataFim, setFilterDataFim] = useState('');
  const debouncedSearch = useDebouncedValue(search.trim());

  // Detail panel
  const [selectedImport, setSelectedImport] = useState<IntegrationImport | null>(null);
  const [detailItems, setDetailItems] = useState<EscopoItem[]>([]);
  const [detailItemsTotal, setDetailItemsTotal] = useState(0);
  const [detailPage, setDetailPage] = useState(1);
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailError, setDetailError] = useState(false);
  const [detailTab, setDetailTab] = useState<'itens' | 'info'>('itens');

  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const requestSeq = useRef(0);

  // ── Load imports ────────────────────────────────────────────────────────────
  const loadImports = useCallback(async () => {
    if (!perm.canRead) return;
    const seq = ++requestSeq.current;
    setLoading(true);
    setError(null);
    try {
      const res = await integracoesService.listImports({
        page,
        pageSize: PAGE_SIZE,
        status: filterStatus || undefined,
        search: debouncedSearch || undefined,
        data_inicio: filterDataInicio || undefined,
        data_fim: filterDataFim || undefined,
      });
      if (seq !== requestSeq.current) return;
      const result = res.data?.data;
      setImports(result?.data ?? []);
      setTotal(result?.total ?? 0);
    } catch {
      if (seq !== requestSeq.current) return;
      setImports([]);
      setTotal(0);
      setError('Verifique sua conexão e tente novamente.');
    } finally {
      if (seq === requestSeq.current) setLoading(false);
    }
  }, [page, filterStatus, debouncedSearch, filterDataInicio, filterDataFim, perm.canRead]);

  useEffect(() => { loadImports(); }, [loadImports]);
  useEffect(() => { setPage(1); }, [filterStatus, debouncedSearch, filterDataInicio, filterDataFim]);

  // ── Load detail items ────────────────────────────────────────────────────────
  const loadDetailItems = useCallback(async (importId: number, p = 1) => {
    setDetailLoading(true);
    setDetailError(false);
    try {
      const res = await integracoesService.listEscopoItens({ import_id: importId, page: p, pageSize: ITEMS_PAGE_SIZE });
      const result = res.data?.data;
      setDetailItems(result?.data ?? []);
      setDetailItemsTotal(result?.total ?? 0);
    } catch {
      setDetailItems([]);
      setDetailItemsTotal(0);
      setDetailError(true);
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

  // Bloco B15 (ABI-16): a importação aberta pela aba "Importações com erro" das Pendências de integração (?importacao=ID), com a opção de reparar.
  const [searchParams] = useSearchParams();
  const importacaoDaUrl = Number(searchParams.get('importacao'));
  const [reparando, setReparando] = useState(false);
  useEffect(() => {
    if (!perm.canRead || !Number.isFinite(importacaoDaUrl) || importacaoDaUrl <= 0) return;
    let cancelado = false;
    integracoesService.getImport(importacaoDaUrl)
      .then(res => {
        const imp = res.data?.data as IntegrationImport | undefined;
        if (!cancelado && imp) openDetail(imp);
      })
      .catch(() => { if (!cancelado) notify.error('Não foi possível abrir a importação.'); });
    return () => { cancelado = true; };
  }, [importacaoDaUrl, perm.canRead]);

  const reparar = async (imp: IntegrationImport) => {
    setReparando(true);
    try {
      await integracoesService.reparar(imp.id);
      notify.success(`Importação #${imp.id} reparada: os itens com erro foram processados de novo.`);
      const atualizada = (await integracoesService.getImport(imp.id)).data?.data as IntegrationImport | undefined;
      if (atualizada) setSelectedImport(atualizada);
      loadDetailItems(imp.id, 1);
      void loadImports();
    } catch {
      notify.error('Não foi possível reparar a importação.');
    } finally {
      setReparando(false);
    }
  };

  const handleDetailPage = (p: number) => {
    setDetailPage(p);
    if (selectedImport) loadDetailItems(selectedImport.id, p);
  };

  // "Mais filtros": o período de recebimento (a busca e o Status ficam à vista).
  const moreCount = filterDataInicio || filterDataFim ? 1 : 0;
  const hasFilters = !!(search.trim() || filterStatus || moreCount > 0);
  const clearFilters = () => {
    setSearch(''); setFilterStatus('');
    setFilterDataInicio(''); setFilterDataFim('');
    setPage(1);
  };

  const detailTotalPages = Math.max(1, Math.ceil(detailItemsTotal / ITEMS_PAGE_SIZE));

  if (!perm.canRead) {
    return (
      <div className="space-y-5">
        <PageHeader title="Escopo contratado" />
        <div className={cardClass}>
          <EmptyState
            icon={<ShieldOff className="h-6 w-6" />}
            title="Sem permissão para visualizar integrações."
            description="Solicite ao administrador a permissão de leitura em Integrações."
          />
        </div>
      </div>
    );
  }

  const importColumns: DataTableColumn<IntegrationImport>[] = [
    { id: 'id', header: 'ID', cell: imp => <span className="font-mono text-slate-700">#{imp.id}</span> },
    {
      id: 'origem',
      header: 'Sistema de origem',
      cell: imp => (
        <div>
          <span className="font-medium text-slate-900">{imp.source_system}</span>
          {imp.flow_type && <div className="mt-0.5 text-xs text-slate-600">{enumLabel(FLOW_LABELS, imp.flow_type)}</div>}
        </div>
      ),
    },
    {
      id: 'externo',
      header: 'ID externo',
      cell: imp => imp.external_id
        ? <span className="block max-w-[10rem] truncate font-mono text-xs text-slate-700" title={imp.external_id}>{imp.external_id}</span>
        : <span className="text-slate-600">—</span>,
    },
    {
      id: 'itens',
      header: 'Itens processados',
      cell: imp => (
        <div className="flex flex-wrap items-center gap-x-1.5 tabular-nums">
          <span className="font-semibold text-slate-900">{formatNumber(imp.processed_items)}</span>
          <span className="text-slate-600">de {formatNumber(imp.total_items)}</span>
          {imp.failed_items > 0 && (
            <span className="font-semibold text-danger-fg">({pluralize(imp.failed_items, 'erro', 'erros')})</span>
          )}
        </div>
      ),
    },
    { id: 'status', header: 'Status', cell: imp => <StatusBadge domain="importacao" status={imp.status} showIcon /> },
    { id: 'recebido', header: 'Recebido em', cell: imp => <span className="whitespace-nowrap text-slate-700">{formatDateTime(imp.received_at)}</span> },
    {
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: imp => (
        <IconButton
          label={`Ver detalhes do lote #${imp.id}`}
          icon={<Eye />}
          onClick={() => openDetail(imp)}
        />
      ),
    },
  ];

  const itemColumns: DataTableColumn<EscopoItem>[] = [
    { id: 'item', header: 'ID do item', cell: item => <span className="font-mono text-xs text-slate-700">{item.external_item_id ?? `#${item.id}`}</span> },
    {
      id: 'modelo',
      header: 'Modelo',
      cell: item => (
        <div>
          <div className="font-medium text-slate-900">{item.modelo_nome ?? '—'}</div>
          {item.part_number && <div className="font-mono text-xs text-slate-600">{item.part_number}</div>}
          {item.fabricante_nome && <div className="text-xs text-slate-600">{item.fabricante_nome}</div>}
        </div>
      ),
    },
    {
      // AJ-API-01 (bloco B08): a loja (Cliente) do item, no lugar da Localidade.
      id: 'loja',
      header: 'Loja',
      cell: item => (
        <div>
          <div className="text-slate-900">{[item.loja_codigo_terceiros, item.loja_nome_fantasia].filter(Boolean).join(' — ') || '—'}</div>
          {(item.cidade || item.uf) && <div className="text-xs text-slate-600">{[item.cidade, item.uf].filter(Boolean).join(' / ')}</div>}
        </div>
      ),
    },
    { id: 'qtd', header: 'Contratada', numeric: true, cell: item => <span className="font-semibold text-slate-900">{formatNumber(item.quantidade_contratada)}</span> },
    {
      id: 'pendente',
      header: 'Pendente',
      numeric: true,
      cell: item => (
        <span className={cn('font-semibold', item.quantidade_pendente > 0 ? 'text-warning-fg' : 'text-slate-700')}>
          {formatNumber(item.quantidade_pendente)}
        </span>
      ),
    },
    { id: 'ativos', header: 'Ativos', numeric: true, cell: item => formatNumber(item.ativos_count ?? 0) },
    { id: 'ciclos', header: 'Ciclos', numeric: true, cell: item => formatNumber(item.ciclos_count ?? 0) },
    {
      id: 'status',
      header: 'Status',
      cell: item => (
        <div>
          <StatusBadge domain="itemImportacao" status={item.status} />
          {item.error_message && (
            <div className="mt-0.5 max-w-[14rem] truncate text-xs text-danger-fg" title={String(sanitizeDisplayData(item.error_message))}>
              {String(sanitizeDisplayData(item.error_message))}
            </div>
          )}
        </div>
      ),
    },
  ];

  return (
    <div className="space-y-5 animate-fade-in">
      <PageHeader
        title="Escopo contratado"
        description={`Lotes de escopo contratado recebidos de sistemas externos pela API de integração, com o resultado do processamento${
          activeProject ? ` — só os do Projeto ativo ${activeProject.codigo} — ${activeProject.nome}` : ''}.`}
        actions={
          <Button variant="secondary" onClick={loadImports} loading={loading && imports.length > 0} leftIcon={<RefreshCw className="h-4 w-4" aria-hidden="true" />}>
            Atualizar
          </Button>
        }
      />

      {/* ── Filtros: busca única + Status; o período em "Mais filtros" (padrão global de filtros) ── */}
      <FilterBar
        search={{
          label: 'Buscar importações',
          value: search,
          onChange: setSearch,
          placeholder: 'ID externo, sistema de origem, ID de correlação ou descrição...',
        }}
        primary={(
          <Field label="Status">
            <Select placeholder="Todos os status" options={IMPORT_STATUS_OPTIONS} value={filterStatus} onChange={(e) => setFilterStatus(e.target.value)} />
          </Field>
        )}
        moreCount={moreCount}
        hasFilters={hasFilters}
        onClear={clearFilters}
      >
        <DateRangeFilter
          className="sm:col-span-2"
          legend="Período de recebimento"
          hideLegend
          fromLabel="Recebido em (de)"
          toLabel="Recebido em (até)"
          value={{ from: filterDataInicio, to: filterDataFim }}
          onChange={(range) => { setFilterDataInicio(range.from); setFilterDataFim(range.to); }}
        />
      </FilterBar>

      {/* ── Conteúdo ────────────────────────────────────────────────────────────── */}
      <div className="flex min-h-0 flex-col gap-4 xl:flex-row">

        {/* Lista de importações */}
        <div className={cn('flex min-w-0 flex-col gap-3', selectedImport ? 'xl:w-2/5 xl:flex-shrink-0' : 'flex-1')}>
          {error ? (
            <div className={cardClass}>
              <ErrorState title="Não foi possível carregar as importações." description={error} onRetry={loadImports} retrying={loading} />
            </div>
          ) : (
            <DataTable
              caption="Lotes de escopo contratado recebidos"
              data={imports}
              columns={importColumns}
              getRowId={imp => String(imp.id)}
              loading={loading && imports.length === 0}
              busy={loading && imports.length > 0}
              onRowClick={openDetail}
              rowClassName={imp => (selectedImport?.id === imp.id ? 'bg-slate-100' : undefined)}
              emptyState={
                <EmptyState
                  icon={<Zap className="h-6 w-6" />}
                  title={hasFilters ? 'Nenhuma importação encontrada para os filtros aplicados.' : 'Nenhuma importação encontrada'}
                  description={hasFilters ? undefined : 'Ainda não há lotes de escopo contratado registrados.'}
                  action={hasFilters && <Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button>}
                />
              }
            />
          )}

          {!loading && total > 0 && (
            <Pagination
              page={page}
              totalPages={totalPages}
              total={total}
              pageSize={PAGE_SIZE}
              onPageChange={setPage}
              showGoTo
              itemLabel={{ singular: 'lote', plural: 'lotes' }}
            />
          )}
        </div>

        {/* Detalhe do lote */}
        {selectedImport && (
          <section aria-labelledby="lote-detalhe-titulo" className={cn(cardClass, 'flex min-w-0 flex-1 flex-col overflow-hidden animate-fade-in')}>
            <div className="flex flex-shrink-0 items-start justify-between gap-3 border-b border-slate-200 px-5 py-4">
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-mono text-xs text-slate-600">#{selectedImport.id}</span>
                  <StatusBadge domain="importacao" status={selectedImport.status} showIcon />
                </div>
                <h2 id="lote-detalhe-titulo" className="mt-1 text-base font-semibold text-slate-900">{selectedImport.source_system}</h2>
                {selectedImport.external_id && (
                  <p className="mt-0.5 break-all font-mono text-xs text-slate-600">{selectedImport.external_id}</p>
                )}
              </div>
              <div className="flex flex-shrink-0 items-center gap-2">
                {perm.canCreate && selectedImport.failed_items > 0 && (
                  <Button size="sm" variant="secondary" leftIcon={<Wrench className="h-3.5 w-3.5" aria-hidden="true" />} loading={reparando}
                    onClick={() => void reparar(selectedImport)}>
                    Reparar
                  </Button>
                )}
                <IconButton label={`Fechar detalhes do lote #${selectedImport.id}`} icon={<X />} onClick={closeDetail} />
              </div>
            </div>

            {/* Números do lote (neutros; só erros acima de zero ganham cor) */}
            <dl className="grid flex-shrink-0 grid-cols-3 divide-x divide-slate-200 border-b border-slate-200 sm:grid-cols-5">
              {[
                { label: 'Total', value: selectedImport.total_items },
                { label: 'Processados', value: selectedImport.processed_items },
                { label: 'Erros', value: selectedImport.failed_items, danger: selectedImport.failed_items > 0 },
                { label: 'Ativos criados', value: selectedImport.total_ativos_criados ?? 0 },
                { label: 'Ciclos criados', value: selectedImport.total_ciclos_criados ?? 0 },
              ].map(k => (
                <div key={k.label} className="flex flex-col-reverse px-3 py-3 text-center">
                  <dt className="text-xs text-slate-600">{k.label}</dt>
                  <dd className={cn('text-lg font-semibold tabular-nums', k.danger ? 'text-danger-fg' : 'text-slate-900')}>{formatNumber(k.value)}</dd>
                </div>
              ))}
            </dl>

            <Tabs value={detailTab} onValueChange={(v) => setDetailTab(v as 'itens' | 'info')} className="flex min-h-0 flex-1 flex-col">
              <TabsList aria-label="Detalhes do lote" className="flex-shrink-0 px-3">
                <TabsTrigger value="itens" count={detailItemsTotal}>Itens</TabsTrigger>
                <TabsTrigger value="info">Informações</TabsTrigger>
              </TabsList>

              <TabsContent value="itens" className="flex min-h-0 flex-1 flex-col gap-3 p-3">
                {detailError ? (
                  <ErrorState compact title="Não foi possível carregar os itens do lote." onRetry={() => loadDetailItems(selectedImport.id, detailPage)} />
                ) : (
                  <DataTable
                    caption={`Itens do lote #${selectedImport.id}`}
                    data={detailItems}
                    columns={itemColumns}
                    getRowId={item => String(item.id)}
                    loading={detailLoading && detailItems.length === 0}
                    busy={detailLoading && detailItems.length > 0}
                    emptyState={<EmptyState compact title="Nenhum item registrado." />}
                  />
                )}
                {!detailLoading && detailItemsTotal > ITEMS_PAGE_SIZE && (
                  <Pagination
                    page={detailPage}
                    totalPages={detailTotalPages}
                    total={detailItemsTotal}
                    onPageChange={handleDetailPage}
                    compact
                    itemLabel={{ singular: 'item', plural: 'itens' }}
                  />
                )}
              </TabsContent>

              <TabsContent value="info" className="min-h-0 flex-1 overflow-y-auto p-5">
                <dl className="space-y-3 text-sm">
                  {[
                    { label: 'Tipo de fluxo', value: selectedImport.flow_type ? `${enumLabel(FLOW_LABELS, selectedImport.flow_type)} (${selectedImport.flow_type})` : '—' },
                    { label: 'Sistema de origem', value: selectedImport.source_system },
                    { label: 'ID externo', value: selectedImport.external_id ?? '—' },
                    { label: 'ID de correlação', value: selectedImport.correlation_id ?? '—' },
                    { label: 'Descrição', value: selectedImport.description ?? '—' },
                    { label: 'Recebido em', value: formatDateTime(selectedImport.received_at) },
                    { label: 'Processado em', value: formatDateTime(selectedImport.processed_at) },
                    { label: 'Criado em', value: formatDateTime(selectedImport.created_at) },
                  ].map(({ label, value }) => (
                    <div key={label} className="flex flex-col gap-0.5 sm:flex-row sm:items-start sm:gap-3">
                      <dt className="w-40 flex-shrink-0 font-medium text-slate-600">{label}</dt>
                      <dd className="break-all font-mono text-slate-900">{String(sanitizeDisplayData(value))}</dd>
                    </div>
                  ))}
                </dl>
              </TabsContent>
            </Tabs>
          </section>
        )}
      </div>
    </div>
  );
};
