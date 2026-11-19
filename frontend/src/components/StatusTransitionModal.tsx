import { useState } from 'react';
import { X, AlertTriangle, ArrowRight, FileText } from 'lucide-react';
import { cicloStatusLabel, cicloStatusBadgeClass, TRANSITION_ACTIONS } from '../utils/cicloStatusHelpers';
import type { TransitionTarget } from '../utils/cicloStatusHelpers';
import { baseInstaladaService } from '../services/baseInstaladaService';

export type { TransitionTarget };

// ─── Shared types ─────────────────────────────────────────────────────────────

interface BaseModalProps {
  cicloId: number;
  currentStatus: string;
  target: TransitionTarget;
  onSuccess: (newStatus: string, newSituacao: string, proximasTransicoes: any[]) => void;
  onClose: () => void;
}

const variantBtn: Record<string, string> = {
  primary: 'bg-blue-600 hover:bg-blue-700 text-white',
  success: 'bg-green-600 hover:bg-green-700 text-white',
  warning: 'bg-orange-500 hover:bg-orange-600 text-white',
  danger:  'bg-red-600 hover:bg-red-700 text-white',
  neutral: 'bg-slate-600 hover:bg-slate-700 text-white',
};

function TransitionArrow({ currentStatus, targetStatus }: { currentStatus: string; targetStatus: string }) {
  return (
    <div className="flex items-center gap-2 p-3 rounded-lg bg-slate-50 border border-slate-200">
      <span className={`inline-flex px-2.5 py-1 text-[11px] font-semibold rounded-full ${cicloStatusBadgeClass(currentStatus)}`}>
        {cicloStatusLabel(currentStatus)}
      </span>
      <ArrowRight size={14} className="text-slate-400 flex-shrink-0" />
      <span className={`inline-flex px-2.5 py-1 text-[11px] font-semibold rounded-full ${cicloStatusBadgeClass(targetStatus)}`}>
        {cicloStatusLabel(targetStatus)}
      </span>
    </div>
  );
}

function ModalShell({ title, saving, onClose, onConfirm, btnClass, btnLabel, danger, children }: {
  title: string;
  saving: boolean;
  onClose: () => void;
  onConfirm: () => void;
  btnClass: string;
  btnLabel: string;
  danger?: boolean;
  children: React.ReactNode;
}) {
  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 backdrop-blur-sm">
      <div className="bg-white rounded-xl shadow-xl w-full max-w-lg mx-4 overflow-hidden">
        <div className="flex items-center justify-between px-5 py-4 border-b border-slate-100">
          <div className="flex items-center gap-2">
            <ArrowRight size={18} className="text-primary" />
            <h2 className="text-sm font-bold text-slate-800">{title}</h2>
          </div>
          <button onClick={onClose} className="p-1 rounded-md hover:bg-slate-100 transition-colors">
            <X size={18} className="text-slate-500" />
          </button>
        </div>
        <div className="px-5 py-4 space-y-4 max-h-[70vh] overflow-y-auto">
          {children}
          {danger && (
            <div className="flex items-start gap-2 p-3 rounded-lg bg-amber-50 border border-amber-200">
              <AlertTriangle size={15} className="text-amber-500 mt-0.5 flex-shrink-0" />
              <p className="text-xs text-amber-700">Esta ação é irreversível. Após confirmar, o ciclo não poderá ser reativado.</p>
            </div>
          )}
        </div>
        <div className="flex justify-end gap-2 px-5 py-3 border-t border-slate-100 bg-slate-50">
          <button onClick={onClose} disabled={saving}
            className="px-4 py-2 text-sm font-medium text-slate-700 bg-white border border-slate-200 rounded-lg hover:bg-slate-50 transition-colors disabled:opacity-50">
            Cancelar
          </button>
          <button onClick={onConfirm} disabled={saving}
            className={`flex items-center gap-2 px-4 py-2 text-sm font-semibold rounded-lg transition-colors disabled:opacity-50 ${btnClass}`}>
            {saving && <div className="w-4 h-4 border-2 border-white/60 border-t-white rounded-full animate-spin" />}
            {saving ? 'Processando...' : btnLabel}
          </button>
        </div>
      </div>
    </div>
  );
}

// ─── SolicitarDevolucaoModal ──────────────────────────────────────────────────
// Target: EM_PROCESSO_DEVOLUCAO — only requires date and motivo.

