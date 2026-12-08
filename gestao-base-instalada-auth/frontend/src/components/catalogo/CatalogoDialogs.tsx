import React, { useEffect, useMemo, useState } from 'react';
import { z } from 'zod';
import { AppModal } from '../AppModal';
import {
  Button,
  DialogCancelButton,
  EmptyState,
  ErrorState,
  Form,
  FormAlert,
  FormField,
  FormRootError,
  Textarea,
  applyApiErrors,
  notify,
  useZodForm,
} from '../ui';
import { toApiError } from '../../services/apiError';
import type {
  EmpresaComCadastro,
  ModeloReplicaPrevia,
  ReplicaDestino,
  ReplicaResultado,
} from '../../services/cadastrosService';
import { pluralize } from '../../utils/format';

// ─── Peças comuns do Catálogo de Equipamentos (bloco B05) ─────────────────────

/** Nome da entidade para montar rótulos com verbo + objeto e concordância. */
export interface EntityText { singular: string; plural: string; feminine: boolean; }

export const genero = (e: EntityText) => (e.feminine ? 'a' : 'o');
export const capitalize = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);

// ─── Inativar / Reativar (CAT-01/CAT-02: confirmação e justificativa) ─────────

const situacaoSchema = z.object({
  justificativa: z.string().trim().min(1, 'Informe a justificativa.').max(1000, 'O campo Justificativa permite no máximo 1000 caracteres.'),
});

export type SituacaoAcao = 'inativar' | 'reativar';

