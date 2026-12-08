import React, { useEffect, useId, useRef, useState } from 'react';
import { ArrowRight } from 'lucide-react';
import { AppModal } from './AppModal';
import { ConfirmDialog } from './ConfirmDialog';
import { SearchableSelect, type SearchableSelectOption } from './SearchableSelect';
import {
  Button, DialogCancelButton, ErrorSummary, Field, FormAlert, Input, StatusBadge, Textarea,
  type ErrorSummaryItem,
} from './ui';
import { TRANSITION_ACTIONS } from '../utils/cicloStatusHelpers';
import type { TransitionTarget } from '../utils/cicloStatusHelpers';
import { statusLabel } from '../utils/statusRegistry';
import { toDateInputValue } from '../utils/format';
import { baseInstaladaService } from '../services/baseInstaladaService';
import { lookupService } from '../services/lookupService';

export type { TransitionTarget };

// ─── Transições de status do ciclo (UX-009, UX-015, D-09, D-13) ─────────────
// Transições comuns abrem um AppModal; Encerrar e Cancelar (finais) abrem o
// ConfirmDialog destrutivo — o vermelho fica só nele.

interface BaseModalProps {
  cicloId: number;
  /** Versão do ciclo carregada pela tela (bloco B10, ABI-14): o servidor recusa se o ciclo mudou nesse meio-tempo. */
  version?: number;
  currentStatus: string;
  target: TransitionTarget;
  onSuccess: (newStatus: string, newSituacao: string, proximasTransicoes: any[]) => void;
  onClose: () => void;
}

const today = () => toDateInputValue(new Date());

/** A versão carregada vai no pedido só quando conhecida (sem ela, o servidor grava sem conferir). */
const versao = (version?: number) => (version === undefined ? {} : { version });

function apiMessage(err: any): string {
  const data = err?.response?.data;
  if (typeof data?.message === 'string' && data.message) return data.message;
  if (typeof data?.error === 'string' && data.error) return data.error;
  if (typeof data?.error?.message === 'string' && data.error.message) return data.error.message;
  return 'Não foi possível mudar o status. Tente novamente.';
}

function TransitionSummary({ currentStatus, targetStatus }: { currentStatus: string; targetStatus: string }) {
  return (
    <div className="flex flex-wrap items-center gap-2 rounded-lg border border-slate-200 bg-slate-50 p-3">
      <span className="sr-only">Status atual:</span>
      <StatusBadge domain="ciclo" status={currentStatus} />
      <ArrowRight aria-hidden="true" className="h-4 w-4 flex-shrink-0 text-slate-500" />
      <span className="sr-only">Novo status:</span>
      <StatusBadge domain="ciclo" status={targetStatus} />
    </div>
  );
}

/** Rodapé padrão: "Cancelar" (com proteção de alterações) + ação da transição. */
function ModalFooter({ formId, saving, label }: { formId: string; saving: boolean; label: string }) {
  return (
    <>
      <DialogCancelButton disabled={saving} />
      <Button type="submit" form={formId} loading={saving} loadingText="Processando...">{label}</Button>
    </>
  );
}

/** Envia o formulário do modal sem acionar formulários de fora (ex.: o drawer do ciclo). */
const submitHandler = (fn: () => void) => (e: React.FormEvent) => {
  e.preventDefault();
  e.stopPropagation();
  fn();
};

const focusById = (id?: string) => {
  if (id) setTimeout(() => document.getElementById(id)?.focus(), 0);
};

// ─── SolicitarDevolucaoModal ──────────────────────────────────────────────────
// Destino: EM_PROCESSO_DEVOLUCAO — data e motivo.

