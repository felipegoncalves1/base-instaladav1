import React, { useEffect, useState } from 'react';
import { ConfirmDialog } from '../ConfirmDialog';
import { AsyncSelect } from '../AsyncSelect';
import { Field, FormAlert, Input, Select, Textarea, notify } from '../ui';
import { baseInstaladaService, type Ciclo } from '../../services/baseInstaladaService';
import { lookupService, type LookupOption } from '../../services/lookupService';
import { toDateInputValue } from '../../utils/format';
import { statusLabel } from '../../utils/statusRegistry';
import { ACAO_MOVIMENTACAO_LABELS, destinoDaTroca, type AcaoMovimentacao } from '../../utils/movimentacoes';
import { apiErrorMessage } from './shared';

// ─── Movimentações do ciclo (bloco B12: ABI-08, ABI-09, ABI-17) ───────────────
// Cada ação abre um diálogo com os campos que o servidor exige e o resumo do que
// acontece com os dois ciclos; a gravação é uma operação só no servidor. Os erros
// por campo voltam junto do campo; o resto, no alerta do diálogo.

export interface MovimentacaoAlvo {
  acao: AcaoMovimentacao;
  ciclo: Ciclo;
  /** Os ciclos do mesmo Ativo (para achar o destino da Troca de Endereço). */
  ciclos: Ciclo[];
}

type ErrosDoCampo = Record<string, string>;

const hoje = () => toDateInputValue(new Date().toISOString());

/** Os erros por campo da resposta do servidor (<c>error.details</c>). */
function errosDoServidor(err: unknown): ErrosDoCampo {
  const details = (err as { response?: { data?: { error?: { details?: { field?: string; message?: string }[] } } } })?.response?.data?.error?.details;
  const erros: ErrosDoCampo = {};
  for (const d of details ?? []) if (d.field && d.message && !erros[d.field]) erros[d.field] = d.message;
  return erros;
}

const versao = (ciclo: Ciclo) => (ciclo.version === undefined ? {} : { version: ciclo.version });

export const MovimentacaoDialogs: React.FC<{
  alvo: MovimentacaoAlvo | null;
  onClose: () => void;
  onDone: () => void;
}> = ({ alvo, onClose, onDone }) => (
  <>
    <TrocaEnderecoDialog alvo={alvo?.acao === 'troca-endereco' ? alvo : null} onClose={onClose} onDone={onDone} />
    <EtapaTrocaDialog alvo={alvo && ['concluir-troca', 'desistir-troca', 'converter-devolucao'].includes(alvo.acao) ? alvo : null}
      onClose={onClose} onDone={onDone} />
    <MudarVinculoDialog alvo={alvo?.acao === 'mudar-vinculo' ? alvo : null} onClose={onClose} onDone={onDone} />
    <TrocaTecnicaDialog alvo={alvo?.acao === 'troca-tecnica' ? alvo : null} onClose={onClose} onDone={onDone} />
  </>
);

interface DialogProps {
  alvo: MovimentacaoAlvo | null;
  onClose: () => void;
  onDone: () => void;
}

// ─── ABI-08: Troca de Endereço ────────────────────────────────────────────────

