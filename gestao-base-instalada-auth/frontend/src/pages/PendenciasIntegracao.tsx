import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { CheckSquare, RefreshCw, RotateCcw, XCircle } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { apiErrorMessage } from '../components/baseInstalada/shared';
import {
  Badge, Button, DataTable, DateRangeFilter, EmptyState, ErrorState, Field, FilterBar, PageHeader, Pagination, Select, Tabs, TabsContent, TabsList,
  TabsTrigger, Textarea, notify, type DataTableColumn, type DateRange,
} from '../components/ui';
import {
  pendenciasIntegracaoService,
  type AbaPendencia, type CienciaPendencia, type EntregaPendente, type EventoPendente, type FiltrosPendencias, type ImportacaoPendente,
  type ListaPendencias, type RecebimentoPendente, type ResumoPendencias,
} from '../services/pendenciasIntegracaoService';
import { webhookService } from '../services/webhookService';
import { projetosService } from '../services/projetosService';
import { notifyPendenciasIntegracaoChanged } from '../hooks/usePendenciasIntegracaoCount';
import { formatDateTime } from '../utils/format';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { useUpdateEffect } from '../hooks/useRestorableState';

// ─── Integrações › Pendências de integração (bloco B15, ABI-16) ───────────────
// O que não chegou ao OE e o que a aplicação não conseguiu processar, num só
// lugar: quatro abas (cada uma com a permissão que já existe), os contadores
// sem ciência, o resumo da integração e o registro de ciência (a observação é
// obrigatória; a ciência não reenvia nem apaga: o item sai da lista padrão e
// aparece no filtro "Com ciência"). Segue a abrangência do usuário; o filtro de
// Projeto começa no Projeto ativo e pode ser trocado ou limpo.

const ABAS: { valor: AbaPendencia; rotulo: string; modulo: string }[] = [
  { valor: 'entregas', rotulo: 'Entregas com falha', modulo: 'webhook_events' },
  { valor: 'eventos', rotulo: 'Eventos com erro', modulo: 'eventos_dominio' },
  { valor: 'importacoes', rotulo: 'Importações com erro', modulo: 'integracoes' },
  { valor: 'recebimentos', rotulo: 'Solicitações do OE recusadas no recebimento', modulo: 'integracoes' },
];

type Linha = EntregaPendente | EventoPendente | ImportacaoPendente | RecebimentoPendente;

const Ciencia: React.FC<{ c: CienciaPendencia | null }> = ({ c }) =>
  c ? <span className="text-xs text-slate-700">Ciência: {c.observacao} · {c.usuario ?? '—'} em {formatDateTime(c.em)}</span> : null;

