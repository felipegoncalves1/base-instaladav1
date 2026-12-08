import React, { useCallback, useEffect, useState } from 'react';
import { ConfirmDialog } from '../components/ConfirmDialog';
import {
  Button, DataTable, EmptyState, ErrorState, FormAlert, PageHeader, notify, type DataTableColumn,
} from '../components/ui';
import {
  localidadeConversaoService,
  type LocalidadeConversaoItem,
  type LocalidadeConversaoRelatorio,
} from '../services/clientesService';
import { toApiError } from '../services/apiError';
import { formatDateTime, pluralize } from '../utils/format';
import { GlobalAdminOnly } from './Empresas';

// ─── Conversão das Localidades e dos vínculos atuais (bloco B08 — CLI-07) ─────
// Relatório de verificação de todas as empresas: impedimentos (a conversão não
// roda — código fora do formato ou repetido depois de completado, CNPJ e endereço
// repetidos, número ou nome acima do tamanho, Localidade Inativa com ciclo não
// encerrado, vínculo antigo com Aditivo, vínculos sobrepostos, vigência invertida)
// e pendências (não impedem — código pendente, sem data confiável, CNPJ inválido,
// endereço incompleto). A execução cria as lojas, inativa o cliente pai, reponta os
// ciclos, cria os Vínculos de Cliente e tira a Localidade (tela, rotas e módulo).
// A migration já converte quando o relatório está sem impedimento.

const ORIGEM_LABEL: Record<string, string> = {
  localidade: 'Localidade',
  cliente: 'Cliente',
  cliente_projetos: 'Ligação com Projeto',
  cliente_contratos: 'Ligação com Contrato',
};

const columns: DataTableColumn<LocalidadeConversaoItem>[] = [
  { id: 'empresa', header: 'Empresa', cell: i => <span className="font-mono">{i.empresa_codigo ?? `#${i.business_unit_id}`}</span> },
  { id: 'origem', header: 'Registro', cell: i => `${ORIGEM_LABEL[i.origem] ?? i.origem} #${i.id}` },
  {
    id: 'descricao', header: 'Descrição',
    cell: i => (
      <span className="break-words">
        {i.descricao ?? '—'}
        {i.codigo_terceiros && <span className="ml-1 font-mono text-xs text-slate-600">[{i.codigo_terceiros}]</span>}
        {i.loja && <span className="block text-xs text-slate-600">Loja: {i.loja}</span>}
        {(i.projeto || i.contrato) && (
          <span className="block text-xs text-slate-600">{[i.projeto && `Projeto ${i.projeto}`, i.contrato && `Contrato ${i.contrato}`].filter(Boolean).join(' · ')}</span>
        )}
      </span>
    ),
  },
  { id: 'motivo', header: 'Motivo', cell: i => i.descricao_motivo },
];

const rowId = (i: LocalidadeConversaoItem) => `${i.origem}-${i.id}-${i.motivo}`;

export const ConversaoLocalidades: React.FC = () => (
  <GlobalAdminOnly title="Conversão das Localidades">
    <Conteudo />
  </GlobalAdminOnly>
);