const TrocaEnderecoDialog: React.FC<DialogProps> = ({ alvo, onClose, onDone }) => {
  const [loja, setLoja] = useState('');
  const [dataSaida, setDataSaida] = useState(hoje());
  const [statusDestino, setStatusDestino] = useState<'PENDENTE' | 'ATIVO'>('PENDENTE');
  const [dataAtivacao, setDataAtivacao] = useState('');
  const [erros, setErros] = useState<ErrosDoCampo>({});
  const [apiError, setApiError] = useState<string | null>(null);
  const ciclo = alvo?.ciclo ?? null;

  useEffect(() => {
    if (!alvo) return;
    setLoja('');
    setDataSaida(hoje());
    setStatusDestino('PENDENTE');
    setDataAtivacao('');
    setErros({});
    setApiError(null);
  }, [alvo]);

  // AJ-BI-01: as lojas Ativas com Vínculo de Cliente vigente com o Projeto e o Contrato do ciclo na Data de Saída (a de origem fica fora).
  const buscarLojas = async (search: string): Promise<LookupOption[]> => {
    if (!ciclo?.projeto_id) return [];
    const res = await lookupService.lojasCiclo({
      projeto_id: ciclo.projeto_id, contrato_id: ciclo.contrato_id ?? undefined, data: dataSaida || undefined, search, pageSize: 20,
    });
    return (res.data?.data ?? []).filter(o => o.id !== ciclo.cliente_id);
  };

  const handleConfirm = () => {
    if (!ciclo) return;
    const faltando: ErrosDoCampo = {};
    if (!loja) faltando.cliente_id = 'Informe a loja de destino.';
    if (!dataSaida) faltando.data_saida = 'Data de Saída da Localidade de Origem é obrigatória.';
    if (statusDestino === 'ATIVO' && !dataAtivacao) faltando.data_ativacao = 'Data de Implantação é obrigatória para Ativo.';
    setErros(faltando);
    setApiError(null);
    if (Object.keys(faltando).length > 0) return;
    return baseInstaladaService.trocaEndereco(ciclo.id, {
      cliente_id: Number(loja), data_saida: dataSaida, status_destino: statusDestino,
      ...(statusDestino === 'ATIVO' ? { data_ativacao: dataAtivacao } : {}), ...versao(ciclo),
    }).then(res => {
      notify.success(`Troca de Endereço registrada: ciclo de destino ${res.data?.data?.outro?.ciclo_codigo ?? ''}.`.replace(' .', '.'));
      onDone();
    }).catch(err => {
      setErros(errosDoServidor(err));
      setApiError(apiErrorMessage(err, 'Não foi possível registrar a Troca de Endereço.'));
    });
  };

  return (
    <ConfirmDialog
      open={alvo !== null}
      variant="default"
      title="Troca de Endereço"
      confirmLabel="Registrar Troca de Endereço"
      message={<>O ciclo <strong className="font-mono">{ciclo?.ciclo_codigo}</strong> passará para <strong>Em movimentação</strong> e
        nascerá um ciclo novo na loja de destino, com o mesmo Ativo, Projeto e Contrato.</>}
      description="Os campos de amortização não passam ao ciclo novo. Depois, conclua (com o destino Ativo), desista ou converta em devolução."
      onConfirm={handleConfirm}
      onCancel={onClose}
    >
      <div className="space-y-4">
        {apiError && <FormAlert>{apiError}</FormAlert>}
        <Field label="Loja de destino" required error={erros.cliente_id}>
          <AsyncSelect value={loja} onChange={setLoja} fetcher={buscarLojas} placeholder="Buscar por Código de Terceiros, Nome Fantasia ou cidade" />
        </Field>
        <Field label="Data de Saída da Localidade de Origem" required error={erros.data_saida}>
          <Input type="date" value={dataSaida} max={hoje()} onChange={e => setDataSaida(e.target.value)} />
        </Field>
        <Field label="Status do ciclo de destino" error={erros.status_destino}>
          <Select value={statusDestino} onChange={e => setStatusDestino(e.target.value as 'PENDENTE' | 'ATIVO')}
            options={[{ value: 'PENDENTE', label: 'Pendente' }, { value: 'ATIVO', label: 'Ativo' }]} />
        </Field>
        {statusDestino === 'ATIVO' && (
          <Field label="Data de Implantação do destino" required error={erros.data_ativacao}>
            <Input type="date" value={dataAtivacao} max={hoje()} onChange={e => setDataAtivacao(e.target.value)} />
          </Field>
        )}
      </div>
    </ConfirmDialog>
  );
};

