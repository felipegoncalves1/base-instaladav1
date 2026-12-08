import React, { useCallback, useEffect, useState } from 'react';
import { ConfirmDialog } from '../components/ConfirmDialog';
import {
  Button, DataTable, EmptyState, ErrorState, FormAlert, PageHeader, StatusBadge, notify, type DataTableColumn,
} from '../components/ui';
import {
  projetosService, type ProjetoConversaoItem, type ProjetoSegmentoRelatorio, type ProjetoSituacoesRelatorio,
} from '../services/projetosService';
import { toApiError } from '../services/apiError';
import { formatDateTime, pluralize } from '../utils/format';
import { GlobalAdminOnly } from './Empresas';

// ─── Conversão dos projetos atuais (bloco B03 — PRJ-01 e PRJ-03) ──────────────
// Dois relatórios, em todas as empresas, e a execução de cada conversão, que só
// roda sem pendência: o Segmento na forma da lista (PRJ-01) e as situações do
// Novo OE com as regras do Projeto aplicadas no banco (PRJ-03). As pendências são
// corrigidas na tela de Projetos, na empresa de cada projeto. A migration já
// converte quando o relatório está vazio; esta tela é para depois da correção.

export const ConversaoProjetos: React.FC = () => (
  <GlobalAdminOnly title="Conversão dos projetos">
    <Conteudo />
  </GlobalAdminOnly>
);

type Conversao = 'segmento' | 'situacoes';