export function SolicitarDevolucaoModal({ cicloId, version, currentStatus, target, onSuccess, onClose }: BaseModalProps) {
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const formId = `form-solicitar-devolucao-${uid}`;
  const motivoId = `${formId}-motivo`;
  const [motivo, setMotivo] = useState('');
  const [dataEvento, setDataEvento] = useState(today);
  const [saving, setSaving] = useState(false);
  const [motivoError, setMotivoError] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const handleConfirm = async () => {
    if (!motivo.trim()) {
      setMotivoError('O motivo da solicitação de devolução é obrigatório.');
      focusById(motivoId);
      return;
    }
    setMotivoError(null);
    setSaving(true);
    setError(null);
    try {
      const res = await baseInstaladaService.transicionarStatus(cicloId, {
        status: target.status, motivo: motivo.trim(), data_evento: dataEvento || undefined, ...versao(version),
      });
      const d = res.data?.data;
      onSuccess(d.status, d.situacao, d.proximas_transicoes ?? []);
    } catch (err) {
      setError(apiMessage(err));
    } finally {
      setSaving(false);
    }
  };

  return (
    <AppModal
      open
      onClose={onClose}
      title="Solicitar devolução"
      description="Registre a solicitação de devolução do ativo. A NF de devolução é informada depois, ao confirmar a devolução."
      size="lg"
      isDirty={motivo.trim() !== ''}
      footer={<ModalFooter formId={formId} saving={saving} label="Solicitar devolução" />}
    >
      <form id={formId} noValidate onSubmit={submitHandler(handleConfirm)} className="space-y-4">
        <TransitionSummary currentStatus={currentStatus} targetStatus={target.status} />
        {motivoError && <ErrorSummary errors={[{ fieldId: motivoId, message: motivoError }]} />}
        {error && <FormAlert>{error}</FormAlert>}
        <Field label="Data do evento">
          <Input type="date" value={dataEvento} onChange={e => setDataEvento(e.target.value)} />
        </Field>
        <Field label="Motivo da solicitação" id={motivoId} required error={motivoError}>
          <Textarea
            value={motivo}
            rows={3}
            placeholder="Descreva o motivo da solicitação de devolução"
            onChange={e => { setMotivo(e.target.value); if (motivoError && e.target.value.trim()) setMotivoError(null); }}
          />
        </Field>
      </form>
    </AppModal>
  );
}

// ─── ConfirmarDevolucaoModal ──────────────────────────────────────────────────
// Destino: DEVOLVIDO — número e XML da NF de devolução.

type DevolucaoField = 'motivo' | 'nfNumero' | 'nfXml';