export function SolicitarDevolucaoModal({ cicloId, currentStatus, target, onSuccess, onClose }: BaseModalProps) {
  const [motivo, setMotivo]         = useState('');
  const [dataEvento, setDataEvento] = useState(new Date().toISOString().substring(0, 10));
  const [saving, setSaving]         = useState(false);
  const [error, setError]           = useState<string | null>(null);

  const handleConfirm = async () => {
    if (!motivo.trim()) { setError('O motivo da solicitação de devolução é obrigatório.'); return; }
    setSaving(true); setError(null);
    try {
      const res = await baseInstaladaService.transicionarStatus(cicloId, {
        status: target.status, motivo: motivo.trim(), data_evento: dataEvento || undefined,
      });
      const d = res.data?.data;
      onSuccess(d.status, d.situacao, d.proximas_transicoes ?? []);
    } catch (err: any) {
      setError(err?.response?.data?.message || 'Erro ao executar a transição.');
    } finally { setSaving(false); }
  };

  return (
    <ModalShell title="Solicitar devolução" saving={saving} onClose={onClose}
      onConfirm={handleConfirm} btnClass={variantBtn.warning} btnLabel="Solicitar devolução">
      <TransitionArrow currentStatus={currentStatus} targetStatus={target.status} />
      <p className="text-xs text-slate-600">Registre a solicitação de devolução do ativo. Informe a data e o motivo. A NF de devolução será anexada posteriormente ao confirmar a devolução.</p>
      <div>
        <label className="block text-xs font-semibold text-slate-700 mb-1.5">Data do evento</label>
        <input type="date" value={dataEvento} onChange={e => setDataEvento(e.target.value)}
          className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
      </div>
      <div>
        <label className="block text-xs font-semibold text-slate-700 mb-1.5">
          Motivo da solicitação <span className="text-red-500">*</span>
        </label>
        <textarea value={motivo} rows={3} onChange={e => setMotivo(e.target.value)}
          placeholder="Descreva o motivo da solicitação de devolução (obrigatório)"
          className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-none" />
      </div>
      {error && (
        <div className="flex items-start gap-2 p-3 rounded-lg bg-red-50 border border-red-200">
          <AlertTriangle size={15} className="text-red-500 mt-0.5 flex-shrink-0" />
          <p className="text-xs text-red-700">{error}</p>
        </div>
      )}
    </ModalShell>
  );
}

// ─── ConfirmarDevolucaoModal ──────────────────────────────────────────────────
// Target: DEVOLVIDO — requires NF de Devolução number + XML.