export const PendenciasIntegracao: React.FC = () => {
  const { permissions, activeProject, isGlobalAdmin } = useAuth();
  const pode = useCallback((modulo: string) => isGlobalAdmin
    || (Array.isArray(permissions) ? permissions : []).some((p: { module_name: string; can_read: boolean }) => p.module_name === modulo && p.can_read),
  [permissions, isGlobalAdmin]);
  const abas = useMemo(() => ABAS.filter(a => pode(a.modulo)), [pode]);
  const [aba, setAba] = useState<AbaPendencia | null>(abas[0]?.valor ?? null);
  const [resumo, setResumo] = useState<ResumoPendencias | null>(null);
  const [filtros, setFiltros] = useState<FiltrosPendencias>({ projeto_id: activeProject?.id });
  const [buscaTexto, setBuscaTexto] = useState('');
  const busca = useDebouncedValue(buscaTexto.trim());
  const [page, setPage] = useState(1);
  const [lista, setLista] = useState<ListaPendencias<Linha> | null>(null);
  const [loading, setLoading] = useState(false);
  const [erro, setErro] = useState<string | null>(null);
  const [projetos, setProjetos] = useState<{ value: string; label: string }[]>([]);
  const [ciencia, setCiencia] = useState<{ aba: Exclude<AbaPendencia, 'importacoes'>; id: number } | null>(null);

  const carregarResumo = useCallback(async () => {
    if (abas.length === 0) return;
    try {
      const res = await pendenciasIntegracaoService.resumo();
      setResumo(res.data.data);
    } catch {
      setResumo(null);
    }
  }, [abas.length]);

  const carregar = useCallback(async () => {
    if (!aba) return;
    setLoading(true);
    setErro(null);
    try {
      const f = { ...filtros, busca: busca || undefined, page, pageSize: 25 };
      const res = aba === 'entregas' ? await pendenciasIntegracaoService.entregas(f)
        : aba === 'eventos' ? await pendenciasIntegracaoService.eventos(f)
          : aba === 'importacoes' ? await pendenciasIntegracaoService.importacoes(f)
            : await pendenciasIntegracaoService.recebimentos(f);
      setLista(res.data.data as ListaPendencias<Linha>);
    } catch (err) {
      setErro(apiErrorMessage(err, 'Não foi possível carregar as pendências.'));
    } finally {
      setLoading(false);
    }
  }, [aba, filtros, busca, page]);

  useEffect(() => { void carregarResumo(); }, [carregarResumo]);
  useUpdateEffect(() => { setPage(1); }, [busca]);
  useEffect(() => { void carregar(); }, [carregar]);

  // Projetos da abrangência para o filtro (o Projeto ativo entra mesmo se a lista não o trouxer).
  useEffect(() => {
    if (abas.length === 0) return;
    let cancelado = false;
    Promise.resolve()
      .then(() => projetosService.list({ pageSize: 200 }))
      .then(res => {
        if (cancelado) return;
        const opts = (res?.data?.data?.data ?? []).map((p: { id: number; codigo_projeto: string; nome_projeto: string }) =>
          ({ value: String(p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }));
        if (activeProject && !opts.some((o: { value: string }) => o.value === String(activeProject.id))) {
          opts.unshift({ value: String(activeProject.id), label: `${activeProject.codigo} — ${activeProject.nome}` });
        }
        setProjetos(opts);
      })
      .catch(() => { if (!cancelado) setProjetos([]); });
    return () => { cancelado = true; };
  }, [abas.length, activeProject]);

  const filtrar = (parcial: Partial<FiltrosPendencias>) => {
    setFiltros(f => ({ ...f, ...parcial }));
    setPage(1);
  };

  // Busca única + Projeto à vista; o período e "Com ciência" em "Mais filtros" (padrão global de filtros).
  const moreCount = [filtros.de || filtros.ate, filtros.com_ciencia].filter(Boolean).length;
  const hasFilters = !!(buscaTexto.trim() || filtros.projeto_id || moreCount > 0);
  const limparFiltros = () => {
    setBuscaTexto('');
    setFiltros({});
    setPage(1);
  };

  const depoisDeAgir = () => {
    void carregar();
    void carregarResumo();
    notifyPendenciasIntegracaoChanged();
  };

  const reenviar = async (id: number) => {
    try {
      await webhookService.retryDelivery(id);
      notify.success('Entrega reenviada: voltou à fila de envio.');
      depoisDeAgir();
    } catch (err) {
      notify.error(apiErrorMessage(err, 'Não foi possível reenviar a entrega.'));
    }
  };

  const cancelar = async (id: number) => {
    try {
      await webhookService.cancelDelivery(id);
      notify.success('Entrega cancelada.');
      depoisDeAgir();
    } catch (err) {
      notify.error(apiErrorMessage(err, 'Não foi possível cancelar a entrega.'));
    }
  };

  const contador = (valor: AbaPendencia): number | undefined => {
    const c = resumo?.contadores;
    const n = valor === 'entregas' ? c?.entregas : valor === 'eventos' ? c?.eventos : valor === 'importacoes' ? c?.importacoes : c?.recebimentos;
    return n ?? undefined;
  };

  const botaoCiencia = (abaDaLinha: Exclude<AbaPendencia, 'importacoes'>, linha: { id: number; ciencia: CienciaPendencia | null }, podeAgir: boolean) =>
    podeAgir && !linha.ciencia ? (
      <Button size="sm" variant="secondary" leftIcon={<CheckSquare className="h-3.5 w-3.5" aria-hidden="true" />}
        onClick={() => setCiencia({ aba: abaDaLinha, id: linha.id })} aria-label={`Registrar ciência do item ${linha.id}`}>
        Registrar ciência
      </Button>
    ) : null;

  const colunas: Record<AbaPendencia, DataTableColumn<Linha>[]> = {
    entregas: [
      { id: 'evento', header: 'Evento', cell: r => {
        const e = r as EntregaPendente;
        return <span><span className="font-mono text-xs">{e.event_type}</span>{e.numero_solicitacao && <span className="block text-xs text-slate-600">Solicitação nº {e.numero_solicitacao}</span>}</span>;
      } },
      { id: 'ciclo', header: 'Ciclo / Projeto', cell: r => {
        const e = r as EntregaPendente;
        return <span>{e.ciclo_codigo ?? '—'}{e.projeto_codigo && <span className="block text-xs text-slate-600">{e.projeto_codigo}</span>}</span>;
      } },
      { id: 'tentativas', header: 'Tentativas', numeric: true, cell: r => (r as EntregaPendente).tentativas },
      { id: 'erro', header: 'Último erro', cell: r => {
        const e = r as EntregaPendente;
        return <span>{e.ultimo_erro ?? '—'}<Badge tone="danger" className="ml-2">{e.status === 'DEAD_LETTER' ? 'Esgotada' : 'Falha'}</Badge><Ciencia c={e.ciencia} /></span>;
      } },
      { id: 'datas', header: 'Criada / atualizada', cell: r => {
        const e = r as EntregaPendente;
        return <span className="text-xs">{formatDateTime(e.criada_em)}<span className="block">{formatDateTime(e.atualizada_em)}</span></span>;
      } },
      { id: 'acoes', header: 'Ações', actions: true, cell: r => {
        const e = r as EntregaPendente;
        return resumo?.pode_agir_entregas ? (
          <div className="flex flex-wrap justify-end gap-1">
            <Button size="sm" variant="secondary" leftIcon={<RotateCcw className="h-3.5 w-3.5" aria-hidden="true" />} onClick={() => void reenviar(e.id)}
              aria-label={`Reenviar a entrega ${e.id}`}>Reenviar</Button>
            <Button size="sm" variant="secondary" leftIcon={<XCircle className="h-3.5 w-3.5" aria-hidden="true" />} onClick={() => void cancelar(e.id)}
              aria-label={`Cancelar a entrega ${e.id}`}>Cancelar</Button>
            {botaoCiencia('entregas', e, true)}
          </div>
        ) : null;
      } },
    ],
    eventos: [
      { id: 'tipo', header: 'Tipo', cell: r => <span className="font-mono text-xs">{(r as EventoPendente).event_type}</span> },
      { id: 'agregado', header: 'Agregado', cell: r => {
        const e = r as EventoPendente;
        return <span>{e.ciclo_codigo ?? `${e.aggregate_type} ${e.aggregate_id ?? ''}`}{e.projeto_codigo && <span className="block text-xs text-slate-600">{e.projeto_codigo}</span>}</span>;
      } },
      { id: 'mensagem', header: 'Mensagem', cell: r => {
        const e = r as EventoPendente;
        return <span>{e.mensagem ?? '—'}<Badge tone={e.status === 'ERROR' ? 'danger' : 'neutral'} className="ml-2">{e.status === 'ERROR' ? 'Erro' : 'Ignorado'}</Badge><Ciencia c={e.ciencia} /></span>;
      } },
      { id: 'data', header: 'Data', cell: r => formatDateTime((r as EventoPendente).ocorrido_em) },
      { id: 'acoes', header: 'Ações', actions: true, cell: r => botaoCiencia('eventos', r as EventoPendente, !!resumo?.pode_ciencia_eventos) },
    ],
    importacoes: [
      { id: 'importacao', header: 'Importação', cell: r => {
        const i = r as ImportacaoPendente;
        return <span>#{i.importacao_id}{i.importacao_externa && <span className="block text-xs text-slate-600">{i.importacao_externa}</span>}</span>;
      } },
      { id: 'item', header: 'Item', cell: r => {
        const i = r as ImportacaoPendente;
        return <span>{i.item_externo ?? `#${i.id}`}{i.part_number && <span className="block text-xs text-slate-600">{i.part_number}</span>}</span>;
      } },
      { id: 'mensagem', header: 'Mensagem', cell: r => (r as ImportacaoPendente).mensagem ?? '—' },
      { id: 'data', header: 'Data', cell: r => formatDateTime((r as ImportacaoPendente).atualizado_em) },
      { id: 'acoes', header: 'Ações', actions: true, cell: r => (
        <Link to={`/integracoes/escopo-contratado?importacao=${(r as ImportacaoPendente).importacao_id}`} className="text-sm text-primary underline-offset-2 hover:underline">
          Abrir a importação para reparar
        </Link>
      ) },
    ],
    recebimentos: [
      { id: 'numero', header: 'Nº / versão', cell: r => {
        const s = r as RecebimentoPendente;
        return <span className="font-mono">{s.numero_solicitacao ?? '—'}{s.versao ? ` · v${s.versao}` : ''}</span>;
      } },
      { id: 'motivo', header: 'Motivo', cell: r => {
        const s = r as RecebimentoPendente;
        return <span>{s.motivo ?? '—'}<Ciencia c={s.ciencia} /></span>;
      } },
      { id: 'data', header: 'Data', cell: r => formatDateTime((r as RecebimentoPendente).recebida_em) },
      { id: 'acoes', header: 'Ações', actions: true, cell: r => botaoCiencia('recebimentos', r as RecebimentoPendente, !!resumo?.pode_ciencia_recebimentos) },
    ],
  };

  const header = (
    <PageHeader title="Pendências de integração" description="O que não chegou ao OE e o que a aplicação não conseguiu processar, para tratar cada falha."
      actions={aba && <Button variant="secondary" leftIcon={<RefreshCw className="h-4 w-4" aria-hidden="true" />} onClick={depoisDeAgir} loading={loading}>Atualizar</Button>} />
  );

  if (abas.length === 0 || !aba) {
    return <div className="space-y-6">{header}<EmptyState title="Sem acesso" description="Você não tem permissão para consultar as pendências de integração." /></div>;
  }

  return (
    <div className="space-y-4">
      {header}

      {resumo && (
        <section aria-label="Resumo da integração" className="grid grid-cols-1 gap-3 rounded-xl border border-slate-200 bg-white p-4 sm:grid-cols-3">
          <div>
            <p className="text-xs font-medium text-slate-600">Integração com o OE</p>
            <p className="text-sm text-slate-900">{resumo.integracao_habilitada ? 'Habilitada' : 'Desabilitada'}</p>
          </div>
          <div>
            <p className="text-xs font-medium text-slate-600">Última execução do estado diário</p>
            <p className="text-sm text-slate-900">
              {resumo.ultima_execucao_estado_diario
                ? `${resumo.ultima_execucao_estado_diario.tipo_rotulo} em ${formatDateTime(resumo.ultima_execucao_estado_diario.iniciada_em)} · ${resumo.ultima_execucao_estado_diario.situacao_rotulo}`
                : 'Nenhuma execução'}
            </p>
          </div>
          {resumo.solicitacoes_atrasadas !== null && (
            <div>
              <p className="text-xs font-medium text-slate-600">Solicitações do OE atrasadas</p>
              <p className="text-sm text-slate-900">
                <Link to="/solicitacoes-oe?somente_atrasadas=1" className="text-primary underline-offset-2 hover:underline">{resumo.solicitacoes_atrasadas}</Link>
              </p>
            </div>
          )}
        </section>
      )}

      <section aria-label="Filtros">
        <FilterBar
          search={{
            label: 'Buscar pendências',
            value: buscaTexto,
            onChange: setBuscaTexto,
            placeholder: 'Tipo ou ID do evento, Nº da solicitação, ciclo, número de série, ID externo...',
          }}
          primary={(
            <Field label="Projeto">
              {p => <Select {...p} value={filtros.projeto_id ? String(filtros.projeto_id) : ''} placeholder="Todos os Projetos"
                onChange={e => filtrar({ projeto_id: e.target.value || undefined })} options={projetos} />}
            </Field>
          )}
          moreCount={moreCount}
          hasFilters={hasFilters}
          onClear={limparFiltros}
        >
          <DateRangeFilter
            className="sm:col-span-2"
            legend="Período"
            hideLegend
            fromLabel="De"
            toLabel="Até"
            value={{ from: filtros.de ?? '', to: filtros.ate ?? '' }}
            onChange={(r: DateRange) => filtrar({ de: r.from || undefined, ate: r.to || undefined })}
          />
          <label className="flex items-center gap-2 self-end pb-3 text-sm text-slate-800 sm:col-span-2">
            <input type="checkbox" className="h-4 w-4" checked={!!filtros.com_ciencia} onChange={e => filtrar({ com_ciencia: e.target.checked || undefined })} />
            Com ciência (os itens com a ciência registrada)
          </label>
        </FilterBar>
      </section>

      <Tabs value={aba} onValueChange={v => { setAba(v as AbaPendencia); setPage(1); setLista(null); }}>
        <TabsList aria-label="Abas das pendências de integração">
          {abas.map(a => <TabsTrigger key={a.valor} value={a.valor} count={contador(a.valor)}>{a.rotulo}</TabsTrigger>)}
        </TabsList>
        {abas.map(a => (
          <TabsContent key={a.valor} value={a.valor}>
            {erro ? <ErrorState title="Não foi possível carregar as pendências." description={erro} onRetry={() => void carregar()} retrying={loading} /> : (
              <>
                <DataTable caption={a.rotulo} data={a.valor === aba ? (lista?.itens ?? []) : []} columns={colunas[a.valor]} getRowId={r => String(r.id)}
                  loading={loading && !lista} busy={loading && !!lista}
                  emptyState={<EmptyState title="Nenhuma pendência" description={filtros.com_ciencia ? 'Nenhum item com ciência nos filtros.' : 'Nada a tratar nos filtros.'} />} />
                {lista && lista.total > lista.page_size && (
                  <Pagination page={page} totalPages={Math.ceil(lista.total / lista.page_size)} total={lista.total} pageSize={lista.page_size} onPageChange={setPage} />
                )}
              </>
            )}
          </TabsContent>
        ))}
      </Tabs>

      <CienciaDialog alvo={ciencia} onFechar={() => setCiencia(null)} onFeito={() => { setCiencia(null); depoisDeAgir(); }} />
    </div>
  );
};

/** Registrar ciência: a observação é obrigatória; a aplicação registra o usuário, a data e a hora. */
const CienciaDialog: React.FC<{ alvo: { aba: Exclude<AbaPendencia, 'importacoes'>; id: number } | null; onFechar: () => void; onFeito: () => void }> = ({
  alvo, onFechar, onFeito,
}) => {
  const [observacao, setObservacao] = useState('');
  const [erro, setErro] = useState<string | null>(null);
  useEffect(() => { if (alvo) { setObservacao(''); setErro(null); } }, [alvo]);
  const registrar = () => {
    if (!alvo) return;
    if (!observacao.trim()) {
      setErro('Informe a observação da ciência.');
      return;
    }
    return pendenciasIntegracaoService.ciencia(alvo.aba, alvo.id, observacao.trim())
      .then(() => { notify.success('Ciência registrada. O item saiu da lista padrão.'); onFeito(); })
      .catch(err => setErro(apiErrorMessage(err, 'Não foi possível registrar a ciência.')));
  };
  return (
    <ConfirmDialog open={!!alvo} variant="default" title="Registrar ciência" confirmLabel="Registrar ciência"
      message="A ciência não reenvia nem apaga nada: o item sai da lista padrão e continua visível no filtro “Com ciência”."
      onConfirm={registrar} onCancel={onFechar}>
      <Field label="Observação" required error={erro ?? undefined}>
        {p => <Textarea {...p} value={observacao} onChange={e => setObservacao(e.target.value)} maxLength={1000} />}
      </Field>
    </ConfirmDialog>
  );
};

export default PendenciasIntegracao;