export function ConfirmarDevolucaoModal({ cicloId, version, currentStatus, target, onSuccess, onClose }: BaseModalProps) {
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const formId = `form-confirmar-devolucao-${uid}`;
  const ids: Record<DevolucaoField, string> = {
    motivo: `${formId}-motivo`,
    nfNumero: `${formId}-nf-numero`,
    nfXml: `${formId}-nf-xml`,
  };
  const [motivo, setMotivo] = useState('');
  const [dataEvento, setDataEvento] = useState(today);
  const [nfNumero, setNfNumero] = useState('');
  const [nfSerie, setNfSerie] = useState('');
  const [nfDataEmissao, setNfDataEmissao] = useState('');
  const [nfChave, setNfChave] = useState('');
  const [nfXml, setNfXml] = useState('');
  const [nfObservacao, setNfObservacao] = useState('');
  const [filialEntrada, setFilialEntrada] = useState('');
  const [filiais, setFiliais] = useState<SearchableSelectOption[]>([]);
  const [saving, setSaving] = useState(false);
  const [fieldErrors, setFieldErrors] = useState<Partial<Record<DevolucaoField, string>>>({});
  const [error, setError] = useState<string | null>(null);

  // AJ-BI-03: a filial de entrada é escolhida entre as filiais Ativas da empresa ("Código - Descrição").
  useEffect(() => {
    let cancelled = false;
    lookupService.filiais({ pageSize: 200 })
      .then(res => { if (!cancelled) setFiliais((res.data?.data ?? []).map(f => ({ value: String(f.id), label: f.label }))); })
      .catch(() => { if (!cancelled) setFiliais([]); });
    return () => { cancelled = true; };
  }, []);

  const isDirty = [motivo, nfNumero, nfSerie, nfDataEmissao, nfChave, nfXml, nfObservacao, filialEntrada].some(v => v.trim() !== '');

  const clearError = (field: DevolucaoField, value: string) => {
    if (fieldErrors[field] && value.trim()) setFieldErrors(prev => ({ ...prev, [field]: undefined }));
  };

  const handleConfirm = async () => {
    const errors: Partial<Record<DevolucaoField, string>> = {};
    if (!motivo.trim()) errors.motivo = 'O motivo da devolução é obrigatório.';
    if (!nfNumero.trim()) errors.nfNumero = 'O número da NF de devolução é obrigatório.';
    if (!nfXml.trim()) errors.nfXml = 'O XML da NF de devolução é obrigatório.';
    setFieldErrors(errors);
    const first = (['motivo', 'nfNumero', 'nfXml'] as DevolucaoField[]).find(f => errors[f]);
    if (first) { focusById(ids[first]); return; }

    setSaving(true);
    setError(null);
    try {
      const res = await baseInstaladaService.transicionarStatus(cicloId, {
        status: target.status,
        motivo: motivo.trim(),
        data_evento: dataEvento || undefined,
        nf_devolucao_numero: nfNumero.trim(),
        nf_devolucao_serie: nfSerie.trim() || undefined,
        nf_devolucao_data_emissao: nfDataEmissao || undefined,
        nf_devolucao_chave_acesso: nfChave.trim() || undefined,
        nf_devolucao_xml: nfXml.trim(),
        nf_devolucao_filial_entrada_id: filialEntrada ? Number(filialEntrada) : undefined,
        nf_devolucao_observacao: nfObservacao.trim() || undefined,
        ...versao(version),
      });
      const d = res.data?.data;
      onSuccess(d.status, d.situacao, d.proximas_transicoes ?? []);
    } catch (err) {
      setError(apiMessage(err));
    } finally {
      setSaving(false);
    }
  };

  const summary: ErrorSummaryItem[] = (['motivo', 'nfNumero', 'nfXml'] as DevolucaoField[])
    .filter(f => fieldErrors[f])
    .map(f => ({ fieldId: ids[f], message: fieldErrors[f]! }));

  return (
    <AppModal
      open
      onClose={onClose}
      title="Confirmar devolução"
      description="Confirme a devolução física do ativo e informe a NF de devolução/retorno com o XML."
      size="xl"
      isDirty={isDirty}
      footer={<ModalFooter formId={formId} saving={saving} label="Confirmar devolução" />}
    >
      <form id={formId} noValidate onSubmit={submitHandler(handleConfirm)} className="space-y-4">
        <TransitionSummary currentStatus={currentStatus} targetStatus={target.status} />
        <ErrorSummary errors={summary} />
        {error && <FormAlert>{error}</FormAlert>}

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Field label="Data do evento">
            <Input type="date" value={dataEvento} onChange={e => setDataEvento(e.target.value)} />
          </Field>
          <Field label="Data de emissão da NF" optional>
            <Input type="date" value={nfDataEmissao} onChange={e => setNfDataEmissao(e.target.value)} />
          </Field>
        </div>

        <Field label="Motivo da devolução" id={ids.motivo} required error={fieldErrors.motivo}>
          <Textarea
            value={motivo}
            rows={2}
            placeholder="Descreva o motivo da devolução"
            onChange={e => { setMotivo(e.target.value); clearError('motivo', e.target.value); }}
          />
        </Field>

        <fieldset className="space-y-4 rounded-lg border border-slate-200 p-4">
          <legend className="px-1 text-sm font-semibold text-slate-800">NF de devolução/retorno</legend>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Field label="Número da NF" id={ids.nfNumero} required error={fieldErrors.nfNumero}>
              <Input
                value={nfNumero}
                placeholder="Ex.: 123456"
                onChange={e => { setNfNumero(e.target.value); clearError('nfNumero', e.target.value); }}
              />
            </Field>
            <Field label="Série" optional>
              <Input value={nfSerie} placeholder="Ex.: 001" onChange={e => setNfSerie(e.target.value)} />
            </Field>
          </div>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Field label="Chave de acesso" optional description="44 dígitos.">
              <Input value={nfChave} maxLength={50} className="font-mono" onChange={e => setNfChave(e.target.value)} />
            </Field>
            <Field label="Filial de entrada" optional description="Só as filiais ativas da empresa.">
              <SearchableSelect
                portal
                value={filialEntrada}
                onChange={setFilialEntrada}
                options={filiais}
                placeholder="Selecione a filial"
                emptyLabel="Nenhuma filial selecionada"
              />
            </Field>
          </div>
          <Field label="XML da NF de devolução" id={ids.nfXml} required error={fieldErrors.nfXml}>
            <Textarea
              value={nfXml}
              rows={4}
              placeholder="Cole aqui o XML da nota fiscal de devolução"
              className="resize-y font-mono text-xs"
              onChange={e => { setNfXml(e.target.value); clearError('nfXml', e.target.value); }}
            />
          </Field>
          <Field label="Observação" optional>
            <Input value={nfObservacao} onChange={e => setNfObservacao(e.target.value)} />
          </Field>
        </fieldset>
      </form>
    </AppModal>
  );
}

