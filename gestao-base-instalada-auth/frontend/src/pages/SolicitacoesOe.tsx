import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { ChevronDown, ChevronRight, Inbox } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { ExportButton } from '../components/ExportButton';
import { SavedFiltersControl } from '../components/SavedFiltersControl';
import { SearchableSelect, type SearchableSelectOption } from '../components/SearchableSelect';
import { useModulePermission } from '../components/baseInstalada/shared';
import {
  Badge, Button, DataTable, DateRangeFilter, EmptyState, ErrorState, Field, FilterBar, PageHeader, Pagination, Select,
  type DataTableColumn, type DateRange,
} from '../components/ui';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { useRestorableState } from '../hooks/useRestorableState';
import { projetosService, type Projeto } from '../services/projetosService';
import {
  solicitacoesOeService, paramsDaFila,
  type ContadoresFila, type FilaSolicitacoesOe, type FiltrosFila, type GrupoFila, type ModoFila, type SolicitacaoOe,
} from '../services/solicitacoesOeService';
import type { StatusTone } from '../utils/statusRegistry';
import { formatDateTime } from '../utils/format';

// ─── Solicitações do OE (bloco B13, ABI-02) ───────────────────────────────────
// A fila das Solicitações de Conciliação vindas do Novo OE: contadores (filtros
// rápidos), filtros, três modos (Por Projeto — padrão —, Por ciclo e Todas) e a
// exportação CSV. Segue a abrangência do usuário, e não o Projeto ativo (exceção
// da CTX-03): o filtro de Projeto começa no Projeto ativo e pode ser trocado ou
// limpo. A análise de cada solicitação é da ABI-03.

const PAGE_SIZE = 20;
const LIST_KEY = 'solicitacoes-oe';

export const SITUACAO_LABELS: Record<string, string> = {
  AGUARDANDO_ANALISE: 'Aguardando análise',
  EM_REANALISE: 'Em reanálise',
  AGUARDANDO_CORRECAO_OE: 'Aguardando correção no OE',
  CONFIRMADA: 'Confirmada',
  RECUSADA: 'Recusada',
  CONFLITO_VERSAO: 'Conflito de versão',
};

const SITUACAO_TONE: Record<string, StatusTone> = {
  AGUARDANDO_ANALISE: 'info',
  EM_REANALISE: 'warning',
  AGUARDANDO_CORRECAO_OE: 'neutral',
  CONFIRMADA: 'success',
  RECUSADA: 'danger',
  CONFLITO_VERSAO: 'danger',
};

export const TIPO_LABELS: Record<string, string> = {
  INCLUSAO_CICLO: 'Inclusão de ciclo',
  MUDANCA_STATUS: 'Mudança de status',
  DEVOLUCAO: 'Devolução',
  ENCERRAMENTO: 'Encerramento',
  CANCELAMENTO: 'Cancelamento',
  TROCA_TECNICA: 'Troca técnica',
  RETIRADA_COBRANCA: 'Retirada da cobrança',
  CORRECAO_DADOS: 'Correção de dados',
  MUDANCA_VINCULO: 'Mudança de vínculo',
  TROCA_ENDERECO: 'Troca de Endereço',
  DESISTENCIA_TROCA_ENDERECO: 'Desistência da Troca de Endereço',
};

const INDICADOR_LABELS: Record<string, string> = {
  ATRASADA: 'Atrasada',
  BLOQUEADA_DEPENDENCIA: 'Bloqueada por dependência',
  OBSOLETA: 'Obsoleta — desistência recebida',
  CADASTRO_AUSENTE: 'Cadastro ausente',
  ALTERADA_NA_BASE_INSTALADA: 'Alterada na Base Instalada depois da abertura',
  FALHA_ENTREGA: 'Falha na entrega da resposta',
  EM_CONCILIACAO: 'Em conciliação',
  PENDENTE_REGULARIZACAO: 'Pendente de regularização',
  NOVA_VERSAO_APOS_CORRECAO: 'Nova versão após correção', // bloco B15 (ABI-05)
};

const INDICADOR_TONE: Record<string, StatusTone> = {
  ATRASADA: 'danger',
  BLOQUEADA_DEPENDENCIA: 'warning',
  OBSOLETA: 'neutral',
  CADASTRO_AUSENTE: 'warning',
  ALTERADA_NA_BASE_INSTALADA: 'info',
  FALHA_ENTREGA: 'danger',
  EM_CONCILIACAO: 'warning',
  PENDENTE_REGULARIZACAO: 'danger',
  NOVA_VERSAO_APOS_CORRECAO: 'info',
};

