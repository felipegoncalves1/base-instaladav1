import React, { useCallback, useEffect, useState } from 'react';
import { Download, Play, Send } from 'lucide-react';
import { ConfirmDialog } from '../ConfirmDialog';
import { apiErrorMessage } from '../baseInstalada/shared';
import { Badge, Button, DataTable, EmptyState, ErrorState, Field, FormAlert, Input, notify, type DataTableColumn } from '../ui';
import type { StatusTone } from '../../utils/statusRegistry';
import { estadoDiarioService, type ExecucaoEstadoDiario, type HistoricoEstadoDiario, type VerificacaoCargaInicial } from '../../services/estadoDiarioService';
import { formatDateTime } from '../../utils/format';

// ─── Configurações › Integração com o OE › Estado diário (bloco B15, ABI-15) ──
// O histórico das execuções da empresa ativa (integracoes consultar) e, com
// integracoes alterar, "Executar agora" e a carga inicial: a data "Ciclos
// encerrados desde", a verificação dos dados (as pendências do painel
// "Conferência para o OE", com a lista em CSV) e a confirmação do envio, mesmo
// com pendências (ou cancelar para corrigir antes).

const SITUACAO_TONE: Record<string, StatusTone> = { EM_ANDAMENTO: 'info', CONCLUIDA: 'success', CONCLUIDA_COM_FALHAS: 'warning', FALHOU: 'danger' };

const COLUNAS: DataTableColumn<ExecucaoEstadoDiario>[] = [
  { id: 'tipo', header: 'Tipo', cell: e => e.tipo_rotulo },
  { id: 'inicio', header: 'Início / fim', cell: e => <span className="text-xs">{formatDateTime(e.iniciada_em)}<span className="block">{e.concluida_em ? formatDateTime(e.concluida_em) : '—'}</span></span> },
  { id: 'situacao', header: 'Situação', cell: e => (
    <span><Badge tone={SITUACAO_TONE[e.situacao] ?? 'neutral'}>{e.situacao_rotulo}</Badge>{e.mensagem && <span className="block text-xs text-danger">{e.mensagem}</span>}</span>
  ) },
  { id: 'ciclos', header: 'Ciclos enviados', numeric: true, cell: e => e.ciclos_enviados },
  { id: 'lotes', header: 'Lotes (com falha)', numeric: true, cell: e => `${e.total_lotes} (${e.lotes_com_falha})` },
  { id: 'usuario', header: 'Usuário', cell: e => e.usuario ?? (e.tipo === 'DIARIA' ? 'Rotina diária' : '—') },
];

