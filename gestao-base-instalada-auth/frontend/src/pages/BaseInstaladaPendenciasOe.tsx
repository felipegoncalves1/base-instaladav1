import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { TriangleAlert } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { AppDrawer } from '../components/AppDrawer';
import { SearchableSelect, type SearchableSelectOption } from '../components/SearchableSelect';
import { ConferenciaOePanel } from '../components/baseInstalada/ConferenciaOePanel';
import { useModulePermission } from '../components/baseInstalada/shared';
import {
  Badge, DataTable, DialogCancelButton, EmptyState, ErrorState, Field, PageHeader, Pagination, StatusBadge, type DataTableColumn,
} from '../components/ui';
import { baseInstaladaService, type Ciclo } from '../services/baseInstaladaService';
import { projetosService, type Projeto } from '../services/projetosService';
import { lojaTexto } from '../utils/clientes';

// ─── Pendências para o OE (bloco B11, ABI-10) ────────────────────────────────
// A consulta da Base Instalada com o filtro "Com pendência para o OE" e a coluna
// com o número de pontos. Segue a abrangência do usuário, e não o Projeto ativo
// (exceção da CTX-03): o filtro de Projeto começa no Projeto ativo, quando houver,
// e pode ser trocado ou limpo. Cada linha abre o painel "Conferência para o OE".

const PAGE_SIZE = 20;

export const BaseInstaladaPendenciasOe: React.FC = () => {
  const { activeBU, activeProject } = useAuth();
  const perm = useModulePermission('base_instalada');
  const buId = activeBU?.business_unit_id;
  const podeLer = perm.canRead;

  const [projetoId, setProjetoId] = useState(activeProject ? String(activeProject.id) : '');
  const [projetos, setProjetos] = useState<SearchableSelectOption[]>([]);
  const [loadingProjetos, setLoadingProjetos] = useState(false);
  const [itens, setItens] = useState<Ciclo[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [painel, setPainel] = useState<Ciclo | null>(null);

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
      .catch(() => { if (!cancelled) setProjetos(activeProject ? [{ value: String(activeProject.id), label: `${activeProject.codigo} — ${activeProject.nome}` }] : []); })
      .finally(() => { if (!cancelled) setLoadingProjetos(false); });
    return () => { cancelled = true; };
  }, [buId, podeLer, activeProject]);

  const carregar = useCallback(async () => {
    if (!buId || !podeLer) return;
    setLoading(true);
    setError(null);
    try {
      const res = await baseInstaladaService.list({
        pendencia_oe: true, projeto_id: projetoId ? Number(projetoId) : undefined, page, pageSize: PAGE_SIZE,
      });
      const data = (res.data as any)?.data;
      setItens(data?.data ?? []);
      setTotal(data?.total ?? 0);
    } catch {
      setError('Verifique sua conexão e tente novamente.');
    } finally {
      setLoading(false);
    }
  }, [buId, podeLer, projetoId, page]);

  useEffect(() => { void carregar(); }, [carregar]);

  const columns = useMemo<DataTableColumn<Ciclo>[]>(() => [
    { id: 'ciclo_codigo', header: 'Ciclo', cell: c => <span className="font-mono text-sm">{c.ciclo_codigo}</span> },
    {
      id: 'ativo', header: 'Ativo',
      cell: c => (
        <span>
          {c.ativo_descricao ?? '—'}
          {c.numero_serie && <span className="block text-xs text-slate-600">SN: {c.numero_serie}</span>}
        </span>
      ),
    },
    { id: 'projeto', header: 'Projeto', cell: c => c.codigo_projeto ?? '—' },
    {
      id: 'loja', header: 'Loja',
      cell: c => lojaTexto({ codigo_terceiros: c.cliente_codigo_terceiros, nome_fantasia: c.cliente_nome_fantasia, razao_social: c.cliente_razao_social ?? '' })
        || '—',
    },
    { id: 'status', header: 'Status', cell: c => <StatusBadge domain="ciclo" status={c.status} /> },
    {
      id: 'pendencias_oe', header: 'Pontos', numeric: true, align: 'right',
      cell: c => <Badge tone="warning">{c.pendencias_oe ?? 0}</Badge>,
    },
  ], []);

  const header = (
    <PageHeader
      title="Pendências para o OE"
      description={activeProject
        ? 'Ciclos com pontos que deixariam o ciclo inconsistente no Novo OE. O filtro começa no Projeto ativo; limpe-o para ver toda a sua abrangência.'
        : 'Ciclos com pontos que deixariam o ciclo inconsistente no Novo OE, nos Projetos da sua abrangência.'}
      back={{ to: '/base-instalada/geral', label: 'Voltar para a visão geral' }}
    />
  );

  if (!buId) {
    return (
      <div className="space-y-6">
        {header}
        <EmptyState title="Nenhuma empresa ativa" description="Selecione a empresa em “Trocar empresa ou Projeto” para acessar a Base Instalada." />
      </div>
    );
  }

  if (!perm.canRead) {
    return (
      <div className="space-y-6">
        {header}
        <EmptyState title="Sem acesso" description="Você não tem permissão para consultar a Base Instalada." />
      </div>
    );
  }

  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));

  return (
    <div className="space-y-4">
      {header}
      <div className="flex flex-wrap items-end gap-3">
        <Field label="Projeto" className="w-full max-w-md"
          description={activeProject ? 'Começa no Projeto ativo; o filtro de pendência segue a sua abrangência.' : undefined}>
          <SearchableSelect
            options={projetos}
            value={projetoId}
            onChange={v => { setProjetoId(v); setPage(1); }}
            placeholder="Todos os Projetos da abrangência"
            emptyLabel="Todos os Projetos da abrangência"
            loading={loadingProjetos}
          />
        </Field>
        <p className="pb-2 text-sm text-slate-600" aria-live="polite">
          {total} ciclo{total !== 1 ? 's' : ''} com pendência para o OE
        </p>
      </div>

      {error ? (
        <ErrorState title="Não foi possível carregar as pendências." description={error} onRetry={() => void carregar()} retrying={loading} />
      ) : (
        <DataTable
          caption="Ciclos com pendência para o OE"
          data={itens}
          columns={columns}
          getRowId={c => String(c.id)}
          onRowClick={c => setPainel(c)}
          rowLabel={c => `Ver as pendências para o OE do ciclo ${c.ciclo_codigo}`}
          loading={loading && itens.length === 0}
          busy={loading && itens.length > 0}
          emptyState={(
            <EmptyState
              compact
              icon={<TriangleAlert className="h-6 w-6" />}
              title="Nenhum ciclo com pendência para o OE."
              description={projetoId ? 'Limpe o filtro de Projeto para ver os outros Projetos da sua abrangência.' : 'Os ciclos estão consistentes para o OE.'}
            />
          )}
        />
      )}
      <Pagination page={page} totalPages={totalPages} total={total} pageSize={PAGE_SIZE} onPageChange={setPage}
        itemLabel={{ singular: 'ciclo', plural: 'ciclos' }} />

      <AppDrawer
        open={painel !== null}
        onClose={() => setPainel(null)}
        title={painel ? `Conferência para o OE — ${painel.ciclo_codigo}` : 'Conferência para o OE'}
        description="Os pontos que deixariam o ciclo inconsistente no OE, com o link para corrigir cada um."
        size="lg"
        footer={<DialogCancelButton>Fechar</DialogCancelButton>}
      >
        {painel && <ConferenciaOePanel cicloId={painel.id} headingLevel="h2" />}
      </AppDrawer>
    </div>
  );
};

export default BaseInstaladaPendenciasOe;
