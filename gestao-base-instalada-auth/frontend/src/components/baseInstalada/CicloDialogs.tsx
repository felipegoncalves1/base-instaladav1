import React, { useEffect, useRef, useState } from 'react';
import { AppDrawer } from '../AppDrawer';
import { ConfirmDialog } from '../ConfirmDialog';
import { SkeletonTable } from '../ui/SkeletonTable';
import { Badge, DialogCancelButton, EmptyState, Field, FormAlert, StatusBadge, Textarea, notify } from '../ui';
import { baseInstaladaService } from '../../services/baseInstaladaService';
import { MOTIVO_MOVIMENTACAO_LABELS } from '../../utils/movimentacoes';
import type { Ciclo } from '../../services/baseInstaladaService';
import { humanizeCode, statusLabel } from '../../utils/statusRegistry';
import { motivoMonitoramentoLabel, simNaoLabel, enumLabel, TIPO_CONTRATO_LABELS } from '../../utils/enumLabels';
import { formatDate, formatDateTime, formatMoney } from '../../utils/format';
import { apiErrorMessage } from './shared';
import { ConferenciaOePanel } from './ConferenciaOePanel';
import { SolicitacaoOeAviso } from './SolicitacaoOeAviso';
import { HistorySection } from '../HistoryTimeline';
import { HISTORY_FIELD_LABELS, historyFormatter } from '../historyLabels';

// ─── Detalhe do ciclo ─────────────────────────────────────────────────────────

const ACAO_LABELS: Record<string, string> = {
  criacao_ciclo: 'Ciclo criado',
  edicao_ciclo: 'Ciclo editado',
  transicao_status_ciclo: 'Status alterado',
  encerramento_ciclo: 'Ciclo encerrado',
  cancelamento_ciclo: 'Ciclo cancelado',
  tentativa_transicao_invalida: 'Tentativa de mudança de status inválida',
  tentativa_ciclo_duplicado: 'Tentativa de ciclo duplicado',
};

/** Link para outro ciclo (bloco B12): abre o detalhe dele quando a tela sabe abrir; senão, só o código. */
const LinkCiclo: React.FC<{ id: number | null | undefined; codigo: string | null | undefined; onOpen?: (id: number) => void }> = ({ id, codigo, onOpen }) => {
  const texto = codigo ?? (id ? `#${id}` : '—');
  if (!id || !onOpen) return <span className="font-mono">{texto}</span>;
  return (
    <button type="button" className="font-mono text-primary underline-offset-2 hover:underline" onClick={() => onOpen(id)}>
      {texto}
    </button>
  );
};

const Item: React.FC<{ label: string; children: React.ReactNode; wide?: boolean }> = ({ label, children, wide }) => (
  <div className={wide ? 'sm:col-span-2' : undefined}>
    <dt className="text-xs font-medium text-slate-600">{label}</dt>
    <dd className="mt-0.5 font-medium text-slate-800">{children}</dd>
  </div>
);

export interface CicloDetailDrawerProps {
  open: boolean;
  loading: boolean;
  item: Ciclo | null;
  onClose: () => void;
  /** Bloco B12: abre o detalhe de outro ciclo (origem, derivados, substituto e substituído). */
  onOpenCiclo?: (id: number) => void;
  /** Bloco B13: o usuário tem `solicitacoes_oe` consultar (o aviso de Solicitação do OE em análise leva à fila). */
  podeAbrirSolicitacoesOe?: boolean;
}