export const SituacaoModal: React.FC<{
  entity: EntityText;
  nome: string;
  acao: SituacaoAcao;
  /** O que acontece com o cadastro (texto do aviso). */
  efeito: string;
  onConfirm: (justificativa: string) => Promise<unknown>;
  onClose: () => void;
}> = ({ entity, nome, acao, efeito, onConfirm, onClose }) => {
  const form = useZodForm(situacaoSchema, { defaultValues: { justificativa: '' } });
  const titulo = `${acao === 'inativar' ? 'Inativar' : 'Reativar'} ${entity.singular}`;

  const onSubmit = async (values: z.output<typeof situacaoSchema>) => {
    try {
      await onConfirm(values.justificativa.trim());
    } catch (err) {
      applyApiErrors(form, err, `Erro ao ${acao} ${genero(entity)} ${entity.singular}.`);
    }
  };

  return (
    <AppModal
      open
      onClose={onClose}
      title={titulo}
      description={nome}
      isDirty={form.formState.isDirty}
      footer={
        <>
          <DialogCancelButton />
          <Button type="submit" form="form-situacao-catalogo" variant={acao === 'inativar' ? 'danger' : 'primary'}
            loading={form.formState.isSubmitting} loadingText="Salvando...">
            {titulo}
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id="form-situacao-catalogo" className="flex flex-col gap-4">
        <FormRootError />
        {acao === 'inativar' ? <FormAlert tone="warning">{efeito}</FormAlert> : <p className="text-sm text-slate-700">{efeito}</p>}
        <FormField name="justificativa" label="Justificativa" required>
          {f => <Textarea {...f} rows={3} maxLength={1000} placeholder="Motivo da mudança de situação" />}
        </FormField>
      </Form>
    </AppModal>
  );
};

// ─── Resultado da réplica por empresa (CAT-03) ────────────────────────────────

const RESULTADO_LABEL: Record<ReplicaResultado['resultado'], string> = {
  criado: 'Criado',
  impedido: 'Impedido',
  nao_permitido: 'Não permitido',
  negado: 'Negado',
  falha: 'Falha',
};

export interface EmpresaLinha { business_unit_id: number; codigo: string; nome: string }

/** Lista do resultado: cada empresa enviada com o resultado e o motivo; a desmarcada como "Não executado: desmarcado". */
export const ReplicaResultadoLista: React.FC<{ resultados: ReplicaResultado[]; desmarcadas?: EmpresaLinha[] }> = ({ resultados, desmarcadas = [] }) => (
  <ul className="divide-y divide-slate-200 rounded-lg border border-slate-200" aria-label="Resultado da réplica por empresa">
    {resultados.map(r => (
      <li key={r.business_unit_id} className="flex flex-col gap-0.5 px-3 py-2 text-sm">
        <span className="font-medium text-slate-900">
          {r.codigo ?? `#${r.business_unit_id}`}{r.nome ? ` - ${r.nome}` : ''}
        </span>
        <span className={r.resultado === 'criado' ? 'text-emerald-800' : 'text-slate-700'}>
          {RESULTADO_LABEL[r.resultado] ?? r.resultado}
          {r.motivo ? `: ${r.motivo}` : ''}
          {r.criados.length > 0 ? ` (criou também: ${r.criados.join(', ')})` : ''}
        </span>
      </li>
    ))}
    {desmarcadas.map(e => (
      <li key={`desmarcada-${e.business_unit_id}`} className="flex flex-col gap-0.5 px-3 py-2 text-sm">
        <span className="font-medium text-slate-900">{e.codigo} - {e.nome}</span>
        <span className="text-slate-600">Não executado: desmarcado</span>
      </li>
    ))}
  </ul>
);

/** Caixa de marcação de uma empresa de destino, com o motivo quando desabilitada. */
const EmpresaCheckbox: React.FC<{
  id: string;
  empresa: EmpresaLinha;
  habilitada: boolean;
  checked: boolean;
  onChange: (checked: boolean) => void;
  detalhe?: React.ReactNode;
}> = ({ id, empresa, habilitada, checked, onChange, detalhe }) => (
  <li className="flex items-start gap-3 px-3 py-2">
    <input
      id={id}
      type="checkbox"
      className="mt-0.5 h-4 w-4 shrink-0 accent-primary disabled:cursor-not-allowed"
      checked={checked}
      disabled={!habilitada}
      onChange={e => onChange(e.target.checked)}
      aria-describedby={detalhe ? `${id}-detalhe` : undefined}
    />
    <div className="min-w-0 text-sm">
      <label htmlFor={id} className={habilitada ? 'cursor-pointer font-medium text-slate-900' : 'font-medium text-slate-500'}>
        {empresa.codigo} - {empresa.nome}
      </label>
      {detalhe && <div id={`${id}-detalhe`} className="text-slate-600">{detalhe}</div>}
    </div>
  </li>
);

/**
 * Seleção das empresas de destino ("Replicar também para", no cadastro): a lista com as desabilitadas e o motivo. Controlada pelo formulário de
 * inclusão; sem empresa de destino, a seção não aparece.
 */
export const DestinosSelecao: React.FC<{
  destinos: ReplicaDestino[];
  selecionadas: number[];
  onChange: (ids: number[]) => void;
  idPrefix: string;
}> = ({ destinos, selecionadas, onChange, idPrefix }) => {
  if (destinos.length === 0) return null;
  const toggle = (id: number, checked: boolean) =>
    onChange(checked ? [...selecionadas, id] : selecionadas.filter(s => s !== id));
  return (
    <fieldset className="rounded-lg border border-slate-200">
      <legend className="px-2 text-sm font-semibold text-slate-800">Replicar também para</legend>
      <ul className="divide-y divide-slate-100">
        {destinos.map(d => (
          <EmpresaCheckbox
            key={d.business_unit_id}
            id={`${idPrefix}-${d.business_unit_id}`}
            empresa={d}
            habilitada={d.habilitada}
            checked={selecionadas.includes(d.business_unit_id)}
            onChange={c => toggle(d.business_unit_id, c)}
            detalhe={d.motivo ?? undefined}
          />
        ))}
      </ul>
    </fieldset>
  );
};

/** "Replicar" de Fabricante, Tecnologia ou Tipo de Ativo (CAT-03): destinos → confirmação → resultado por empresa. */
export const ReplicaModal: React.FC<{
  entity: EntityText;
  nome: string;
  carregarDestinos: () => Promise<ReplicaDestino[]>;
  replicar: (empresas: number[]) => Promise<ReplicaResultado[]>;
  onClose: () => void;
}> = ({ entity, nome, carregarDestinos, replicar, onClose }) => {
  const [destinos, setDestinos] = useState<ReplicaDestino[] | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [selecionadas, setSelecionadas] = useState<number[]>([]);
  const [enviando, setEnviando] = useState(false);
  const [resultado, setResultado] = useState<{ itens: ReplicaResultado[]; desmarcadas: EmpresaLinha[] } | null>(null);

  useEffect(() => {
    let ativo = true;
    carregarDestinos()
      .then(d => { if (ativo) setDestinos(d); })
      .catch(err => { if (ativo) setErro(toApiError(err, 'Não foi possível carregar as empresas de destino.').message); });
    return () => { ativo = false; };
  }, [carregarDestinos]);

  const confirmar = async () => {
    if (!destinos) return;
    setEnviando(true);
    try {
      const itens = await replicar(selecionadas);
      const desmarcadas = destinos.filter(d => d.habilitada && !selecionadas.includes(d.business_unit_id));
      setResultado({ itens, desmarcadas });
      notify.success('Réplica concluída.');
    } catch (err) {
      notify.error(toApiError(err, `Erro ao replicar ${genero(entity)} ${entity.singular}.`).message);
    } finally {
      setEnviando(false);
    }
  };

  const titulo = `Replicar ${entity.singular}`;
  return (
    <AppModal
      open
      onClose={onClose}
      title={titulo}
      description={nome}
      size="lg"
      footer={resultado ? <Button onClick={onClose}>Fechar</Button> : (
        <>
          <DialogCancelButton />
          <Button onClick={() => void confirmar()} disabled={selecionadas.length === 0} loading={enviando} loadingText="Replicando...">
            {titulo}
          </Button>
        </>
      )}
    >
      {resultado ? (
        <ReplicaResultadoLista resultados={resultado.itens} desmarcadas={resultado.desmarcadas} />
      ) : erro ? (
        <ErrorState title="Não foi possível carregar as empresas de destino." description={erro} />
      ) : !destinos ? (
        <p role="status" className="text-sm text-slate-600">Carregando...</p>
      ) : destinos.length === 0 ? (
        <EmptyState compact title="Nenhuma empresa de destino disponível." />
      ) : (
        <div className="space-y-3">
          <p className="text-sm text-slate-700">
            Cada empresa marcada recebe um cadastro novo e Ativo, sem o histórico. Alterações futuras aqui não mudam as cópias.
          </p>
          <ul className="divide-y divide-slate-100 rounded-lg border border-slate-200" aria-label="Empresas de destino">
            {destinos.map(d => (
              <EmpresaCheckbox
                key={d.business_unit_id}
                id={`replica-destino-${d.business_unit_id}`}
                empresa={d}
                habilitada={d.habilitada}
                checked={selecionadas.includes(d.business_unit_id)}
                onChange={c => setSelecionadas(s => (c ? [...s, d.business_unit_id] : s.filter(x => x !== d.business_unit_id)))}
                detalhe={d.motivo ?? undefined}
              />
            ))}
          </ul>
        </div>
      )}
    </AppModal>
  );
};

/** "Replicar" do Modelo (CAT-04): a prévia por empresa, a confirmação das dependências e o resultado. */
export const ModeloReplicaModal: React.FC<{
  nome: string;
  carregarPrevia: () => Promise<ModeloReplicaPrevia[]>;
  replicar: (empresas: number[], confirmarDependencias: boolean) => Promise<ReplicaResultado[]>;
  onClose: () => void;
}> = ({ nome, carregarPrevia, replicar, onClose }) => {
  const [previa, setPrevia] = useState<ModeloReplicaPrevia[] | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [selecionadas, setSelecionadas] = useState<number[]>([]);
  const [confirmaDependencias, setConfirmaDependencias] = useState(false);
  const [enviando, setEnviando] = useState(false);
  const [resultado, setResultado] = useState<{ itens: ReplicaResultado[]; desmarcadas: EmpresaLinha[] } | null>(null);

  useEffect(() => {
    let ativo = true;
    carregarPrevia()
      .then(p => { if (ativo) setPrevia(p); })
      .catch(err => { if (ativo) setErro(toApiError(err, 'Não foi possível carregar a prévia da réplica.').message); });
    return () => { ativo = false; };
  }, [carregarPrevia]);

  const criaDependencias = useMemo(
    () => (previa ?? []).some(p => selecionadas.includes(p.business_unit_id) && p.cria.length > 0),
    [previa, selecionadas],
  );

  const confirmar = async () => {
    if (!previa) return;
    setEnviando(true);
    try {
      const itens = await replicar(selecionadas, confirmaDependencias);
      setResultado({ itens, desmarcadas: previa.filter(p => p.disponivel && !selecionadas.includes(p.business_unit_id)) });
      notify.success('Réplica concluída.');
    } catch (err) {
      notify.error(toApiError(err, 'Erro ao replicar o modelo.').message);
    } finally {
      setEnviando(false);
    }
  };

  return (
    <AppModal
      open
      onClose={onClose}
      title="Replicar modelo"
      description={nome}
      size="lg"
      footer={resultado ? <Button onClick={onClose}>Fechar</Button> : (
        <>
          <DialogCancelButton />
          <Button onClick={() => void confirmar()} disabled={selecionadas.length === 0 || (criaDependencias && !confirmaDependencias)}
            loading={enviando} loadingText="Replicando...">
            Replicar modelo
          </Button>
        </>
      )}
    >
      {resultado ? (
        <ReplicaResultadoLista resultados={resultado.itens} desmarcadas={resultado.desmarcadas} />
      ) : erro ? (
        <ErrorState title="Não foi possível carregar a prévia da réplica." description={erro} />
      ) : !previa ? (
        <p role="status" className="text-sm text-slate-600">Carregando...</p>
      ) : previa.length === 0 ? (
        <EmptyState compact title="Nenhuma empresa de destino disponível." />
      ) : (
        <div className="space-y-3">
          <p className="text-sm text-slate-700">
            O modelo é criado Ativo em cada empresa marcada. Fabricante, Tecnologia e Tipo de Ativo Ativos com o mesmo nome são reaproveitados; os que
            faltam são criados junto. Nenhum Ativo é copiado.
          </p>
          <ul className="divide-y divide-slate-100 rounded-lg border border-slate-200" aria-label="Prévia por empresa">
            {previa.map(p => (
              <EmpresaCheckbox
                key={p.business_unit_id}
                id={`replica-modelo-${p.business_unit_id}`}
                empresa={p}
                habilitada={p.disponivel}
                checked={selecionadas.includes(p.business_unit_id)}
                onChange={c => setSelecionadas(s => (c ? [...s, p.business_unit_id] : s.filter(x => x !== p.business_unit_id)))}
                detalhe={p.disponivel
                  ? (p.cria.length > 0 ? `Disponível ${p.cria.map(c => `(${c})`).join(' ')}` : 'Disponível')
                  : `Impedida: ${p.impedimentos.join('; ')}`}
              />
            ))}
          </ul>
          {criaDependencias && (
            <label className="flex items-start gap-2 text-sm text-slate-800">
              <input type="checkbox" className="mt-0.5 h-4 w-4 accent-primary" checked={confirmaDependencias}
                onChange={e => setConfirmaDependencias(e.target.checked)} />
              <span>Confirmo a criação do Fabricante, da Tecnologia e do Tipo de Ativo que faltam nas empresas marcadas.</span>
            </label>
          )}
        </div>
      )}
    </AppModal>
  );
};

// ─── "Empresas com este cadastro" (CAT-03, sugestão) ──────────────────────────

export const EmpresasComCadastroSecao: React.FC<{ carregar: () => Promise<EmpresaComCadastro[]> }> = ({ carregar }) => {
  const [empresas, setEmpresas] = useState<EmpresaComCadastro[] | null>(null);
  const [erro, setErro] = useState<string | null>(null);

  useEffect(() => {
    let ativo = true;
    carregar()
      .then(e => { if (ativo) setEmpresas(e); })
      .catch(err => { if (ativo) setErro(toApiError(err, 'Não foi possível carregar as empresas com este cadastro.').message); });
    return () => { ativo = false; };
  }, [carregar]);

  return (
    <section aria-labelledby="empresas-com-cadastro" className="border-t border-slate-200 pt-4">
      <h3 id="empresas-com-cadastro" className="text-sm font-semibold text-slate-800">Empresas com este cadastro</h3>
      {erro ? (
        <p className="mt-1 text-sm text-red-700">{erro}</p>
      ) : !empresas ? (
        <p role="status" className="mt-1 text-sm text-slate-600">Carregando...</p>
      ) : empresas.length === 0 ? (
        <p className="mt-1 text-sm text-slate-600">Nenhuma outra empresa tem este cadastro.</p>
      ) : (
        <ul className="mt-1 list-disc space-y-0.5 pl-5 text-sm text-slate-700">
          {empresas.map(e => <li key={e.business_unit_id}>{e.codigo} - {e.nome}</li>)}
        </ul>
      )}
    </section>
  );
};

/** Contagem textual de empresas ("1 empresa", "2 empresas"). */
export const empresasTexto = (n: number) => pluralize(n, 'empresa', 'empresas');