export function ConfirmarDevolucaoModal({ cicloId, currentStatus, target, onSuccess, onClose }: BaseModalProps) {
  const [motivo, setMotivo]               = useState('');
  const [dataEvento, setDataEvento]       = useState(new Date().toISOString().substring(0, 10));
  const [nfNumero, setNfNumero]           = useState('');
  const [nfSerie, setNfSerie]             = useState('');
  const [nfDataEmissao, setNfDataEmissao] = useState('');
  const [nfChave, setNfChave]             = useState('');
  const [nfXml, setNfXml]                 = useState('');
  const [nfObservacao, setNfObservacao]   = useState('');
  const [saving, setSaving]               = useState(false);
  const [error, setError]                 = useState<string | null>(null);

  const handleConfirm = async () => {
    if (!motivo.trim())   { setError('O motivo da devolução é obrigatório.'); return; }
    if (!nfNumero.trim()) { setError('O número da NF de Devolução é obrigatório.'); return; }
    if (!nfXml.trim())    { setError('O XML da NF de Devolução é obrigatório.'); return; }
    setSaving(true); setError(null);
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
        nf_devolucao_observacao: nfObservacao.trim() || undefined,
      });
      const d = res.data?.data;
      onSuccess(d.status, d.situacao, d.proximas_transicoes ?? []);
    } catch (err: any) {
      setError(err?.response?.data?.message || 'Erro ao executar a transição.');
    } finally { setSaving(false); }
  };

  return (
    <ModalShell title="Confirmar devolução" saving={saving} onClose={onClose}
      onConfirm={handleConfirm} btnClass={variantBtn.warning} btnLabel="Confirmar devolução">
      <TransitionArrow currentStatus={currentStatus} targetStatus={target.status} />
      <p className="text-xs text-slate-600">Confirme a devolução física do ativo. Preencha a NF de Devolução/Retorno e faça o upload do XML.</p>

      <div className="grid grid-cols-2 gap-3">
        <div>
          <label className="block text-xs font-semibold text-slate-700 mb-1.5">Data do evento</label>
          <input type="date" value={dataEvento} onChange={e => setDataEvento(e.target.value)}
            className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
        </div>
        <div>
          <label className="block text-xs font-semibold text-slate-700 mb-1.5">Data de emissão da NF</label>
          <input type="date" value={nfDataEmissao} onChange={e => setNfDataEmissao(e.target.value)}
            className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
        </div>
      </div>

      <div>
        <label className="block text-xs font-semibold text-slate-700 mb-1.5">
          Motivo da devolução <span className="text-red-500">*</span>
        </label>
        <textarea value={motivo} rows={2} onChange={e => setMotivo(e.target.value)}
          placeholder="Descreva o motivo da devolução (obrigatório)"
          className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-none" />
      </div>

      {/* NF de Devolução */}
      <div className="border border-slate-200 rounded-lg p-3 space-y-3">
        <div className="flex items-center gap-1.5">
          <FileText size={14} className="text-slate-500" />
          <span className="text-xs font-bold text-slate-700">NF de Devolução/Retorno</span>
        </div>
        <div className="grid grid-cols-2 gap-3">
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1.5">
              Número da NF <span className="text-red-500">*</span>
            </label>
            <input type="text" value={nfNumero} onChange={e => setNfNumero(e.target.value)}
              placeholder="Ex: 123456"
              className="w-full px-3 py-2 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
          </div>
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1.5">Série</label>
            <input type="text" value={nfSerie} onChange={e => setNfSerie(e.target.value)}
              placeholder="Ex: 001"
              className="w-full px-3 py-2 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
          </div>
        </div>
        <div>
          <label className="block text-xs font-semibold text-slate-700 mb-1.5">Chave de acesso (44 dígitos)</label>
          <input type="text" value={nfChave} onChange={e => setNfChave(e.target.value)}
            placeholder="00000000000000000000000000000000000000000000"
            maxLength={50}
            className="w-full px-3 py-2 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 font-mono" />
        </div>
        <div>
          <label className="block text-xs font-semibold text-slate-700 mb-1.5">
            XML da NF de Devolução <span className="text-red-500">*</span>
          </label>
          <textarea value={nfXml} rows={4} onChange={e => setNfXml(e.target.value)}
            placeholder="Cole aqui o XML da nota fiscal de devolução..."
            className="w-full px-3 py-2 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-none font-mono text-[11px]" />
        </div>
        <div>
          <label className="block text-xs font-semibold text-slate-700 mb-1.5">Observação</label>
          <input type="text" value={nfObservacao} onChange={e => setNfObservacao(e.target.value)}
            placeholder="Observações sobre a NF de devolução (opcional)"
            className="w-full px-3 py-2 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
        </div>
      </div>

      {error && (
        <div className="flex items-start gap-2 p-3 rounded-lg bg-red-50 border border-red-200">
          <AlertTriangle size={15} className="text-red-500 mt-0.5 flex-shrink-0" />
          <p className="text-xs text-red-700">{error}</p>
        </div>
      )}
    </ModalShell>
  );
}

// ─── StatusTransitionModal ────────────────────────────────────────────────────
// Generic modal for all other transitions (ATIVO, EM_IMPLANTACAO, ENCERRADO, CANCELADO, etc.)