const RESPOSTA_LABELS: Record<string, string> = {
  AGUARDANDO_ENTREGA: 'Aguardando entrega',
  ACEITA_MIDDLEWARE: 'Aceita pelo middleware',
  ENTREGUE_OE: 'Entregue ao OE',
  FALHA_ENTREGA: 'Falha na entrega',
};

const MODOS: Array<{ value: ModoFila; label: string }> = [
  { value: 'projeto', label: 'Por Projeto' },
  { value: 'ciclo', label: 'Por ciclo' },
  { value: 'todas', label: 'Todas' },
];

/** Os contadores do topo e o filtro rápido de cada um. */
const CONTADORES: Array<{ chave: keyof ContadoresFila; label: string; filtro: Partial<Filtros> }> = [
  { chave: 'aguardando_analise', label: 'Aguardando análise', filtro: { situacao: 'AGUARDANDO_ANALISE' } },
  { chave: 'em_reanalise', label: 'Em reanálise', filtro: { situacao: 'EM_REANALISE' } },
  { chave: 'aguardando_correcao_oe', label: 'Aguardando correção no OE', filtro: { situacao: 'AGUARDANDO_CORRECAO_OE' } },
  { chave: 'conflito_versao', label: 'Conflito de versão', filtro: { situacao: 'CONFLITO_VERSAO' } },
  { chave: 'atrasadas', label: 'Atrasadas', filtro: { somente_atrasadas: true } },
  { chave: 'falha_entrega', label: 'Falha na entrega da resposta', filtro: { situacao: 'todas', indicador: 'FALHA_ENTREGA' } },
];

interface Filtros {
  /** Busca única: Nº da solicitação, Contrato, loja, ciclo (código ou ID no OE), número de série e Projeto. */
  busca: string;
  situacao: string;
  tipo: string;
  indicador: string;
  projeto_id: string;
  aberta_de: string;
  aberta_ate: string;
  somente_atrasadas: boolean;
}

const FILTROS_VAZIOS: Filtros = {
  busca: '', situacao: '', tipo: '', indicador: '', projeto_id: '', aberta_de: '', aberta_ate: '', somente_atrasadas: false,
};

/** Os campos de texto que eram filtros separados e passaram para a busca única (filtros salvos e links antigos). */
const CAMPOS_TEXTO_ANTIGOS = ['numero', 'ciclo', 'numero_serie', 'contrato', 'loja'] as const;
const textoAntigo = (params: URLSearchParams) =>
  CAMPOS_TEXTO_ANTIGOS.map(c => params.get(c)?.trim()).find(Boolean) ?? '';

/** Filtros salvos: a query (sem página nem modo). */
function queryDosFiltros(f: Filtros): string {
  const params = new URLSearchParams();
  for (const [chave, valor] of Object.entries(f)) {
    if (valor === '' || valor === false) continue;
    params.set(chave, valor === true ? '1' : String(valor));
  }
  return params.toString();
}

function filtrosDaQuery(query: string, base: Filtros): Filtros {
  const params = new URLSearchParams(query);
  const next: Filtros = { ...FILTROS_VAZIOS, projeto_id: base.projeto_id };
  (Object.keys(FILTROS_VAZIOS) as Array<keyof Filtros>).forEach(chave => {
    const valor = params.get(chave);
    if (valor === null) return;
    if (chave === 'somente_atrasadas') next.somente_atrasadas = valor === '1' || valor === 'true';
    else (next as unknown as Record<string, string>)[chave] = valor;
  });
  // Filtro salvo antes da busca única (Contrato, Loja, Ciclo, Número de série ou Nº em campos separados): o texto vai para a busca.
  if (!next.busca) next.busca = textoAntigo(params);
  return next;
}

const lojaTexto = (s: SolicitacaoOe) => [s.loja_codigo_terceiros, s.loja_nome].filter(Boolean).join(' — ') || '—';

