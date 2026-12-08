import React, { useCallback, useEffect, useState } from 'react';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { Button, DataTable, EmptyState, ErrorState, FormAlert, PageHeader, notify, type DataTableColumn } from '../components/ui';
import { ativosService, type ConversaoAtivosItem, type ConversaoAtivosRelatorio } from '../services/ativosService';
import { toApiError } from '../services/apiError';
import { formatDateTime, pluralize } from '../utils/format';
import { GlobalAdminOnly } from './Empresas';

// ─── Conversão de Contratos e Ativos (bloco B10 — ABI-12) ─────────────────────
// Relatório de verificação de todas as empresas, só com as regras da ABI-12: número
// do Contrato acima de 50 ou repetido no Projeto (sem diferenciar maiúsculas) e
// número de série acima de 100 ou repetido na empresa depois da normalização. O
// código da empresa, o código e a Data de Início do Projeto, os nomes do catálogo e
// o Part Number ficam nos relatórios da EMP-05, da PRJ-03 e da CAT-05. A execução só
// roda sem pendência e nada é truncado; a migration já converte quando o relatório
// está vazio.

export const ConversaoContratosAtivos: React.FC = () => (
  <GlobalAdminOnly title="Conversão de Contratos e Ativos">
    <Conteudo />
  </GlobalAdminOnly>
);

const Conteudo: React.FC = () => {
  const [relatorio, setRelatorio] = useState<ConversaoAtivosRelatorio | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [confirmOpen, setConfirmOpen] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await ativosService.relatorioConversao();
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
      const r = (await ativosService.converter()).data.data;
      notify.success(`Conversão executada: ${pluralize(r.ativos_baixados, 'Ativo baixado', 'Ativos baixados')}, ${pluralize(r.ativos_ativados, 'Ativo em manutenção ativado', 'Ativos em manutenção ativados')}, ${pluralize(r.ativos_normalizados + r.contratos_normalizados, 'número normalizado', 'números normalizados')}.`);
    } catch (err) {
      notify.error(toApiError(err, 'Erro ao executar a conversão de Contratos e Ativos.').message);
    } finally {
      setConfirmOpen(false);
      await load();
    }
  };

  const header = (
    <PageHeader
      title="Conversão de Contratos e Ativos"
      description="Relatório de verificação e execução da conversão dos números de Contrato, dos números de série e dos status dos Ativos, em todas as empresas."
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
  const columns: DataTableColumn<ConversaoAtivosItem>[] = [
    { id: 'empresa', header: 'Empresa', cell: i => <span className="font-mono">{i.empresa ?? `#${i.business_unit_id}`}</span> },
    { id: 'cadastro', header: 'Cadastro', cell: i => i.cadastro },
    { id: 'id', header: 'Identificador', cell: i => <span className="tabular-nums">{i.id}</span> },
    { id: 'campo', header: 'Campo', cell: i => (i.campo === 'numero_contrato' ? 'Número do Contrato' : 'Número de série') },
    {
      id: 'valor', header: 'Valor',
      cell: i => <span className="whitespace-pre-wrap break-all font-mono text-sm" title={`${i.tamanho} caracteres`}>{i.valor ?? '—'}</span>,
    },
    { id: 'motivos', header: 'Pendência', cell: i => i.descricao_motivos.join('; ') },
  ];

  return (
    <div className="space-y-6">
      {header}
      <section aria-labelledby="conversao-ativos-situacao" className="space-y-3 rounded-xl border border-slate-200 bg-white p-5">
        <h2 id="conversao-ativos-situacao" className="text-lg font-semibold text-slate-900">Situação da conversão</h2>
        {relatorio.conversao_executada ? (
          <p className="text-sm text-slate-700">
            Conversão executada em {relatorio.conversao_executada_em ? formatDateTime(relatorio.conversao_executada_em) : '—'}.
          </p>
        ) : bloqueada ? (
          <FormAlert>
            A conversão não roda enquanto houver registro no relatório. Corrija o número do Contrato na tela de Contratos e o número de série na tela
            de Ativos (na empresa de cada registro) e execute a conversão. Nenhum valor é truncado.
          </FormAlert>
        ) : (
          <div className="flex flex-wrap items-center gap-3">
            <p className="text-sm text-slate-700">
              O relatório está vazio: {pluralize(relatorio.ativos_a_baixar, 'Ativo Inativo ou Descartado passa', 'Ativos Inativos ou Descartados passam')} a
              Baixado, {pluralize(relatorio.ativos_em_manutencao_a_ativar, 'Ativo Em manutenção passa', 'Ativos Em manutenção passam')} a Ativo
              (com o status operacional “Em manutenção” no ciclo vigente) e {pluralize(relatorio.ativos_a_normalizar + relatorio.contratos_a_normalizar,
                'número é normalizado', 'números são normalizados')}.
            </p>
            <Button onClick={() => setConfirmOpen(true)}>Executar conversão</Button>
          </div>
        )}
      </section>

      <section aria-labelledby="conversao-ativos-relatorio" className="space-y-3">
        <h2 id="conversao-ativos-relatorio" className="text-lg font-semibold text-slate-900">Relatório de verificação</h2>
        <DataTable
          caption="Contratos e Ativos fora das regras da ABI-12"
          data={relatorio.itens}
          columns={columns}
          getRowId={i => `${i.cadastro}-${i.id}`}
          emptyState={<EmptyState compact title="Nenhum registro fora das regras." />}
        />
      </section>

      <ConfirmDialog
        open={confirmOpen}
        title="Executar conversão"
        confirmLabel="Executar conversão"
        message="Os Ativos Inativos e Descartados passam a Baixado e os Em manutenção a Ativo; os números de série e de Contrato são gravados na forma nova."
        description="A manutenção passa ao status operacional do ciclo vigente do Ativo. Cada registro alterado fica na auditoria."
        onConfirm={converter}
        onCancel={() => setConfirmOpen(false)}
      />
    </div>
  );
};

export default ConversaoContratosAtivos;