export function StatusTransitionModal({ cicloId, currentStatus, target, onSuccess, onClose }: BaseModalProps) {
  const [motivo, setMotivo]               = useState('');
  const [justificativa, setJustificativa] = useState('');
  const [dataEvento, setDataEvento]       = useState(new Date().toISOString().substring(0, 10));
  const [saving, setSaving]               = useState(false);
  const [error, setError]                 = useState<string | null>(null);

  const action = TRANSITION_ACTIONS[target.status];
  const needsMotivo = action?.requiresFields.includes('motivo') || false;
  const btnClass = variantBtn[action?.variant ?? 'primary'];

  const handleConfirm = async () => {
    if (needsMotivo && !motivo.trim()) {
      setError('O motivo é obrigatório para esta transição.');
      return;
    }
    setSaving(true); setError(null);
    try {
      const res = await baseInstaladaService.transicionarStatus(cicloId, {
        status: target.status,
        motivo:        motivo.trim() || undefined,
        justificativa: justificativa.trim() || undefined,
        data_evento:   dataEvento || undefined,
      });
      const d = res.data?.data;
      onSuccess(d.status, d.situacao, d.proximas_transicoes ?? []);
    } catch (err: any) {
      setError(err?.response?.data?.message || 'Erro ao executar a transição.');
    } finally { setSaving(false); }
  };

  return (
    <ModalShell title={action?.buttonLabel ?? 'Transição de status'} saving={saving} onClose={onClose}
      onConfirm={handleConfirm} btnClass={btnClass} btnLabel={action?.buttonLabel ?? 'Confirmar'}
      danger={action?.variant === 'danger'}>
      <TransitionArrow currentStatus={currentStatus} targetStatus={target.status} />
      {action?.description && <p className="text-xs text-slate-600">{action.description}</p>}
      <div>
        <label className="block text-xs font-semibold text-slate-700 mb-1.5">Data do evento</label>
        <input type="date" value={dataEvento} onChange={e => setDataEvento(e.target.value)}
          className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
      </div>
      <div>
        <label className="block text-xs font-semibold text-slate-700 mb-1.5">
          Motivo {needsMotivo && <span className="text-red-500">*</span>}
        </label>
        <textarea value={motivo} rows={3} onChange={e => setMotivo(e.target.value)}
          placeholder={`Descreva o motivo${needsMotivo ? ' (obrigatório)' : ' (opcional)'}`}
          className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-none" />
      </div>
      <div>
        <label className="block text-xs font-semibold text-slate-700 mb-1.5">
          Justificativa <span className="text-slate-400 font-normal">(opcional)</span>
        </label>
        <textarea value={justificativa} rows={2} onChange={e => setJustificativa(e.target.value)}
          placeholder="Informações adicionais para o histórico..."
          className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-none" />
      </div>
      {error && (
        <div className="flex items-start gap-2 p-3 rounded-lg bg-red-50 border border-red-200">
          <AlertTriangle size={15} className="text-red-500 mt-0.5 flex-shrink-0" />
          <p className="text-xs text-red-700">{error}</p>
        </div>
      )}
    </ModalShell>
  );
}

// ─── CicloActionsBar ──────────────────────────────────────────────────────────
// Dispatches to the appropriate modal based on the target status.

interface ActionsBarProps {
  cicloId: number;
  currentStatus: string;
  situacao: string;
  canUpdate: boolean;
  proximasTransicoes: TransitionTarget[];
  onTransitionSuccess: (newStatus: string, newSituacao: string, proximasTransicoes: any[]) => void;
}

export function CicloActionsBar({
  cicloId, currentStatus, situacao, canUpdate, proximasTransicoes, onTransitionSuccess,
}: ActionsBarProps) {
  const [activeTarget, setActiveTarget] = useState<TransitionTarget | null>(null);

  if (!canUpdate || situacao === 'ENCERRADO' || proximasTransicoes.length === 0) return null;

  const variantClass: Record<string, string> = {
    primary: 'bg-blue-50 text-blue-700 border border-blue-200 hover:bg-blue-100',
    success: 'bg-green-50 text-green-700 border border-green-200 hover:bg-green-100',
    warning: 'bg-orange-50 text-orange-700 border border-orange-200 hover:bg-orange-100',
    danger:  'bg-red-50 text-red-700 border border-red-200 hover:bg-red-100',
    neutral: 'bg-slate-50 text-slate-700 border border-slate-200 hover:bg-slate-100',
  };

  const handleSuccess = (newStatus: string, newSituacao: string, next: any[]) => {
    setActiveTarget(null);
    onTransitionSuccess(newStatus, newSituacao, next);
  };

  const renderModal = () => {
    if (!activeTarget) return null;
    const props = { cicloId, currentStatus, target: activeTarget, onSuccess: handleSuccess, onClose: () => setActiveTarget(null) };
    if (activeTarget.status === 'EM_PROCESSO_DEVOLUCAO') return <SolicitarDevolucaoModal {...props} />;
    if (activeTarget.status === 'DEVOLVIDO')             return <ConfirmarDevolucaoModal {...props} />;
    return <StatusTransitionModal {...props} />;
  };

  return (
    <>
      <div className="flex flex-wrap gap-1.5">
        {proximasTransicoes.map(t => {
          const action = TRANSITION_ACTIONS[t.status];
          const cls = action ? variantClass[action.variant] : variantClass.neutral;
          return (
            <button key={t.status} type="button" disabled={!t.enabled}
              title={!t.enabled ? t.reason : action?.description}
              onClick={() => t.enabled && setActiveTarget(t)}
              className={`
                inline-flex items-center gap-1 px-2.5 py-1 text-[11px] font-semibold rounded-md transition-colors
                ${t.enabled ? cls : 'bg-slate-50 text-slate-400 border border-slate-200 cursor-not-allowed opacity-60'}
              `}>
              <ArrowRight size={11} />
              {action?.buttonLabel ?? t.label}
            </button>
          );
        })}
      </div>
      {renderModal()}
    </>
  );
}