// ─── StatusTransitionModal ────────────────────────────────────────────────────
// Demais transições (EM_IMPLANTACAO, ATIVO) e as finais (ENCERRADO, CANCELADO).

export function StatusTransitionModal({ cicloId, version, currentStatus, target, onSuccess, onClose }: BaseModalProps) {
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const formId = `form-transicao-${uid}`;
  const motivoId = `${formId}-motivo`;
  const dataId = `${formId}-data`;
  const motivoRef = useRef<HTMLTextAreaElement>(null);
  const action = TRANSITION_ACTIONS[target.status];
  // Bloco B11 (ABI-10): na passagem a Ativo, a data é a Data de Implantação — informada pelo usuário, sem assumir a de hoje.
  const isImplantacao = target.status === 'ATIVO';
  const [motivo, setMotivo] = useState('');
  const [justificativa, setJustificativa] = useState('');
  const [dataEvento, setDataEvento] = useState(isImplantacao ? '' : today());
  const [saving, setSaving] = useState(false);
  const [motivoError, setMotivoError] = useState<string | null>(null);
  const [dataError, setDataError] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const needsMotivo = action?.requiresFields.includes('motivo') ?? false;
  const isFinal = !!action?.final;
  const label = action?.buttonLabel ?? 'Mudar status';

  const submit = async (): Promise<void> => {
    if (isImplantacao && !dataEvento) {
      setDataError('Informe a Data de Implantação.');
      focusById(dataId);
      return;
    }
    setDataError(null);
    if (needsMotivo && !motivo.trim()) {
      setMotivoError('O motivo é obrigatório para esta transição.');
      setTimeout(() => motivoRef.current?.focus(), 0);
      return;
    }
    setMotivoError(null);
    setSaving(true);
    setError(null);
    try {
      const res = await baseInstaladaService.transicionarStatus(cicloId, {
        status: target.status,
        motivo: motivo.trim() || undefined,
        justificativa: justificativa.trim() || undefined,
        data_evento: dataEvento || undefined,
        ...versao(version),
      });
      const d = res.data?.data;
      onSuccess(d.status, d.situacao, d.proximas_transicoes ?? []);
    } catch (err) {
      setError(apiMessage(err));
    } finally {
      setSaving(false);
    }
  };

  const fields = (
    <>
      {error && <FormAlert>{error}</FormAlert>}
      {isImplantacao ? (
        <Field
          label="Data de Implantação"
          id={dataId}
          required
          error={dataError}
          description="A data real da instalação (o primeiro dia cobrado no OE). Não pode ser futura nem anterior à Data de Envio."
        >
          <Input type="date" value={dataEvento} onChange={e => { setDataEvento(e.target.value); if (dataError && e.target.value) setDataError(null); }} />
        </Field>
      ) : (
        <Field label="Data do evento">
          <Input type="date" value={dataEvento} onChange={e => setDataEvento(e.target.value)} />
        </Field>
      )}
      <Field label="Motivo" id={motivoId} required={needsMotivo} optional={!needsMotivo} error={motivoError}>
        <Textarea
          ref={motivoRef}
          value={motivo}
          rows={3}
          placeholder="Descreva o motivo"
          onChange={e => { setMotivo(e.target.value); if (motivoError && e.target.value.trim()) setMotivoError(null); }}
        />
      </Field>
      <Field label="Justificativa" optional>
        <Textarea
          value={justificativa}
          rows={2}
          placeholder="Informações adicionais para o histórico"
          onChange={e => setJustificativa(e.target.value)}
        />
      </Field>
    </>
  );

  if (isFinal) {
    // D-09/D-13: confirmação destrutiva, com a consequência definitiva.
    return (
      <ConfirmDialog
        open
        variant="destructive"
        title={label}
        confirmLabel={label}
        message={<>O ciclo passará de <strong>{statusLabel('ciclo', currentStatus)}</strong> para <strong>{statusLabel('ciclo', target.status)}</strong>.</>}
        consequence="final"
        loading={saving}
        onConfirm={submit}
        onCancel={onClose}
      >
        <div className="space-y-4">{fields}</div>
      </ConfirmDialog>
    );
  }

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    e.stopPropagation();
    void submit();
  };

  return (
    <AppModal
      open
      onClose={onClose}
      title={label}
      description={action?.description}
      size="lg"
      isDirty={motivo.trim() !== '' || justificativa.trim() !== '' || (isImplantacao && dataEvento !== '')}
      footer={<ModalFooter formId={formId} saving={saving} label={label} />}
    >
      <form id={formId} noValidate onSubmit={handleSubmit} className="space-y-4">
        <TransitionSummary currentStatus={currentStatus} targetStatus={target.status} />
        {(motivoError || dataError) && (
          <ErrorSummary errors={[
            ...(dataError ? [{ fieldId: dataId, message: dataError }] : []),
            ...(motivoError ? [{ fieldId: motivoId, message: motivoError }] : []),
          ]} />
        )}
        {fields}
      </form>
    </AppModal>
  );
}

