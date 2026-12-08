import React, { useCallback, useEffect, useState } from 'react';
import { ConfirmDialog } from '../components/ConfirmDialog';
import {
  Button, DataTable, EmptyState, ErrorState, FormAlert, PageHeader, StatusBadge, notify, type DataTableColumn,
} from '../components/ui';
import { filiaisService, type FilialConversaoItem, type FilialConversaoRelatorio } from '../services/filiaisService';
import { toApiError } from '../services/apiError';
import { formatDateTime, pluralize } from '../utils/format';
import { GlobalAdminOnly } from './Empresas';

// ─── Conversão das filiais atuais (bloco B02 — FIL-01) ────────────────────────
// Relatório antes de converter (código com mais de 30, código repetido na
// empresa sem diferenciar maiúsculas, descrição com mais de 120) e a execução,
// que só roda sem pendência: a filial excluída logicamente vira Inativa, salvo a
// que repete o código de outra e não tem uso (continua excluída). A migration já
// converte quando o relatório está vazio; esta tela é para depois da correção.

export const ConversaoFiliais: React.FC = () => (
  <GlobalAdminOnly title="Conversão das filiais">
    <Conteudo />
  </GlobalAdminOnly>
);

const Conteudo: React.FC = () => {
  const [relatorio, setRelatorio] = useState<FilialConversaoRelatorio | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [confirmOpen, setConfirmOpen] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await filiaisService.relatorioConversao();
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
      const res = await filiaisService.converter();
      notify.success(`Conversão das filiais executada: ${pluralize(res.data.data.filiais_convertidas, 'filial convertida', 'filiais convertidas')}.`);
    } catch (err) {
      notify.error(toApiError(err, 'Erro ao executar a conversão das filiais.').message);
    } finally {
      setConfirmOpen(false);
      await load();
    }
  };

  const header = (
    <PageHeader
      title="Conversão das filiais"
      description="Relatório e execução da conversão das filiais atuais para o modelo do Novo OE, em todas as empresas."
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

  const bloqueada = relatorio.itens.length > 0;
  const columns: DataTableColumn<FilialConversaoItem>[] = [
    { id: 'empresa', header: 'Empresa', cell: i => <span className="font-mono">{i.empresa_codigo ?? `#${i.business_unit_id}`}</span> },
    { id: 'codigo', header: 'Código da Filial no ERP', cell: i => <span className="break-all font-mono font-semibold">{i.codigo}</span> },
    { id: 'nome', header: 'Descrição', cell: i => <span className="break-words">{i.nome}</span> },
    {
      id: 'situacao', header: 'Situação',
      cell: i => (i.excluida ? <span className="text-sm text-slate-700">Excluída (com uso)</span> : <StatusBadge domain="filial" status={i.status} />),
    },
    { id: 'motivos', header: 'Pendência', cell: i => i.descricao_motivos.join('; ') },
  ];

  return (
    <div className="space-y-6">
      {header}
      <section aria-labelledby="conversao-filiais-situacao" className="space-y-3 rounded-xl border border-slate-200 bg-white p-5">
        <h2 id="conversao-filiais-situacao" className="text-lg font-semibold text-slate-900">Situação da conversão</h2>
        {relatorio.conversao_executada ? (
          <p className="text-sm text-slate-700">
            Conversão executada em {relatorio.conversao_executada_em ? formatDateTime(relatorio.conversao_executada_em) : '—'}.
          </p>
        ) : bloqueada ? (
          <FormAlert>
            A conversão não roda enquanto houver pendência no relatório. Corrija o código ou a descrição na edição da filial (na empresa dela) e
            execute a conversão.
          </FormAlert>
        ) : (
          <div className="flex flex-wrap items-center gap-3">
            <p className="text-sm text-slate-700">
              O relatório está sem pendência: {pluralize(relatorio.a_converter, 'filial excluída passa', 'filiais excluídas passam')} a Inativa.
            </p>
            <Button onClick={() => setConfirmOpen(true)}>Executar conversão</Button>
          </div>
        )}
        <p className="text-sm text-slate-600">
          {pluralize(relatorio.permanecem_excluidas, 'filial excluída continua excluída', 'filiais excluídas continuam excluídas')} (repetem o
          código de outra e não têm uso em ciclo ou NF).
        </p>
      </section>

      <section aria-labelledby="conversao-filiais-relatorio" className="space-y-3">
        <h2 id="conversao-filiais-relatorio" className="text-lg font-semibold text-slate-900">Relatório da conversão</h2>
        <DataTable
          caption="Filiais com pendência para a conversão"
          data={relatorio.itens}
          columns={columns}
          getRowId={i => String(i.id)}
          emptyState={<EmptyState compact title="Nenhuma pendência." />}
        />
      </section>

      <ConfirmDialog
        open={confirmOpen}
        title="Executar conversão"
        confirmLabel="Executar conversão"
        message="As filiais excluídas logicamente passam a Inativas, com o histórico."
        description="O Código passa a Código da Filial no ERP e o Nome a Descrição. As excluídas que repetem o código de outra e não têm uso continuam excluídas."
        onConfirm={converter}
        onCancel={() => setConfirmOpen(false)}
      />
    </div>
  );
};

export default ConversaoFiliais;
