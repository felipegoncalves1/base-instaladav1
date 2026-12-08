import React, { useCallback, useEffect, useState } from 'react';
import { ConfirmDialog } from '../components/ConfirmDialog';
import {
  Button, DataTable, EmptyState, ErrorState, FormAlert, PageHeader, StatusBadge, notify, type DataTableColumn,
} from '../components/ui';
import {
  catalogoConversaoService,
  type CatalogoConversaoItem,
  type CatalogoConversaoRelatorio,
} from '../services/cadastrosService';
import { toApiError } from '../services/apiError';
import { formatDateTime, pluralize } from '../utils/format';
import { GlobalAdminOnly } from './Empresas';

// ─── Conversão do catálogo atual (bloco B05 — CAT-05) ─────────────────────────
// Relatório de verificação de todas as empresas (Modelo sem Part Number ou sem
// Código de Terceiros, códigos repetidos ou acima de 60/40, nomes acima de 120 ou
// repetidos pela forma normalizada) e a execução, que só roda sem pendência: o
// Código de Terceiros do Modelo passa a ser o Código do Produto, o excluído vira
// Inativo (salvo o que continua excluído) e o banco recebe o índice único e os
// tamanhos novos. A migration já converte quando o relatório está vazio.

const CADASTRO_LABEL: Record<CatalogoConversaoItem['cadastro'], string> = {
  fabricantes: 'Fabricante',
  tecnologias: 'Tecnologia de Equipamento',
  tipos_ativo: 'Tipo de Ativo',
  modelos_ativo: 'Modelo',
};

export const ConversaoCatalogo: React.FC = () => (
  <GlobalAdminOnly title="Conversão do catálogo">
    <Conteudo />
  </GlobalAdminOnly>
);

const Conteudo: React.FC = () => {
  const [relatorio, setRelatorio] = useState<CatalogoConversaoRelatorio | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [confirmOpen, setConfirmOpen] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await catalogoConversaoService.relatorio();
      setRelatorio(res.data.data);
    } catch (err) {
      setError(toApiError(err, 'Não foi possível carregar o relatório.').message);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { void load(); }, [load]);

  const converter = async () => {
    try {
      const res = await catalogoConversaoService.converter();
      notify.success(`Conversão do catálogo executada: ${pluralize(res.data.data.cadastros_convertidos, 'cadastro convertido', 'cadastros convertidos')}.`);
    } catch (err) {
      notify.error(toApiError(err, 'Erro ao executar a conversão do catálogo.').message);
    } finally {
      setConfirmOpen(false);
      await load();
    }
  };

  const header = (
    <PageHeader
      title="Conversão do catálogo"
      description="Relatório de verificação e execução da conversão do catálogo de equipamentos atual, em todas as empresas."
    />
  );

  if (error) {
    return (
      <div className="space-y-5">
        {header}
        <ErrorState title="Não foi possível carregar o relatório." description={error} onRetry={() => void load()} retrying={loading} />
      </div>
    );
  }
  if (!relatorio) {
    return (
      <div className="space-y-5">
        {header}
        <p role="status" className="text-sm text-slate-600">Carregando...</p>
      </div>
    );
  }

  const bloqueada = relatorio.pendencias.length > 0;
  const columns: DataTableColumn<CatalogoConversaoItem>[] = [
    { id: 'empresa', header: 'Empresa', cell: i => <span className="font-mono">{i.empresa_codigo ?? `#${i.business_unit_id}`}</span> },
    { id: 'cadastro', header: 'Cadastro', cell: i => CADASTRO_LABEL[i.cadastro] ?? i.cadastro },
    {
      id: 'nome', header: 'Nome',
      cell: i => (
        <span className="break-words">
          {i.nome}
          {i.part_number && <span className="ml-1 font-mono text-xs text-slate-600">[{i.part_number}]</span>}
        </span>
      ),
    },
    {
      id: 'situacao', header: 'Situação',
      cell: i => (i.excluido ? <span className="text-sm text-slate-700">Excluído (com uso)</span> : <StatusBadge domain="cadastro" status={i.status} />),
    },
    { id: 'motivos', header: 'Pendência', cell: i => i.descricao_motivos.join('; ') },
  ];

  return (
    <div className="space-y-6">
      {header}
      <section aria-labelledby="conversao-catalogo-situacao" className="space-y-3 rounded-xl border border-slate-200 bg-white p-5">
        <h2 id="conversao-catalogo-situacao" className="text-lg font-semibold text-slate-900">Situação da conversão</h2>
        {relatorio.conversao_executada ? (
          <p className="text-sm text-slate-700">
            Conversão executada em {relatorio.conversao_executada_em ? formatDateTime(relatorio.conversao_executada_em) : '—'}.
          </p>
        ) : bloqueada ? (
          <FormAlert>
            A conversão não roda enquanto houver pendência no relatório. Corrija os registros na tela de cada cadastro (na empresa dele) — o Part Number e
            o Código do Produto listados podem ser corrigidos na edição do modelo, mesmo em uso — e execute a conversão.
          </FormAlert>
        ) : (
          <div className="flex flex-wrap items-center gap-3">
            <p className="text-sm text-slate-700">
              O relatório está sem pendência: {pluralize(relatorio.a_converter, 'cadastro excluído passa', 'cadastros excluídos passam')} a Inativo.
            </p>
            <Button onClick={() => setConfirmOpen(true)}>Executar conversão</Button>
          </div>
        )}
        <p className="text-sm text-slate-600">
          {pluralize(relatorio.permanecem_excluidos, 'cadastro excluído continua excluído', 'cadastros excluídos continuam excluídos')} (sem uso e repetindo
          outro, ou que voltariam fora das regras).
        </p>
      </section>

      <section aria-labelledby="conversao-catalogo-relatorio" className="space-y-3">
        <h2 id="conversao-catalogo-relatorio" className="text-lg font-semibold text-slate-900">Relatório de verificação</h2>
        <DataTable
          caption="Cadastros do catálogo com pendência para a conversão"
          data={relatorio.pendencias}
          columns={columns}
          getRowId={i => `${i.cadastro}-${i.id}`}
          emptyState={<EmptyState compact title="Nenhuma pendência." />}
        />
      </section>

      <ConfirmDialog
        open={confirmOpen}
        title="Executar conversão"
        confirmLabel="Executar conversão"
        message="Os cadastros excluídos logicamente passam a Inativos, com o histórico, e o banco passa a recusar nomes, Part Numbers e Códigos do Produto repetidos."
        description="O Código de Terceiros do Modelo passa a ser o Código do Produto, sem mudar o valor. Os excluídos sem uso que repetem outro continuam excluídos."
        onConfirm={converter}
        onCancel={() => setConfirmOpen(false)}
      />
    </div>
  );
};

export default ConversaoCatalogo;