// ─── CicloActionsBar ──────────────────────────────────────────────────────────
// Botões das próximas transições — todos neutros (D-09); abre o modal adequado.

interface ActionsBarProps {
  cicloId: number;
  /** Versão do ciclo carregada pela tela (bloco B10, ABI-14). */
  version?: number;
  currentStatus: string;
  situacao: string;
  canUpdate: boolean;
  /** Bloco B11 (ABI-07): o cancelamento exige base_instalada excluir — sem ela, a passagem para Cancelado não aparece. */
  canDelete?: boolean;
  proximasTransicoes: TransitionTarget[];
  onTransitionSuccess: (newStatus: string, newSituacao: string, proximasTransicoes: any[]) => void;
}

export function CicloActionsBar({
  cicloId, version, currentStatus, situacao, canUpdate, canDelete = true, proximasTransicoes, onTransitionSuccess,
}: ActionsBarProps) {
  const [activeTarget, setActiveTarget] = useState<TransitionTarget | null>(null);
  const transicoes = proximasTransicoes.filter(t => canDelete || t.status !== 'CANCELADO');

  if (!canUpdate || situacao === 'ENCERRADO' || transicoes.length === 0) return null;

  const handleSuccess = (newStatus: string, newSituacao: string, next: any[]) => {
    setActiveTarget(null);
    onTransitionSuccess(newStatus, newSituacao, next);
  };

  const renderModal = () => {
    if (!activeTarget) return null;
    const props = { cicloId, version, currentStatus, target: activeTarget, onSuccess: handleSuccess, onClose: () => setActiveTarget(null) };
    if (activeTarget.status === 'EM_PROCESSO_DEVOLUCAO') return <SolicitarDevolucaoModal {...props} />;
    if (activeTarget.status === 'DEVOLVIDO') return <ConfirmarDevolucaoModal {...props} />;
    return <StatusTransitionModal {...props} />;
  };

  return (
    <>
      <div role="group" aria-label="Mudar status do ciclo" className="flex flex-wrap gap-2">
        {transicoes.map(t => {
          const action = TRANSITION_ACTIONS[t.status];
          return (
            <Button
              key={t.status}
              variant="secondary"
              size="sm"
              disabled={!t.enabled}
              title={!t.enabled ? t.reason : action?.description}
              onClick={() => t.enabled && setActiveTarget(t)}
              leftIcon={<ArrowRight className="h-3.5 w-3.5" aria-hidden="true" />}
            >
              {action?.buttonLabel ?? t.label}
            </Button>
          );
        })}
      </div>
      {renderModal()}
    </>
  );
}