export const EstadoDiarioSecao: React.FC<{ podeAlterar: boolean }> = ({ podeAlterar }) => {
  const [historico, setHistorico] = useState<HistoricoEstadoDiario | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [executando, setExecutando] = useState(false);
  const [erroExecucao, setErroExecucao] = useState<string | null>(null);
  const [desde, setDesde] = useState('');
  const [erroDesde, setErroDesde] = useState<string | null>(null);
  const [verificacao, setVerificacao] = useState<VerificacaoCargaInicial | null>(null);
  const [verificando, setVerificando] = useState(false);
  const [confirmarCarga, setConfirmarCarga] = useState(false);

  const carregar = useCallback(async () => {
    setLoading(true);
    setErro(null);
    try {
      const res = await estadoDiarioService.historico();
      setHistorico(res.data.data);
    } catch (err) {
      setErro(apiErrorMessage(err, 'Não foi possível carregar o histórico do estado diário.'));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { void carregar(); }, [carregar]);

  const executar = async () => {
    setExecutando(true);
    setErroExecucao(null);
    try {
      const res = await estadoDiarioService.executar();
      notify.success(`Execução concluída: ${res.data.data.ciclos_enviados} ciclo(s) em ${res.data.data.total_lotes} lote(s).`);
      void carregar();
    } catch (err) {
      setErroExecucao(apiErrorMessage(err, 'Não foi possível executar o envio do estado dos ciclos.'));
    } finally {
      setExecutando(false);
    }
  };

  const verificar = async () => {
    if (!desde) {
      setErroDesde('Informe a data “Ciclos encerrados desde”.');
      return;
    }
    setErroDesde(null);
    setVerificando(true);
    try {
      const res = await estadoDiarioService.verificacao(desde);
      setVerificacao(res.data.data);
    } catch (err) {
      setErroDesde(apiErrorMessage(err, 'Não foi possível verificar os dados da carga inicial.'));
    } finally {
      setVerificando(false);
    }
  };

  const baixarLista = async () => {
    try {
      await estadoDiarioService.exportarVerificacao(desde);
    } catch (err) {
      notify.error(apiErrorMessage(err, 'Não foi possível baixar a lista.'));
    }
  };

  const enviarCarga = () => estadoDiarioService.cargaInicial(desde)
    .then(res => {
      notify.success(`Carga inicial concluída: ${res.data.data.ciclos_enviados} ciclo(s) em ${res.data.data.total_lotes} lote(s).`);
      setConfirmarCarga(false);
      setVerificacao(null);
      void carregar();
    })
    .catch(err => {
      setConfirmarCarga(false);
      setErroDesde(apiErrorMessage(err, 'Não foi possível enviar a carga inicial.'));
    });

  return (
    <section aria-labelledby="oe-estado-diario" className="space-y-4 rounded-xl border border-slate-200 bg-white p-6">
      <div className="flex flex-wrap items-center gap-2">
        <h2 id="oe-estado-diario" className="text-base font-semibold text-slate-900">Estado diário</h2>
        {podeAlterar && (
          <Button className="ml-auto" variant="secondary" leftIcon={<Play className="h-4 w-4" aria-hidden="true" />} loading={executando} onClick={() => void executar()}>
            Executar agora
          </Button>
        )}
      </div>
      {historico && (
        <p className="text-sm text-slate-700">
          {historico.habilitada
            ? `A rotina envia ao OE, todo dia às ${historico.horario_estado_diario}, o estado dos ciclos desta empresa${historico.empresa_ativa ? '' : ' (a empresa não está Ativa: fica fora da rotina)'}.`
            : 'A integração com o OE está desabilitada: a rotina diária não roda.'}
        </p>
      )}
      {erroExecucao && <FormAlert>{erroExecucao}</FormAlert>}
      {erro ? <ErrorState title="Não foi possível carregar o histórico." description={erro} onRetry={() => void carregar()} retrying={loading} /> : (
        <DataTable caption="Histórico das execuções do estado diário" data={historico?.itens ?? []} columns={COLUNAS} getRowId={e => String(e.id)}
          loading={loading && !historico} emptyState={<EmptyState title="Nenhuma execução" description="O histórico aparece depois da primeira execução." />} />
      )}

      {podeAlterar && (
        <div className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4">
          <h3 className="text-sm font-semibold text-slate-900">Carga inicial</h3>
          <p className="text-xs text-slate-600">
            Envia o estado dos ciclos não finais e dos Encerrados e Cancelados com o encerramento, o cancelamento ou a devolução a partir da data. Pode ser
            repetida; não gera Solicitação de Conciliação.
          </p>
          <div className="flex flex-wrap items-end gap-2">
            <Field label="Ciclos encerrados desde" required error={erroDesde ?? undefined}>
              {p => <Input {...p} type="date" value={desde} onChange={e => { setDesde(e.target.value); setVerificacao(null); }} className="max-w-[12rem]" />}
            </Field>
            <Button variant="secondary" loading={verificando} onClick={() => void verificar()}>Verificar os dados</Button>
          </div>
          {verificacao && (
            <div className="space-y-2" aria-live="polite">
              <p className="text-sm text-slate-800">
                {verificacao.ciclos_a_enviar} ciclo(s) em {verificacao.lotes} lote(s). {verificacao.ciclos_com_pendencia} ciclo(s) com pendência na Conferência para o OE.
              </p>
              {verificacao.verificacoes.length > 0 ? (
                <ul className="list-disc pl-5 text-sm text-slate-800">
                  {verificacao.verificacoes.map(v => <li key={v.codigo}>{v.verificacao}: {v.ciclos}</li>)}
                </ul>
              ) : <p className="text-sm text-slate-700">Nenhuma pendência.</p>}
              <div className="flex flex-wrap gap-2">
                <Button variant="secondary" leftIcon={<Download className="h-4 w-4" aria-hidden="true" />} onClick={() => void baixarLista()}>Baixar a lista (CSV)</Button>
                <Button leftIcon={<Send className="h-4 w-4" aria-hidden="true" />} onClick={() => setConfirmarCarga(true)}>Confirmar o envio</Button>
                <Button variant="secondary" onClick={() => setVerificacao(null)}>Cancelar para corrigir</Button>
              </div>
            </div>
          )}
        </div>
      )}

      <ConfirmDialog open={confirmarCarga} variant="default" title="Enviar a carga inicial" confirmLabel="Enviar a carga inicial"
        message={verificacao && verificacao.ciclos_com_pendencia > 0
          ? `Há ${verificacao.ciclos_com_pendencia} ciclo(s) com pendência. A carga é enviada mesmo assim.`
          : 'A carga inicial envia o estado dos ciclos ao OE.'}
        onConfirm={enviarCarga} onCancel={() => setConfirmarCarga(false)} />
    </section>
  );
};

export default EstadoDiarioSecao;