const SituacaoCelula: React.FC<{ s: SolicitacaoOe }> = ({ s }) => (
  <div className="flex flex-wrap items-center gap-1">
    <Badge tone={SITUACAO_TONE[s.situacao] ?? 'neutral'}>{SITUACAO_LABELS[s.situacao] ?? s.situacao_rotulo}</Badge>
    {s.indicadores.map(i => (
      <Badge key={i.codigo} tone={INDICADOR_TONE[i.codigo] ?? 'neutral'}>{INDICADOR_LABELS[i.codigo] ?? i.rotulo}</Badge>
    ))}
    {s.resposta_situacao && s.resposta_situacao !== 'FALHA_ENTREGA' && (
      <Badge tone="neutral">Resposta ao OE: {RESPOSTA_LABELS[s.resposta_situacao] ?? s.resposta_situacao}</Badge>
    )}
  </div>
);

export const SolicitacoesOe: React.FC = () => {
  const { activeBU, activeProject } = useAuth();
  const perm = useModulePermission('solicitacoes_oe');
  const buId = activeBU?.business_unit_id;
  const podeLer = perm.canRead;
  const [searchParams] = useSearchParams();

  const [modo, setModo] = useRestorableState<ModoFila>(LIST_KEY, 'modo', 'projeto');
  // O link do aviso no ciclo abre a fila num modo (ex.: "Todas" filtrada pelo Nº).
  useEffect(() => {
    const doLink = searchParams.get('modo');
    if (doLink === 'projeto' || doLink === 'ciclo' || doLink === 'todas') setModo(doLink);
  }, []); // só na abertura da tela
  // O filtro de Projeto começa no Projeto ativo (a fila segue a abrangência: ele pode ser trocado ou limpo).
  // Link direto (?numero= ou ?ciclo=, de antes da busca única) preenche a busca.
  const [filtros, setFiltros] = useState<Filtros>(() => ({
    ...FILTROS_VAZIOS,
    projeto_id: activeProject ? String(activeProject.id) : '',
    situacao: searchParams.get('situacao') ?? '',
    busca: searchParams.get('busca') ?? textoAntigo(searchParams),
    somente_atrasadas: searchParams.get('somente_atrasadas') === '1',
  }));
  const busca = useDebouncedValue(filtros.busca.trim(), 400);
  const [page, setPage] = useState(1);
  const [fila, setFila] = useState<FilaSolicitacoesOe | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [fechados, setFechados] = useState<Record<string, boolean>>({});
  const [projetos, setProjetos] = useState<SearchableSelectOption[]>([]);
  const [loadingProjetos, setLoadingProjetos] = useState(false);

  const alterar = (parcial: Partial<Filtros>) => {
    setFiltros(f => ({ ...f, ...parcial }));
    setPage(1);
  };

  // Projetos da abrangência (a lista de Projetos segue a abrangência); o Projeto ativo entra mesmo se a lista não o trouxer.
  useEffect(() => {
    if (!buId || !podeLer) return;
    let cancelled = false;
    setLoadingProjetos(true);
    Promise.resolve()
      .then(() => projetosService.list({ pageSize: 200 }))
      .then(res => {
        if (cancelled) return;
        const opts: SearchableSelectOption[] = (res?.data?.data?.data ?? [])
          .map((p: Projeto) => ({ value: String(p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }));
        if (activeProject && !opts.some(o => o.value === String(activeProject.id))) {
          opts.unshift({ value: String(activeProject.id), label: `${activeProject.codigo} — ${activeProject.nome}` });
        }
        setProjetos(opts);
      })
      .catch(() => {
        if (!cancelled) setProjetos(activeProject ? [{ value: String(activeProject.id), label: `${activeProject.codigo} — ${activeProject.nome}` }] : []);
      })
      .finally(() => { if (!cancelled) setLoadingProjetos(false); });
    return () => { cancelled = true; };
  }, [buId, podeLer, activeProject]);

  const consulta: FiltrosFila = useMemo(() => ({
    modo,
    situacao: filtros.situacao || undefined,
    tipo: filtros.tipo || undefined,
    indicador: filtros.indicador || undefined,
    projeto_id: filtros.projeto_id || undefined,
    busca: busca || undefined,
    aberta_de: filtros.aberta_de || undefined,
    aberta_ate: filtros.aberta_ate || undefined,
    somente_atrasadas: filtros.somente_atrasadas || undefined,
    ...(modo === 'todas' ? { page, pageSize: PAGE_SIZE } : {}),
  }), [modo, filtros.situacao, filtros.tipo, filtros.indicador, filtros.projeto_id, filtros.aberta_de, filtros.aberta_ate,
    filtros.somente_atrasadas, busca, page]);

  const carregar = useCallback(async () => {
    if (!buId || !podeLer) return;
    setLoading(true);
    setError(null);
    try {
      const res = await solicitacoesOeService.list(consulta);
      setFila(res.data?.data ?? null);
    } catch {
      setError('Verifique sua conexão e tente novamente.');
    } finally {
      setLoading(false);
    }
  }, [buId, podeLer, consulta]);

  useEffect(() => { void carregar(); }, [carregar]);

  const savedQuery = queryDosFiltros({ ...filtros, busca: filtros.busca.trim() });
  // "Mais filtros": Tipo, Indicador, Projeto, Período de abertura e Somente atrasadas (a busca e a Situação ficam à vista).
  const moreCount = [filtros.tipo, filtros.indicador, filtros.projeto_id, filtros.aberta_de || filtros.aberta_ate, filtros.somente_atrasadas]
    .filter(Boolean).length;
  const hasFilters = !!(filtros.busca.trim() || filtros.situacao || moreCount > 0);
  const limparFiltros = () => alterar({ ...FILTROS_VAZIOS });
  const aplicarFiltroSalvo = useCallback((query: string) => {
    setFiltros(f => filtrosDaQuery(query, f));
    setPage(1);
  }, []);

  const columns = useMemo<DataTableColumn<SolicitacaoOe>[]>(() => [
    {
      id: 'numero', header: 'Nº / versão',
      // Bloco B14: o Nº abre a análise da solicitação (ABI-03).
      cell: s => (
        <span className="font-mono text-sm">
          <Link to={`/solicitacoes-oe/${s.id}`} className="text-primary underline-offset-2 hover:underline"
            aria-label={`Analisar a solicitação nº ${s.numero_solicitacao}`}>{s.numero_solicitacao}</Link>
          {' '}<span className="text-slate-600">· v{s.versao}</span>
        </span>
      ),
    },
    { id: 'tipo', header: 'Tipo', cell: s => TIPO_LABELS[s.tipo_operacao] ?? s.tipo_rotulo },
    {
      id: 'ativo', header: 'Ativo',
      cell: s => s.numero_serie
        ? (s.ativo_id
          ? <Link to={`/ativos/${s.ativo_id}/dossie`} className="font-mono text-primary underline-offset-2 hover:underline">{s.numero_serie}</Link>
          : <span className="font-mono">{s.numero_serie}</span>)
        : '—',
    },
    {
      id: 'ciclo', header: 'Ciclo',
      cell: s => (
        <span>
          {s.ciclo_codigo && <span className="block font-mono text-sm">{s.ciclo_codigo}</span>}
          {s.id_ciclo_oe && <span className="block text-xs text-slate-600">OE: {s.id_ciclo_oe}</span>}
          {!s.ciclo_codigo && !s.id_ciclo_oe && '—'}
        </span>
      ),
    },
    {
      id: 'projeto', header: 'Projeto / Contrato',
      cell: s => (
        <span>
          {s.projeto_codigo ?? '—'}
          {s.numero_contrato && <span className="block text-xs text-slate-600">{s.numero_contrato}</span>}
        </span>
      ),
    },
    { id: 'loja', header: 'Loja', cell: s => lojaTexto(s) },
    { id: 'aberta_em', header: 'Aberta em', cell: s => formatDateTime(s.aberta_em) },
    {
      id: 'idade', header: 'Idade', numeric: true, align: 'right',
      cell: s => s.atrasada
        ? <Badge tone="danger">{s.idade_dias} {s.idade_dias === 1 ? 'dia' : 'dias'}</Badge>
        : <span>{s.idade_dias} {s.idade_dias === 1 ? 'dia' : 'dias'}</span>,
    },
    { id: 'responsavel', header: 'Responsável no OE', cell: s => s.responsavel_oe_nome },
    { id: 'situacao', header: 'Situação', cell: s => <SituacaoCelula s={s} /> },
    {
      id: 'decidida', header: 'Decidida por / em',
      cell: s => (s.decidida_em ? <span>{s.decidida_por_nome ?? '—'}<span className="block text-xs text-slate-600">{formatDateTime(s.decidida_em)}</span></span> : '—'),
    },
  ], []);

  const header = (
    <PageHeader
      title="Solicitações do OE"
      description={activeProject
        ? 'Solicitações de Conciliação vindas do Novo OE. O filtro de Projeto começa no Projeto ativo; limpe-o para ver toda a sua abrangência.'
        : 'Solicitações de Conciliação vindas do Novo OE, nos Projetos da sua abrangência. A alteração só passa a valer na Base Instalada depois de confirmada.'}
    />
  );

  if (!buId) {
    return (
      <div className="space-y-6">
        {header}
        <EmptyState title="Nenhuma empresa ativa" description="Selecione a empresa em “Trocar empresa ou Projeto” para ver as Solicitações do OE." />
      </div>
    );
  }

  if (!podeLer) {
    return (
      <div className="space-y-6">
        {header}
        <EmptyState title="Sem acesso" description="Você não tem permissão para consultar as Solicitações do OE." />
      </div>
    );
  }

  const contadores = fila?.contadores;
  const contadorAtivo = (filtro: Partial<Filtros>) =>
    Object.entries(filtro).every(([chave, valor]) => filtros[chave as keyof Filtros] === valor);
  const aplicarContador = (filtro: Partial<Filtros>) =>
    alterar({ situacao: '', indicador: '', somente_atrasadas: false, ...filtro });

  const vazio = (
    <EmptyState
      compact
      icon={<Inbox className="h-6 w-6" />}
      title="Nenhuma solicitação do OE com estes filtros."
      description={filtros.projeto_id ? 'Limpe o filtro de Projeto para ver os outros Projetos da sua abrangência.' : undefined}
    />
  );

  const tabela = (itens: SolicitacaoOe[], caption: string, tableKey?: string) => (
    <DataTable
      caption={caption}
      data={itens}
      columns={columns}
      getRowId={s => String(s.id)}
      loading={loading && !fila}
      busy={loading && !!fila}
      emptyState={vazio}
      tableKey={tableKey}
    />
  );

  const grupo = (g: GrupoFila) => {
    const aberto = !fechados[g.chave];
    const id = `grupo-${g.chave.replace(/[^a-zA-Z0-9_-]/g, '-')}`;
    return (
      <section key={g.chave} className="rounded-xl border border-slate-200 bg-white" aria-labelledby={`${id}-titulo`}>
        <h2 id={`${id}-titulo`} className="m-0">
          <button
            type="button"
            className="flex w-full flex-wrap items-center gap-2 px-4 py-3 text-left"
            aria-expanded={aberto}
            aria-controls={id}
            onClick={() => setFechados(f => ({ ...f, [g.chave]: aberto }))}
          >
            {aberto ? <ChevronDown className="h-4 w-4 text-slate-600" aria-hidden="true" /> : <ChevronRight className="h-4 w-4 text-slate-600" aria-hidden="true" />}
            <span className="font-semibold text-slate-900">{g.titulo}</span>
            {g.subtitulo && <span className="text-sm text-slate-600">{g.subtitulo}</span>}
            <span className="ml-auto flex flex-wrap gap-1 text-sm font-normal">
              <Badge tone="info">Aguardando análise: {g.contadores.aguardando_analise}</Badge>
              <Badge tone="warning">Em reanálise: {g.contadores.em_reanalise}</Badge>
              <Badge tone={g.contadores.atrasadas > 0 ? 'danger' : 'neutral'}>Atrasadas: {g.contadores.atrasadas}</Badge>
            </span>
          </button>
        </h2>
        {aberto && <div id={id} className="border-t border-slate-200">{tabela(g.itens, `Solicitações do grupo ${g.titulo}`)}</div>}
      </section>
    );
  };

  const totalPages = Math.max(1, Math.ceil((fila?.total ?? 0) / PAGE_SIZE));

  return (
    <div className="space-y-4">
      {header}

      {/* Contadores (filtros rápidos) */}
      <ul className="grid grid-cols-2 gap-2 sm:grid-cols-3 xl:grid-cols-6" aria-label="Contadores das Solicitações do OE">
        {CONTADORES.map(c => (
          <li key={c.chave}>
            <button
              type="button"
              aria-pressed={contadorAtivo(c.filtro)}
              onClick={() => aplicarContador(c.filtro)}
              className="flex w-full flex-col items-start rounded-lg border border-slate-200 bg-white px-3 py-2 text-left transition-colors hover:border-slate-400 aria-pressed:border-primary aria-pressed:bg-slate-50"
            >
              <span className="text-xs font-medium text-slate-600">{c.label}</span>
              <span className="text-xl font-semibold tabular-nums text-slate-900">{contadores ? contadores[c.chave] : '—'}</span>
            </button>
          </li>
        ))}
      </ul>

      {/* Modo da fila */}
      <div role="group" aria-label="Organização da fila" className="flex flex-wrap gap-2">
        {MODOS.map(m => (
          <Button key={m.value} size="sm" variant={modo === m.value ? 'primary' : 'secondary'} aria-pressed={modo === m.value}
            onClick={() => { setModo(m.value); setPage(1); }}>
            {m.label}
          </Button>
        ))}
      </div>

      {/* Filtros: busca única + Situação; o resto em "Mais filtros" (padrão global de filtros). */}
      <FilterBar
        restoreKey={LIST_KEY}
        search={{
          label: 'Buscar solicitações',
          value: filtros.busca,
          onChange: v => alterar({ busca: v }),
          placeholder: 'Nº da solicitação, Contrato, loja, ciclo, número de série ou Projeto...',
        }}
        primary={(
          <Field label="Situação">
            <Select value={filtros.situacao} onChange={e => alterar({ situacao: e.target.value })}
              options={[{ value: '', label: 'Em aberto (padrão)' }, { value: 'todas', label: 'Todas as situações' },
                ...Object.entries(SITUACAO_LABELS).map(([value, label]) => ({ value, label }))]} />
          </Field>
        )}
        moreCount={moreCount}
        hasFilters={hasFilters}
        onClear={limparFiltros}
        actions={(
          <>
            <SavedFiltersControl screenKey={LIST_KEY} currentQuery={savedQuery} onApply={aplicarFiltroSalvo} />
            <ExportButton url="/v1/solicitacoes-oe/export" params={paramsDaFila({ ...consulta, modo: undefined, page: undefined, pageSize: undefined })}
              fileName="solicitacoes-oe.csv" label="Exportar CSV" />
          </>
        )}
      >
        <Field label="Tipo">
          <Select value={filtros.tipo} onChange={e => alterar({ tipo: e.target.value })} placeholder="Todos os tipos"
            options={Object.entries(TIPO_LABELS).map(([value, label]) => ({ value, label }))} />
        </Field>
        <Field label="Indicador">
          <Select value={filtros.indicador} onChange={e => alterar({ indicador: e.target.value })} placeholder="Todos os indicadores"
            options={Object.entries(INDICADOR_LABELS).map(([value, label]) => ({ value, label }))} />
        </Field>
        <Field label="Projeto" description={activeProject ? 'Começa no Projeto ativo; a fila segue a sua abrangência.' : undefined}>
          <SearchableSelect
            options={projetos}
            value={filtros.projeto_id}
            onChange={v => alterar({ projeto_id: v })}
            placeholder="Todos os Projetos"
            emptyLabel="Todos os Projetos"
            loading={loadingProjetos}
          />
        </Field>
        <label className="flex items-center gap-2 self-end pb-3 text-sm text-slate-800">
          <input type="checkbox" className="h-4 w-4" checked={filtros.somente_atrasadas}
            onChange={e => alterar({ somente_atrasadas: e.target.checked })} />
          Somente atrasadas
        </label>
        <div className="sm:col-span-2">
          <DateRangeFilter
            legend="Período de abertura"
            value={{ from: filtros.aberta_de, to: filtros.aberta_ate }}
            onChange={(r: DateRange) => alterar({ aberta_de: r.from, aberta_ate: r.to })}
          />
        </div>
      </FilterBar>

      <p className="text-sm text-slate-600" aria-live="polite">
        {fila ? `${fila.total} solicitaç${fila.total === 1 ? 'ão' : 'ões'}` : ''}
      </p>

      {error ? (
        <ErrorState title="Não foi possível carregar as Solicitações do OE." description={error} onRetry={() => void carregar()} retrying={loading} />
      ) : modo === 'todas' ? (
        <>
          {tabela(fila?.itens ?? [], 'Solicitações do OE', LIST_KEY)}
          <Pagination page={page} totalPages={totalPages} total={fila?.total ?? 0} pageSize={PAGE_SIZE} onPageChange={setPage}
            itemLabel={{ singular: 'solicitação', plural: 'solicitações' }} />
        </>
      ) : (
        <div className="space-y-3">
          {fila?.limite_atingido && (
            <p role="status" className="rounded-lg border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-900">
              Mostrando as {fila.page_size} primeiras solicitações. Use os filtros ou o modo “Todas” para ver as demais.
            </p>
          )}
          {fila && fila.grupos.length === 0 && !loading ? vazio : fila?.grupos.map(grupo)}
          {!fila && loading && tabela([], 'Solicitações do OE')}
        </div>
      )}
    </div>
  );
};

export default SolicitacoesOe;