export const CicloDetailDrawer: React.FC<CicloDetailDrawerProps> = ({ open, loading, item, onClose, onOpenCiclo, podeAbrirSolicitacoesOe }) => {
  const extra = item as (Ciclo & Record<string, any>) | null;
  return (
    <AppDrawer
      open={open}
      onClose={onClose}
      title="Detalhe do ciclo"
      description="Informações completas e histórico do ciclo."
      size="lg"
      footer={<DialogCancelButton>Fechar</DialogCancelButton>}
    >
      {loading ? (
        <SkeletonTable rows={4} columns={3} compact className="border-0 shadow-none" />
      ) : !item || !extra ? (
        <EmptyState compact title="Ciclo não encontrado." description="Ele pode ter sido removido. Atualize a lista e tente de novo." />
      ) : (
        <div className="space-y-5 text-sm">
          {/* Bloco B13 (ABI-02): Solicitação do OE em análise para o ciclo ou para o Ativo dele (não bloqueia a edição). */}
          <SolicitacaoOeAviso cicloId={item.id} podeAbrirFila={podeAbrirSolicitacoesOe} />
          <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Item label="Código"><span className="font-mono">{item.ciclo_codigo}</span></Item>
            <Item label="Status e situação">
              <span className="mt-1 flex flex-wrap items-center gap-2">
                <StatusBadge domain="ciclo" status={item.status} />
                <span className="text-xs text-slate-600">Situação: <strong className="font-semibold text-slate-800">{statusLabel('situacao', item.situacao)}</strong></span>
              </span>
            </Item>
            <Item label="Ativo">
              {item.ativo_descricao ?? '—'}
              {item.numero_serie && <span className="block text-xs font-normal text-slate-600">SN: {item.numero_serie}</span>}
              {item.patrimonio && <span className="block text-xs font-normal text-slate-600">Pat: {item.patrimonio}</span>}
            </Item>
            <Item label="Cliente (loja)">
              {item.cliente_nome_fantasia || item.cliente_razao_social || '—'}
              {item.cliente_nome_fantasia && item.cliente_razao_social && (
                <span className="block text-xs font-normal text-slate-600">{item.cliente_razao_social}</span>
              )}
              {item.cliente_codigo_terceiros && (
                <span className="block text-xs font-normal text-slate-600">Código de Terceiros: {item.cliente_codigo_terceiros}</span>
              )}
              {(item.cliente_cidade || item.cliente_uf) && (
                <span className="block text-xs font-normal text-slate-600">{[item.cliente_cidade, item.cliente_uf].filter(Boolean).join('/')}</span>
              )}
            </Item>
            <Item label="Projeto">{item.codigo_projeto ? `${item.codigo_projeto} — ${item.projeto_nome ?? ''}` : '—'}</Item>
            <Item label="Contrato">
              {item.numero_contrato
                ? `${item.numero_contrato}${item.tipo_contrato ? ` (${enumLabel(TIPO_CONTRATO_LABELS, item.tipo_contrato)})` : ''}`
                : '—'}
            </Item>
            {item.numero_aditivo && <Item label="Aditivo">{item.numero_aditivo}</Item>}
            <Item label="Início e fim">
              {formatDate(item.data_inicio)} → {item.data_fim ? formatDate(item.data_fim) : 'Em aberto'}
            </Item>
            <Item label="Data de Implantação">{item.data_ativacao ? formatDate(item.data_ativacao) : 'Não informada'}</Item>
            <Item label="Monitoramento">
              {simNaoLabel(item.monitoramento)}
              {item.monitoramento === 'NAO' && item.motivo_monitoramento && (
                <span className="ml-1 font-normal text-slate-600">(motivo: {motivoMonitoramentoLabel(item.motivo_monitoramento)})</span>
              )}
            </Item>
            {item.localizacao && <Item label="Localização">{item.localizacao}</Item>}
            {item.troca_tecnica === 'SIM' && (
              <Item label="Troca técnica" wide>
                {item.ciclo_substituto_id ? (
                  <>Substitui o ciclo <LinkCiclo id={item.ciclo_substituto_id} codigo={extra.ciclo_substituido_codigo} onOpen={onOpenCiclo} />
                    {extra.ciclo_substituido_ativo_descricao ? ` (${extra.ciclo_substituido_ativo_descricao})` : ''}</>
                ) : 'Sim'}
              </Item>
            )}
            {item.substituido_por_id && (
              <Item label="Troca técnica" wide>
                Substituído pelo ciclo <LinkCiclo id={item.substituido_por_id} codigo={item.substituido_por_codigo} onOpen={onOpenCiclo} />
              </Item>
            )}
            {item.motivo_movimentacao && (
              <>
                <Item label="Ciclo de origem"><LinkCiclo id={item.ciclo_origem_id} codigo={item.ciclo_origem_codigo} onOpen={onOpenCiclo} /></Item>
                <Item label="Motivo da movimentação">{MOTIVO_MOVIMENTACAO_LABELS[item.motivo_movimentacao]}</Item>
                {item.data_saida_localidade_origem && (
                  <Item label="Data de Saída da Localidade de Origem">{formatDate(item.data_saida_localidade_origem)}</Item>
                )}
              </>
            )}
            {item.ciclos_derivados && item.ciclos_derivados.length > 0 && (
              <Item label="Ciclos que nasceram deste" wide>
                <ul className="space-y-0.5">
                  {item.ciclos_derivados.map(d => (
                    <li key={d.id} className="flex flex-wrap items-center gap-2">
                      <LinkCiclo id={d.id} codigo={d.ciclo_codigo} onOpen={onOpenCiclo} />
                      <StatusBadge domain="ciclo" status={d.status} />
                      {d.motivo_movimentacao && <span className="text-xs font-normal text-slate-600">{MOTIVO_MOVIMENTACAO_LABELS[d.motivo_movimentacao]}</span>}
                    </li>
                  ))}
                </ul>
              </Item>
            )}
            {item.observacao && <Item label="Observação" wide>{item.observacao}</Item>}
            {item.valor_amortizacao != null && <Item label="Amortização">{formatMoney(item.valor_amortizacao)}</Item>}
            {item.parcela_total != null && <Item label="Parcelas">{item.parcela_atual ?? 0}/{item.parcela_total}</Item>}
            {item.saldo_residual != null && <Item label="Saldo residual">{formatMoney(item.saldo_residual)}</Item>}
          </dl>

          {item.troca_endereco?.aviso && (
            <p role="status" className="rounded-lg border border-amber-200 bg-amber-50 px-3 py-2 text-sm font-medium text-amber-900">
              {item.troca_endereco.aviso}
            </p>
          )}
          {item.troca_endereco && !item.troca_endereco.aviso && item.troca_endereco.papel === 'DESTINO' && !item.troca_endereco.efetivada && (
            <p role="status" className="rounded-lg border border-slate-200 bg-slate-50 px-3 py-2 text-sm text-slate-700">
              Destino de uma Troca de Endereço ainda não efetivada: passa a Em implantação e a Ativo; para voltar à loja anterior, use a desistência.
            </p>
          )}

          <div className="border-t border-slate-200 pt-4">
            <ConferenciaOePanel cicloId={item.id} />
          </div>

          {item.historico && item.historico.length > 0 && (
            <section className="border-t border-slate-200 pt-4">
              <h3 className="mb-2 text-sm font-semibold text-slate-800">Histórico</h3>
              <ul className="space-y-2">
                {item.historico.map((h, idx) => (
                  <li key={h.id ?? idx} className="flex items-start gap-3">
                    <Badge tone={h.result === 'SUCCESS' ? 'success' : 'danger'}>{h.result === 'SUCCESS' ? 'Sucesso' : 'Falha'}</Badge>
                    <div className="min-w-0 flex-1">
                      <span className="font-medium text-slate-800">{ACAO_LABELS[h.action] ?? humanizeCode(h.action)}</span>
                      <span className="ml-2 text-slate-600">por {h.usuario}</span>
                      <span className="ml-2 text-slate-600">{formatDateTime(h.data_hora, '')}</span>
                    </div>
                  </li>
                ))}
              </ul>
            </section>
          )}

          <HistorySection
            resource="base-instalada"
            recordId={item.id}
            fieldLabels={HISTORY_FIELD_LABELS['base-instalada']}
            formatValue={historyFormatter('base-instalada')}
          />
        </div>
      )}
    </AppDrawer>
  );
};