// Conclusão, desistência e conversão em devolução da Troca de Endereço.
const EtapaTrocaDialog: React.FC<DialogProps> = ({ alvo, onClose, onDone }) => {
  const [texto, setTexto] = useState('');
  const [erro, setErro] = useState<string | null>(null);
  const [apiError, setApiError] = useState<string | null>(null);
  const acao = alvo?.acao;
  const ciclo = alvo?.ciclo ?? null;
  const origem = alvo && ciclo
    ? (ciclo.status === 'EM_MOVIMENTACAO' ? ciclo : alvo.ciclos.find(c => c.id === ciclo.ciclo_origem_id) ?? null)
    : null;
  const destino = alvo && origem ? destinoDaTroca(origem, alvo.ciclos) : null;

  useEffect(() => {
    if (!alvo) return;
    setTexto('');
    setErro(null);
    setApiError(null);
  }, [alvo]);

  const handleConfirm = () => {
    if (!ciclo || !acao) return;
    const valor = texto.trim();
    setApiError(null);
    if (acao === 'desistir-troca' && !valor) { setErro('Informe a justificativa da desistência.'); return; }
    if (acao === 'converter-devolucao' && !valor) { setErro('Informe o motivo da solicitação de devolução.'); return; }
    setErro(null);
    const chamada = acao === 'concluir-troca'
      ? baseInstaladaService.concluirTrocaEndereco(ciclo.id, { ...(valor ? { observacao: valor } : {}), ...versao(ciclo) })
      : acao === 'desistir-troca'
        ? baseInstaladaService.desistirTrocaEndereco(ciclo.id, { justificativa: valor, ...versao(ciclo) })
        : baseInstaladaService.converterTrocaEnderecoDevolucao(ciclo.id, { motivo: valor, ...versao(ciclo) });
    return chamada.then(() => {
      notify.success(acao === 'concluir-troca' ? 'Troca de Endereço concluída.'
        : acao === 'desistir-troca' ? 'Desistência da Troca de Endereço registrada.' : 'Troca de Endereço convertida em devolução.');
      onDone();
    }).catch(err => {
      const campo = Object.values(errosDoServidor(err))[0];
      if (campo) setErro(campo);
      setApiError(apiErrorMessage(err, 'Não foi possível registrar a operação.'));
    });
  };

  const titulo = acao ? ACAO_MOVIMENTACAO_LABELS[acao] : '';
  const mensagem = acao === 'concluir-troca'
    ? <>O ciclo de origem <strong className="font-mono">{origem?.ciclo_codigo}</strong> passará para <strong>Encerrado</strong>, com o motivo
      "Troca de Endereço". O destino <strong className="font-mono">{destino?.ciclo_codigo}</strong> já está Ativo.</>
    : acao === 'desistir-troca'
      ? <>O ciclo de destino <strong className="font-mono">{destino?.ciclo_codigo}</strong> passará para <strong>Cancelado</strong> ("Movimentação
        desistida") e o ciclo de origem <strong className="font-mono">{origem?.ciclo_codigo}</strong> voltará a <strong>Ativo</strong>.</>
      : <>O ciclo de origem <strong className="font-mono">{origem?.ciclo_codigo}</strong> passará para <strong>Em processo de devolução</strong>. O
        destino {destino ? <strong className="font-mono">{destino.ciclo_codigo}</strong> : null} não muda.</>;

  return (
    <ConfirmDialog
      open={alvo !== null}
      variant={acao === 'concluir-troca' ? 'default' : 'warning'}
      title={titulo}
      confirmLabel={titulo}
      message={mensagem}
      description={destino ? `Destino: ${destino.ciclo_codigo} (${statusLabel('ciclo', destino.status)}).` : undefined}
      onConfirm={handleConfirm}
      onCancel={onClose}
    >
      <div className="space-y-4">
        {apiError && <FormAlert>{apiError}</FormAlert>}
        <Field
          label={acao === 'concluir-troca' ? 'Observação' : acao === 'desistir-troca' ? 'Justificativa da desistência' : 'Motivo da devolução'}
          required={acao !== 'concluir-troca'}
          optional={acao === 'concluir-troca'}
          error={erro}
        >
          <Textarea rows={2} maxLength={500} value={texto} onChange={e => { setTexto(e.target.value); if (erro && e.target.value.trim()) setErro(null); }} />
        </Field>
      </div>
    </ConfirmDialog>
  );
};

// ─── ABI-09: Mudar Contrato ou Projeto ────────────────────────────────────────

const MudarVinculoDialog: React.FC<DialogProps> = ({ alvo, onClose, onDone }) => {
  const ciclo = alvo?.ciclo ?? null;
  const [projeto, setProjeto] = useState('');
  const [contrato, setContrato] = useState('');
  const [contratos, setContratos] = useState<LookupOption[]>([]);
  const [dataEfetiva, setDataEfetiva] = useState(hoje());
  const [erros, setErros] = useState<ErrosDoCampo>({});
  const [apiError, setApiError] = useState<string | null>(null);

  useEffect(() => {
    if (!alvo) return;
    setProjeto(alvo.ciclo.projeto_id ? String(alvo.ciclo.projeto_id) : '');
    setContrato('');
    setDataEfetiva(hoje());
    setErros({});
    setApiError(null);
  }, [alvo]);

  // Os Contratos (do tipo Contrato) Ativos do Projeto escolhido.
  useEffect(() => {
    if (!alvo || !projeto) { setContratos([]); return; }
    let cancelled = false;
    Promise.resolve()
      .then(() => lookupService.contratos({ projeto_id: Number(projeto), tipo: 'CONTRATO', pageSize: 50 }))
      .then(res => { if (!cancelled) setContratos(res?.data?.data ?? []); })
      .catch(() => { if (!cancelled) setContratos([]); });
    return () => { cancelled = true; };
  }, [alvo, projeto]);

  const buscarProjetos = async (search: string): Promise<LookupOption[]> => {
    const res = await lookupService.projetos({ search, pageSize: 20 });
    return res.data?.data ?? [];
  };

  const mudaProjeto = ciclo !== null && projeto !== '' && Number(projeto) !== ciclo.projeto_id;

  const handleConfirm = () => {
    if (!ciclo) return;
    const faltando: ErrosDoCampo = {};
    if (!contrato) faltando.contrato_id = 'Informe o Contrato novo.';
    if (!dataEfetiva) faltando.data_efetiva = 'A data efetiva da mudança é obrigatória.';
    setErros(faltando);
    setApiError(null);
    if (Object.keys(faltando).length > 0) return;
    return baseInstaladaService.mudarVinculo(ciclo.id, {
      ...(mudaProjeto ? { projeto_id: Number(projeto) } : {}), contrato_id: Number(contrato), data_efetiva: dataEfetiva, ...versao(ciclo),
    }).then(res => {
      notify.success(`Mudança registrada: ciclo novo ${res.data?.data?.outro?.ciclo_codigo ?? ''}.`.replace(' .', '.'));
      onDone();
    }).catch(err => {
      setErros(errosDoServidor(err));
      setApiError(apiErrorMessage(err, 'Não foi possível mudar o Contrato ou o Projeto.'));
    });
  };

  return (
    <ConfirmDialog
      open={alvo !== null}
      variant="warning"
      title="Mudar Contrato ou Projeto"
      confirmLabel="Registrar mudança"
      message={<>O ciclo <strong className="font-mono">{ciclo?.ciclo_codigo}</strong> passará para <strong>Encerrado</strong> ({mudaProjeto
        ? 'Mudança de Projeto' : 'Mudança de Contrato'}) e nascerá um ciclo <strong>Ativo</strong> no vínculo novo, com a Data de Implantação igual à
        data efetiva.</>}
      description="A loja continua a mesma e precisa de Vínculo de Cliente vigente com o Projeto e o Contrato novos. Os campos de amortização não passam ao ciclo novo."
      onConfirm={handleConfirm}
      onCancel={onClose}
    >
      <div className="space-y-4">
        {apiError && <FormAlert>{apiError}</FormAlert>}
        <Field label="Projeto" error={erros.projeto_id} description="Mantenha o Projeto atual para mudar só o Contrato.">
          <AsyncSelect value={projeto} onChange={v => { setProjeto(v); setContrato(''); }} fetcher={buscarProjetos}
            initialLabel={ciclo?.codigo_projeto ? `${ciclo.codigo_projeto}${ciclo.projeto_nome ? ` - ${ciclo.projeto_nome}` : ''}` : undefined}
            placeholder="Buscar Projeto" />
        </Field>
        <Field label="Contrato novo" required error={erros.contrato_id}>
          <Select value={contrato} onChange={e => setContrato(e.target.value)} placeholder="Selecione o Contrato"
            options={contratos.filter(c => c.id !== ciclo?.contrato_id || mudaProjeto).map(c => ({ value: String(c.id), label: c.label }))} />
        </Field>
        <Field label="Data efetiva da mudança" required error={erros.data_efetiva}>
          <Input type="date" value={dataEfetiva} max={hoje()} onChange={e => setDataEfetiva(e.target.value)} />
        </Field>
      </div>
    </ConfirmDialog>
  );
};

// ─── ABI-17: troca técnica ────────────────────────────────────────────────────

const TrocaTecnicaDialog: React.FC<DialogProps> = ({ alvo, onClose, onDone }) => {
  const ciclo = alvo?.ciclo ?? null;
  const [ativo, setAtivo] = useState('');
  const [status, setStatus] = useState<'PENDENTE' | 'EM_IMPLANTACAO' | 'ATIVO'>('PENDENTE');
  const [dataTroca, setDataTroca] = useState(hoje());
  const [dataAtivacao, setDataAtivacao] = useState('');
  const [erros, setErros] = useState<ErrosDoCampo>({});
  const [apiError, setApiError] = useState<string | null>(null);

  useEffect(() => {
    if (!alvo) return;
    setAtivo('');
    setStatus('PENDENTE');
    setDataTroca(hoje());
    setDataAtivacao('');
    setErros({});
    setApiError(null);
  }, [alvo]);

  const buscarAtivos = async (search: string): Promise<LookupOption[]> => {
    const res = await lookupService.ativos({ search, pageSize: 20 });
    return (res.data?.data ?? []).filter(o => o.id !== ciclo?.ativo_id);
  };

  const handleConfirm = () => {
    if (!ciclo) return;
    const faltando: ErrosDoCampo = {};
    if (!ativo) faltando.ativo_id = 'Informe o Ativo novo.';
    if (!dataTroca) faltando.data_troca = 'Informe a data da troca técnica.';
    if (status === 'ATIVO' && !dataAtivacao) faltando.data_ativacao = 'Data de Implantação é obrigatória para Ativo.';
    setErros(faltando);
    setApiError(null);
    if (Object.keys(faltando).length > 0) return;
    return baseInstaladaService.trocaTecnica(ciclo.id, {
      ativo_id: Number(ativo), status, data_troca: dataTroca, monitoramento: 'SIM',
      ...(status === 'ATIVO' ? { data_ativacao: dataAtivacao } : {}), ...versao(ciclo),
    }).then(res => {
      notify.success(`Troca técnica registrada: ciclo novo ${res.data?.data?.ciclo_codigo ?? ''}.`.replace(' .', '.'));
      onDone();
    }).catch(err => {
      setErros(errosDoServidor(err));
      setApiError(apiErrorMessage(err, 'Não foi possível registrar a troca técnica.'));
    });
  };

  return (
    <ConfirmDialog
      open={alvo !== null}
      variant="warning"
      title="Troca técnica"
      confirmLabel="Registrar troca técnica"
      message={<>Nasce o ciclo do Ativo novo, na loja, no Projeto e no Contrato do ciclo <strong className="font-mono">{ciclo?.ciclo_codigo}</strong>,
        e este passa para <strong>Em processo de devolução</strong> (motivo "Troca técnica").</>}
      description="Para desistir antes de o ciclo novo chegar a Ativo, cancele o ciclo novo: o substituído volta a Ativo."
      onConfirm={handleConfirm}
      onCancel={onClose}
    >
      <div className="space-y-4">
        {apiError && <FormAlert>{apiError}</FormAlert>}
        <Field label="Ativo novo" required error={erros.ativo_id}>
          <AsyncSelect value={ativo} onChange={setAtivo} fetcher={buscarAtivos} placeholder="Buscar por série, patrimônio ou descrição" />
        </Field>
        <Field label="Data da troca técnica" required error={erros.data_troca}>
          <Input type="date" value={dataTroca} max={hoje()} onChange={e => setDataTroca(e.target.value)} />
        </Field>
        <Field label="Status do ciclo novo" error={erros.status}>
          <Select value={status} onChange={e => setStatus(e.target.value as 'PENDENTE' | 'EM_IMPLANTACAO' | 'ATIVO')}
            options={[{ value: 'PENDENTE', label: 'Pendente' }, { value: 'EM_IMPLANTACAO', label: 'Em implantação' }, { value: 'ATIVO', label: 'Ativo' }]} />
        </Field>
        {status === 'ATIVO' && (
          <Field label="Data de Implantação" required error={erros.data_ativacao}>
            <Input type="date" value={dataAtivacao} max={hoje()} onChange={e => setDataAtivacao(e.target.value)} />
          </Field>
        )}
      </div>
    </ConfirmDialog>
  );
};