const Conteudo: React.FC = () => {
  const [segmento, setSegmento] = useState<ProjetoSegmentoRelatorio | null>(null);
  const [situacoes, setSituacoes] = useState<ProjetoSituacoesRelatorio | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [confirmar, setConfirmar] = useState<Conversao | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [seg, sit] = await Promise.all([projetosService.relatorioSegmento(), projetosService.relatorioSituacoes()]);
      setSegmento(seg.data.data);
      setSituacoes(sit.data.data);
    } catch (err) {
      setError(toApiError(err, 'Não foi possível carregar os relatórios.').message);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { void load(); }, [load]);

  const converter = async (qual: Conversao) => {
    try {
      const res = qual === 'segmento' ? await projetosService.converterSegmento() : await projetosService.converterSituacoes();
      const convertidos = res.data.data.projetos_convertidos as number;
      notify.success(`Conversão ${qual === 'segmento' ? 'do Segmento' : 'das situações'} executada: ${pluralize(convertidos, 'projeto convertido', 'projetos convertidos')}.`);
    } catch (err) {
      notify.error(toApiError(err, 'Erro ao executar a conversão.').message);
    } finally {
      setConfirmar(null);
      await load();
    }
  };

  const header = (
    <PageHeader
      title="Conversão dos projetos"
      description="Relatórios e execução das conversões dos projetos atuais para o modelo do Novo OE, em todas as empresas."
    />
  );

  if (error) {
    return (
      <div className="space-y-5">
        {header}
        <ErrorState title="Não foi possível carregar os relatórios." description={error} onRetry={() => void load()} retrying={loading} />
      </div>
    );
  }
  if (!segmento || !situacoes) {
    return (
      <div className="space-y-5">
        {header}
        <p role="status" className="text-sm text-slate-600">Carregando...</p>
      </div>
    );
  }

  const colunas = (comMotivo: string): DataTableColumn<ProjetoConversaoItem>[] => [
    { id: 'empresa', header: 'Empresa', cell: i => <span className="font-mono">{i.empresa_codigo ?? `#${i.business_unit_id}`}</span> },
    { id: 'codigo', header: 'Código do Projeto', cell: i => <span className="break-all font-mono font-semibold">{i.codigo_projeto}</span> },
    { id: 'nome', header: 'Nome do Projeto', cell: i => <span className="break-words">{i.nome_projeto}</span> },
    {
      id: 'situacao', header: 'Situação',
      cell: i => (i.excluido ? <span className="text-sm text-slate-700">Excluído</span> : <StatusBadge domain="projeto" status={i.status} />),
    },
    { id: 'segmento', header: 'Segmento', cell: i => i.segmento ?? '—' },
    { id: 'motivos', header: comMotivo, cell: i => i.descricao_motivos.join('; ') },
  ];

  return (
    <div className="space-y-8">
      {header}

      {/* ── PRJ-01: Segmento ── */}
      <section aria-labelledby="conversao-segmento" className="space-y-3">
        <h2 id="conversao-segmento" className="text-lg font-semibold text-slate-900">Segmento (Corporativo ou Governo)</h2>
        <div className="space-y-3 rounded-xl border border-slate-200 bg-white p-5">
          {segmento.conversao_executada ? (
            <p className="text-sm text-slate-700">
              Conversão executada em {segmento.conversao_executada_em ? formatDateTime(segmento.conversao_executada_em) : '—'}.
            </p>
          ) : segmento.pendencias.length > 0 ? (
            <FormAlert>
              A conversão do Segmento não roda enquanto houver projeto com Segmento fora da lista. Corrija na edição do projeto (Corporativo, Governo
              ou sem segmento) e execute a conversão.
            </FormAlert>
          ) : (
            <div className="flex flex-wrap items-center gap-3">
              <p className="text-sm text-slate-700">
                Sem pendência: {pluralize(segmento.a_converter, 'projeto passa', 'projetos passam')} para a forma da lista.
              </p>
              <Button onClick={() => setConfirmar('segmento')}>Executar conversão do Segmento</Button>
            </div>
          )}
        </div>
        <DataTable
          caption="Projetos com Segmento fora da lista"
          data={segmento.pendencias}
          columns={colunas('Pendência')}
          getRowId={i => `seg-${i.id}`}
          emptyState={<EmptyState compact title="Nenhuma pendência no Segmento." />}
        />
      </section>

      {/* ── PRJ-03: situações ── */}
      <section aria-labelledby="conversao-situacoes" className="space-y-3">
        <h2 id="conversao-situacoes" className="text-lg font-semibold text-slate-900">Situações e regras do Projeto</h2>
        <div className="space-y-3 rounded-xl border border-slate-200 bg-white p-5">
          {situacoes.conversao_executada ? (
            <p className="text-sm text-slate-700">
              Conversão executada em {situacoes.conversao_executada_em ? formatDateTime(situacoes.conversao_executada_em) : '—'}.
            </p>
          ) : situacoes.pendencias.length > 0 ? (
            <FormAlert>
              A conversão das situações não roda enquanto houver pendência: nome repetido, código com mais de 10 caracteres, código repetido ou projeto
              sem Data de Início. Corrija na edição do projeto, na empresa dele, e execute a conversão.
            </FormAlert>
          ) : (
            <div className="flex flex-wrap items-center gap-3">
              <p className="text-sm text-slate-700">Sem pendência: a conversão pode ser executada.</p>
              <Button onClick={() => setConfirmar('situacoes')}>Executar conversão das situações</Button>
            </div>
          )}
        </div>
        <h3 className="text-sm font-semibold text-slate-900">Pendências</h3>
        <DataTable
          caption="Projetos com pendência para a conversão das situações"
          data={situacoes.pendencias}
          columns={colunas('Pendência')}
          getRowId={i => `pend-${i.id}`}
          emptyState={<EmptyState compact title="Nenhuma pendência." />}
        />
        <h3 className="text-sm font-semibold text-slate-900">Projetos de cada caso</h3>
        <DataTable
          caption="Projetos de cada caso da conversão das situações"
          data={situacoes.casos}
          columns={colunas('Caso')}
          getRowId={i => `caso-${i.id}`}
          emptyState={<EmptyState compact title="Nenhum projeto a converter." />}
        />
      </section>

      <ConfirmDialog
        open={confirmar !== null}
        title={confirmar === 'segmento' ? 'Executar conversão do Segmento' : 'Executar conversão das situações'}
        confirmLabel="Executar conversão"
        message={confirmar === 'segmento'
          ? 'Os Segmentos iguais a Corporativo ou Governo passam para a forma da lista, com o histórico.'
          : 'Concluído passa a Encerrado, Pausado a Bloqueado e o inativado antigo (excluído) a Inativo; os códigos vão para maiúsculas.'}
        description={confirmar === 'situacoes'
          ? 'Depois, o banco passa a exigir código até 10 caracteres, Data de Início e nome único na empresa.'
          : undefined}
        onConfirm={() => (confirmar ? converter(confirmar) : undefined)}
        onCancel={() => setConfirmar(null)}
      />
    </div>
  );
};

export default ConversaoProjetos;