// ─── Encerrar ciclo (D-09, D-13: vermelho só no diálogo; ação definitiva) ────
// Bloco B11 (ABI-07): o encerramento é a passagem para Encerrado pela máquina de
// estados (com o histórico de status) — sem escolha de status final; a devolução é
// a passagem a Devolvido e o cancelamento, a ação Cancelar.

export interface CicloAlvo {
  id: number;
  ciclo_codigo: string;
  /** Versão do ciclo carregada pela tela (bloco B10, ABI-14), quando conhecida. */
  version?: number;
}

interface EncerrarState {
  motivo: string;
  observacao: string;
}

const EMPTY_ENCERRAR: EncerrarState = { motivo: '', observacao: '' };

export const EncerrarCicloDialog: React.FC<{
  ciclo: CicloAlvo | null;
  onClose: () => void;
  onDone: () => void;
}> = ({ ciclo, onClose, onDone }) => {
  const [form, setForm] = useState<EncerrarState>(EMPTY_ENCERRAR);
  const [motivoError, setMotivoError] = useState<string | null>(null);
  const [apiError, setApiError] = useState<string | null>(null);
  const motivoRef = useRef<HTMLTextAreaElement>(null);

  useEffect(() => {
    if (ciclo) {
      setForm(EMPTY_ENCERRAR);
      setMotivoError(null);
      setApiError(null);
    }
  }, [ciclo]);

  const handleConfirm = () => {
    if (!ciclo) return;
    if (!form.motivo.trim()) {
      setMotivoError('Motivo de encerramento é obrigatório.');
      motivoRef.current?.focus();
      return;
    }
    setMotivoError(null);
    setApiError(null);
    return baseInstaladaService.encerrar(ciclo.id, {
      motivoEncerramento: form.motivo.trim(),
      observacao: form.observacao.trim() || undefined,
      ...(ciclo.version === undefined ? {} : { version: ciclo.version }),
    }).then(() => {
      notify.success('Ciclo encerrado.');
      onDone();
    }).catch(err => {
      setApiError(apiErrorMessage(err, 'Não foi possível encerrar o ciclo.'));
    });
  };

  return (
    <ConfirmDialog
      open={ciclo !== null}
      variant="destructive"
      title="Encerrar ciclo"
      confirmLabel="Encerrar ciclo"
      message={<>O ciclo <strong className="font-mono">{ciclo?.ciclo_codigo}</strong> passará para <strong>Encerrado</strong>.</>}
      consequence="final"
      onConfirm={handleConfirm}
      onCancel={onClose}
    >
      <div className="space-y-4">
        {apiError && <FormAlert>{apiError}</FormAlert>}
        <Field label="Motivo do encerramento" required error={motivoError}>
          <Textarea
            ref={motivoRef}
            rows={2}
            maxLength={500}
            value={form.motivo}
            placeholder="Descreva o motivo do encerramento"
            onChange={e => {
              setForm(f => ({ ...f, motivo: e.target.value }));
              if (motivoError && e.target.value.trim()) setMotivoError(null);
            }}
          />
        </Field>
        <Field label="Observação" optional>
          <Textarea rows={2} value={form.observacao} onChange={e => setForm(f => ({ ...f, observacao: e.target.value }))} />
        </Field>
      </div>
    </ConfirmDialog>
  );
};