const Conteudo: React.FC = () => {
  const [relatorio, setRelatorio] = useState<LocalidadeConversaoRelatorio | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [confirmOpen, setConfirmOpen] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await localidadeConversaoService.relatorio();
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
      const res = await localidadeConversaoService.converter();
      const r = res.data.data;
      notify.success(`Conversão das Localidades executada: ${pluralize(r.clientes_criados, 'loja criada', 'lojas criadas')}, `
        + `${pluralize(r.ciclos_repontados, 'ciclo repontado', 'ciclos repontados')} e ${pluralize(r.vinculos_criados, 'Vínculo de Cliente criado', 'Vínculos de Cliente criados')}.`);
    } catch (err) {
      notify.error(toApiError(err, 'Erro ao executar a conversão das Localidades.').message);
    } finally {
      setConfirmOpen(false);
      await load();
    }
  };

  const header = (
    <PageHeader
      title="Conversão das Localidades"
      description="Relatório de verificação e execução da conversão das Localidades em Clientes (lojas) e dos vínculos atuais em Vínculos de Cliente, em todas as empresas."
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

  const r = relatorio.resumo;
  const bloqueada = relatorio.impedimentos.length > 0;

  return (
    <div className="space-y-6">
      {header}
      <section aria-labelledby="conversao-localidades-situacao" className="space-y-3 rounded-xl border border-slate-200 bg-white p-5">
        <h2 id="conversao-localidades-situacao" className="text-lg font-semibold text-slate-900">Situação da conversão</h2>
        {relatorio.conversao_executada ? (
          <p className="text-sm text-slate-700">
            Conversão executada em {relatorio.conversao_executada_em ? formatDateTime(relatorio.conversao_executada_em) : '—'}. A tela e as rotas de
            Localidades não existem mais.
          </p>
        ) : (
          <>
            <ul className="grid grid-cols-1 gap-1 text-sm text-slate-700 sm:grid-cols-2" aria-label="O que a conversão fará">
              <li>{pluralize(r.clientes_a_criar, 'Localidade vira loja', 'Localidades viram lojas')} (Cliente)</li>
              <li>{pluralize(r.clientes_pai_a_inativar, 'cliente pai fica Inativo', 'clientes pai ficam Inativos')} ("Convertido em lojas")</li>
              <li>{pluralize(r.codigos_a_completar, 'Código de Terceiros completado', 'Códigos de Terceiros completados')} com zeros</li>
              <li>{pluralize(r.ciclos_a_repontar, 'ciclo passa', 'ciclos passam')} à loja</li>
              <li>{pluralize(r.vinculos_a_criar, 'Vínculo de Cliente criado', 'Vínculos de Cliente criados')}</li>
              <li>{pluralize(r.vinculos_juntados, 'vínculo juntado', 'vínculos juntados')} a um já cadastrado</li>
            </ul>
            {bloqueada ? (
              <FormAlert>
                A conversão não roda enquanto houver impedimento no relatório. Corrija a origem (na tela de Localidades, de Clientes ou do ciclo, na
                empresa do registro) e execute a conversão.
              </FormAlert>
            ) : (
              <div className="flex flex-wrap items-center gap-3">
                <p className="text-sm text-slate-700">O relatório está sem impedimento. As pendências não impedem a conversão.</p>
                <Button onClick={() => setConfirmOpen(true)}>Executar conversão</Button>
              </div>
            )}
          </>
        )}
      </section>

      {!relatorio.conversao_executada && (
        <>
          <section aria-labelledby="conversao-localidades-impedimentos" className="space-y-3">
            <h2 id="conversao-localidades-impedimentos" className="text-lg font-semibold text-slate-900">
              Impedimentos ({relatorio.impedimentos.length})
            </h2>
            <DataTable
              caption="Impedimentos da conversão das Localidades"
              data={relatorio.impedimentos}
              columns={columns}
              getRowId={rowId}
              emptyState={<EmptyState compact title="Nenhum impedimento." />}
            />
          </section>
          <section aria-labelledby="conversao-localidades-pendencias" className="space-y-3">
            <h2 id="conversao-localidades-pendencias" className="text-lg font-semibold text-slate-900">
              Pendências ({relatorio.pendencias.length})
            </h2>
            <p className="text-sm text-slate-600">Não impedem a conversão: a loja fica com o aviso, e o vínculo sem data é cadastrado pela tela de Vínculos de Clientes.</p>
            <DataTable
              caption="Pendências da conversão das Localidades"
              data={relatorio.pendencias}
              columns={columns}
              getRowId={rowId}
              emptyState={<EmptyState compact title="Nenhuma pendência." />}
            />
          </section>
        </>
      )}

      <ConfirmDialog
        open={confirmOpen}
        title="Executar conversão"
        confirmLabel="Executar conversão"
        message="Cada Localidade vira um Cliente (loja), os ciclos passam à loja e os vínculos atuais viram Vínculos de Cliente, numa única operação."
        description="Depois da conversão, a tela e as rotas de Localidades deixam de existir. As tabelas antigas e o histórico ficam preservados."
        onConfirm={converter}
        onCancel={() => setConfirmOpen(false)}
      />
    </div>
  );
};

export default ConversaoLocalidades;