// ─── Cancelar ciclo ───────────────────────────────────────────────────────────
// Bloco B11 (ABI-07): o cancelamento é a passagem para Cancelado (só em Pendente e
// Em implantação, com motivo); o ciclo continua visível na consulta.

export const CancelarCicloDialog: React.FC<{
  ciclo: CicloAlvo | null;
  onClose: () => void;
  onDone: () => void;
}> = ({ ciclo, onClose, onDone }) => {
  const [motivo, setMotivo] = useState('');
  const [motivoError, setMotivoError] = useState<string | null>(null);
  const [apiError, setApiError] = useState<string | null>(null);
  const motivoRef = useRef<HTMLTextAreaElement>(null);

  useEffect(() => {
    if (ciclo) {
      setMotivo('');
      setMotivoError(null);
      setApiError(null);
    }
  }, [ciclo]);

  const handleConfirm = () => {
    if (!ciclo) return;
    if (!motivo.trim()) {
      setMotivoError('Informe o motivo do cancelamento.');
      motivoRef.current?.focus();
      return;
    }
    setMotivoError(null);
    setApiError(null);
    return baseInstaladaService.cancelar(ciclo.id, {
      motivo: motivo.trim(),
      ...(ciclo.version === undefined ? {} : { version: ciclo.version }),
    })
      .then(() => { notify.success('Ciclo cancelado.'); onDone(); })
      .catch(err => { setApiError(apiErrorMessage(err, 'Não foi possível cancelar o ciclo.')); });
  };

  return (
    <ConfirmDialog
      open={ciclo !== null}
      variant="destructive"
      title="Cancelar ciclo"
      confirmLabel="Cancelar ciclo"
      message={<>O ciclo <strong className="font-mono">{ciclo?.ciclo_codigo}</strong> passará para <strong>Cancelado</strong> e continuará visível na consulta.</>}
      consequence="final"
      onConfirm={handleConfirm}
      onCancel={onClose}
    >
      <div className="space-y-4">
        {apiError && <FormAlert>{apiError}</FormAlert>}
        <Field label="Motivo do cancelamento" required error={motivoError}>
          <Textarea
            ref={motivoRef}
            rows={2}
            maxLength={500}
            value={motivo}
            placeholder="Descreva o motivo do cancelamento"
            onChange={e => { setMotivo(e.target.value); if (motivoError && e.target.value.trim()) setMotivoError(null); }}
          />
        </Field>
      </div>
    </ConfirmDialog>
  );
};
