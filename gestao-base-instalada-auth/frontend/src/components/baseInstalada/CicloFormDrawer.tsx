import React, { useEffect, useMemo, useRef, useState } from 'react';
import { z } from 'zod';
import type { FieldErrors } from 'react-hook-form';
import { ChevronDown, FileText, Info, X } from 'lucide-react';
import { AppDrawer } from '../AppDrawer';
import { SearchableSelect, type SearchableSelectOption } from '../SearchableSelect';
import { AsyncSelect } from '../AsyncSelect';
import { CicloActionsBar } from '../StatusTransitionModal';
import {
  Button, DialogCancelButton, Form, FormErrorSummary, FormField, FormRootError, IconButton, Input, Select,
  Spinner, StatusBadge, Textarea, notify, useZodForm,
  applyApiErrors,
} from '../ui';
import api from '../../services/api';
import { baseInstaladaService } from '../../services/baseInstaladaService';
import type { Ciclo, CreateCicloPayload, UpdateCicloPayload } from '../../services/baseInstaladaService';
import { filialLabel } from '../../services/filiaisService';
import { projetosService } from '../../services/projetosService';
import { contratosService } from '../../services/contratosService';
import { lookupService, type LookupOption } from '../../services/lookupService';
import type { Ativo } from '../../services/ativosService';
import { maskBRL, numberToBRL, parseBRL } from '../../utils/masks';
import {
  MOTIVO_MONITORAMENTO_OPTIONS, SIM_NAO_OPTIONS, STATUS_OPERACIONAL_OPTIONS, TIPO_CONTRATO_LABELS, enumLabel,
} from '../../utils/enumLabels';
import { statusLabel, statusOptions } from '../../utils/statusRegistry';
import { getLocalNextTransitions } from '../../utils/cicloStatusHelpers';
import { formatDate, toDateInputValue } from '../../utils/format';
import { useDebouncedValue } from '../../hooks/useDebouncedValue';
import { offerReloadOnConflict, useRecordVersion } from '../../hooks/useRecordVersion';
import { cn } from '../../lib/utils';
import { apiErrorMessage, openDanfe } from './shared';

// ─── Formulário de ciclo (UX-007, UX-014, UX-015, UX-020, UX-021, D-14) ─────
// Seções recolhíveis, validação completa com erro junto ao campo e foco no
// primeiro inválido, "Descartar alterações?" ao fechar com mudanças.
// Bloco B08 (AJ-BI-01): a ordem é Projeto → Contrato → Cliente (loja); a loja é
// buscada no servidor entre as Ativas com Vínculo de Cliente vigente na data, no
// Projeto, sem Contrato ou com o Contrato escolhido. A Localidade saiu.

export const MOTIVO_OBRIGATORIO = 'Informe o motivo quando o monitoramento for “Não”.';

const FIELDS = [
  'ativo_id', 'cliente_id', 'projeto_id', 'contrato_id', 'status', 'status_operacional',
  'data_inicio', 'monitoramento', 'motivo_monitoramento', 'id_pricing', 'numero_serial_logico', 'observacao',
  'nf_saida', 'nf_saida_serie', 'data_nf_saida', 'filial_saida_id', 'chave_acesso_nf_saida', 'observacao_fiscal',
  'xml_nf', 'nf_devolucao', 'valor_amortizacao', 'saldo_residual', 'parcela_total', 'parcela_atual',
  'troca_tecnica', 'ciclo_substituto_id', 'localizacao', 'aditivo_id', 'data_ativacao',
] as const;

type FieldName = (typeof FIELDS)[number];
export type CicloFormValues = Record<FieldName, string>;

/** Status de Ativo em diante (bloco B11, ABI-10): a Data de Implantação é do ciclo que já passou a Ativo. */
const DE_ATIVO_EM_DIANTE = ['ATIVO', 'EM_MOVIMENTACAO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO'];

function makeCicloSchema(requireDataInicio: boolean, isEdit = false, hasProject = false, implantacaoGravada = false) {
  const shape = Object.fromEntries(FIELDS.map(name => [name, z.string()])) as Record<FieldName, z.ZodString>;
  return z.object(shape).superRefine((v, ctx) => {
    if (!v.ativo_id) ctx.addIssue({ code: 'custom', path: ['ativo_id'], message: 'Ativo é obrigatório.' });
    // Bloco B11 (ABI-10): os campos obrigatórios do status de destino, como o servidor (Pendente e Em implantação: Projeto; Ativo: loja, Contrato e
    // a Data de Implantação, informada pelo usuário).
    const rotulo = statusLabel('ciclo', v.status);
    if (!isEdit && !hasProject && !v.projeto_id) {
      ctx.addIssue({ code: 'custom', path: ['projeto_id'], message: `Projeto é obrigatório para ${rotulo}.` });
    }
    if (!isEdit && v.status === 'ATIVO') {
      if (!v.cliente_id) ctx.addIssue({ code: 'custom', path: ['cliente_id'], message: 'Cliente (loja) é obrigatório para Ativo.' });
      if (!v.contrato_id) ctx.addIssue({ code: 'custom', path: ['contrato_id'], message: 'Contrato é obrigatório para Ativo.' });
    }
    // Na edição, a Data de Implantação gravada não pode ser apagada (Ativo e Em movimentação); o ciclo antigo sem ela continua editável — a
    // falta aparece no painel "Conferência para o OE".
    const exigeImplantacao = isEdit
      ? implantacaoGravada && (v.status === 'ATIVO' || v.status === 'EM_MOVIMENTACAO')
      : v.status === 'ATIVO';
    if (exigeImplantacao && !v.data_ativacao) {
      ctx.addIssue({ code: 'custom', path: ['data_ativacao'], message: `Data de Implantação é obrigatória para ${rotulo}.` });
    }
    if (requireDataInicio && !v.data_inicio) {
      ctx.addIssue({ code: 'custom', path: ['data_inicio'], message: 'Data de início é obrigatória.' });
    }
    if (v.monitoramento === 'NAO' && !v.motivo_monitoramento) {
      ctx.addIssue({ code: 'custom', path: ['motivo_monitoramento'], message: MOTIVO_OBRIGATORIO });
    }
    if (v.troca_tecnica === 'SIM' && !v.ciclo_substituto_id) {
      ctx.addIssue({ code: 'custom', path: ['ciclo_substituto_id'], message: 'Selecione o equipamento ou ciclo substituído.' });
    }
  });
}

const EMPTY_VALUES = Object.fromEntries(FIELDS.map(name => [name, ''])) as CicloFormValues;

/** Novo ciclo: status Pendente, operacional "Alocado" (D-14), monitoramento "Não" e motivo vazio (UX-021). */
const CREATE_DEFAULTS: CicloFormValues = {
  ...EMPTY_VALUES,
  status: 'PENDENTE',
  status_operacional: 'ALOCADO',
  monitoramento: 'NAO',
  troca_tecnica: 'NAO',
};

const idOrEmpty = (v: number | null | undefined) => (v ? String(v) : '');

function valuesFromCiclo(c: Ciclo): CicloFormValues {
  return {
    ...EMPTY_VALUES,
    ativo_id: idOrEmpty(c.ativo_id),
    cliente_id: idOrEmpty(c.cliente_id),
    projeto_id: idOrEmpty(c.projeto_id),
    contrato_id: idOrEmpty(c.contrato_id),
    aditivo_id: idOrEmpty(c.aditivo_id),
    data_ativacao: toDateInputValue(c.data_ativacao),
    id_pricing: c.id_pricing ?? '',
    numero_serial_logico: c.numero_serial_logico ?? '',
    status: c.status ?? 'PENDENTE',
    status_operacional: c.status_operacional ?? '',
    monitoramento: c.monitoramento ?? 'NAO',
    // D-14: o legado "UBS" passou a ser "USB".
    motivo_monitoramento: c.motivo_monitoramento === 'UBS' ? 'USB' : (c.motivo_monitoramento ?? ''),
    data_inicio: toDateInputValue(c.data_inicio),
    nf_saida: c.nf_saida ?? '',
    nf_saida_serie: c.nf_saida_serie ?? '',
    filial_saida_id: idOrEmpty(c.filial_saida_id),
    data_nf_saida: toDateInputValue(c.data_nf_saida),
    chave_acesso_nf_saida: c.chave_acesso_nf_saida ?? '',
    observacao_fiscal: c.observacao_fiscal ?? '',
    xml_nf: c.xml_nf ?? '',
    nf_devolucao: c.nf_devolucao ?? '',
    troca_tecnica: c.troca_tecnica ?? 'NAO',
    ciclo_substituto_id: idOrEmpty(c.ciclo_substituto_id),
    observacao: c.observacao ?? '',
    localizacao: c.localizacao ?? '',
    valor_amortizacao: numberToBRL(c.valor_amortizacao),
    saldo_residual: numberToBRL(c.saldo_residual),
    parcela_total: c.parcela_total != null ? String(c.parcela_total) : '',
    parcela_atual: c.parcela_atual != null ? String(c.parcela_atual) : '',
  };
}

const optNumber = (v: string) => (v ? Number(v) : undefined);
const nullNumber = (v: string) => (v ? Number(v) : null);

function buildCreatePayload(v: CicloFormValues, projectId?: number): CreateCicloPayload {
  return {
    ativo_id: Number(v.ativo_id),
    cliente_id: optNumber(v.cliente_id),
    projeto_id: projectId ?? optNumber(v.projeto_id),
    contrato_id: optNumber(v.contrato_id),
    id_pricing: v.id_pricing || undefined,
    numero_serial_logico: v.numero_serial_logico || undefined,
    status: v.status,
    status_operacional: v.status_operacional || undefined,
    monitoramento: v.monitoramento,
    motivo_monitoramento: v.monitoramento === 'NAO' ? v.motivo_monitoramento : undefined,
    nf_saida: v.nf_saida || undefined,
    nf_saida_serie: v.nf_saida_serie || undefined,
    filial_saida_id: optNumber(v.filial_saida_id),
    data_nf_saida: v.data_nf_saida || undefined,
    chave_acesso_nf_saida: v.chave_acesso_nf_saida || undefined,
    observacao_fiscal: v.observacao_fiscal || undefined,
    xml_nf: v.xml_nf || undefined,
    nf_devolucao: v.nf_devolucao || undefined,
    troca_tecnica: v.troca_tecnica,
    ciclo_substituto_id: v.troca_tecnica === 'SIM' ? optNumber(v.ciclo_substituto_id) : undefined,
    observacao: v.observacao || undefined,
    localizacao: v.localizacao || undefined,
    valor_amortizacao: parseBRL(v.valor_amortizacao) ?? undefined,
    parcela_total: optNumber(v.parcela_total),
    parcela_atual: optNumber(v.parcela_atual),
    saldo_residual: parseBRL(v.saldo_residual) ?? undefined,
    data_inicio: v.data_inicio || undefined,
    aditivo_id: optNumber(v.aditivo_id),
    data_ativacao: v.status === 'ATIVO' ? v.data_ativacao || undefined : undefined,
  };
}

function buildUpdatePayload(v: CicloFormValues, projectId?: number, implantacaoGravada?: string | null): UpdateCicloPayload {
  return {
    status: v.status,
    status_operacional: v.status_operacional || null,
    monitoramento: v.monitoramento,
    motivo_monitoramento: v.monitoramento === 'NAO' ? v.motivo_monitoramento : null,
    nf_saida: v.nf_saida || null,
    nf_saida_serie: v.nf_saida_serie || null,
    filial_saida_id: nullNumber(v.filial_saida_id),
    data_nf_saida: v.data_nf_saida || null,
    chave_acesso_nf_saida: v.chave_acesso_nf_saida || null,
    observacao_fiscal: v.observacao_fiscal || null,
    xml_nf: v.xml_nf || null,
    nf_devolucao: v.nf_devolucao || null,
    troca_tecnica: v.troca_tecnica,
    ciclo_substituto_id: v.troca_tecnica === 'SIM' ? nullNumber(v.ciclo_substituto_id) : null,
    observacao: v.observacao || null,
    localizacao: v.localizacao || null,
    valor_amortizacao: parseBRL(v.valor_amortizacao),
    parcela_total: nullNumber(v.parcela_total),
    parcela_atual: nullNumber(v.parcela_atual),
    saldo_residual: parseBRL(v.saldo_residual),
    cliente_id: optNumber(v.cliente_id),
    projeto_id: projectId ?? optNumber(v.projeto_id),
    contrato_id: optNumber(v.contrato_id),
    aditivo_id: nullNumber(v.aditivo_id),
    // A Data de Implantação só é corrigível no ciclo de Ativo em diante (antes, ela chega na passagem a Ativo); vai só quando muda.
    ...(DE_ATIVO_EM_DIANTE.includes(v.status) && v.data_ativacao !== toDateInputValue(implantacaoGravada)
      ? { data_ativacao: v.data_ativacao || null }
      : {}),
  };
}

/** Rótulo da loja como o servidor manda na lista ("código — Nome Fantasia — cidade"): o da loja já gravada no ciclo em edição. */
function lojaDoCiclo(c: Ciclo | null): string | undefined {
  if (!c?.cliente_id) return undefined;
  const partes = [c.cliente_codigo_terceiros, c.cliente_nome_fantasia || c.cliente_razao_social, c.cliente_cidade].filter(Boolean);
  return partes.length > 0 ? partes.join(' — ') : `#${c.cliente_id}`;
}

const hojeIso = () => toDateInputValue(new Date().toISOString());

// ─── Seções recolhíveis (disclosure) ──────────────────────────────────────────

type SectionId = 'ciclo' | 'nf' | 'devolucao' | 'financeiro' | 'troca';

const FIELD_SECTION: Partial<Record<FieldName, SectionId>> = {
  nf_saida: 'nf', nf_saida_serie: 'nf', data_nf_saida: 'nf', filial_saida_id: 'nf', observacao_fiscal: 'nf', xml_nf: 'nf',
  valor_amortizacao: 'financeiro', saldo_residual: 'financeiro', parcela_total: 'financeiro', parcela_atual: 'financeiro',
  troca_tecnica: 'troca', ciclo_substituto_id: 'troca',
};

const sectionOf = (name: FieldName): SectionId => FIELD_SECTION[name] ?? 'ciclo';

function initialSections(values: CicloFormValues | null): Record<SectionId, boolean> {
  // Cadastro: só "Ciclo" aberta. Edição: seções com dados já abertas.
  const has = (...names: FieldName[]) => !!values && names.some(n => !!values[n]);
  return {
    ciclo: true,
    nf: has('nf_saida', 'nf_saida_serie', 'data_nf_saida', 'filial_saida_id', 'observacao_fiscal', 'xml_nf'),
    devolucao: true,
    financeiro: has('valor_amortizacao', 'saldo_residual', 'parcela_total', 'parcela_atual'),
    troca: !!values && values.troca_tecnica === 'SIM',
  };
}

const FormSection: React.FC<{
  id: string;
  title: string;
  summary?: string;
  open: boolean;
  onToggle: () => void;
  children: React.ReactNode;
}> = ({ id, title, summary, open, onToggle, children }) => (
  <section className="rounded-xl border border-slate-200 bg-white">
    <h3>
      <button
        type="button"
        aria-expanded={open}
        aria-controls={`${id}-conteudo`}
        onClick={onToggle}
        className="flex w-full items-center justify-between gap-3 rounded-xl px-4 py-3 text-left hover:bg-slate-50"
      >
        <span className="min-w-0">
          <span className="block text-base font-semibold text-slate-800">{title}</span>
          {summary && <span className="block text-xs font-normal text-slate-600">{summary}</span>}
        </span>
        <ChevronDown aria-hidden="true" className={cn('h-4 w-4 flex-shrink-0 text-slate-500 transition-transform', open && 'rotate-180')} />
      </button>
    </h3>
    <div id={`${id}-conteudo`} hidden={!open} className="space-y-4 border-t border-slate-200 px-4 py-4">
      {children}
    </div>
  </section>
);

const Grid: React.FC<{ children: React.ReactNode }> = ({ children }) => (
  <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">{children}</div>
);

const ReadOnlyItem: React.FC<{ label: string; children: React.ReactNode; wide?: boolean }> = ({ label, children, wide }) => (
  <div className={wide ? 'sm:col-span-2' : undefined}>
    <dt className="text-xs font-medium text-slate-600">{label}</dt>
    <dd className="mt-0.5 text-sm text-slate-800">{children}</dd>
  </div>
);

// ─── Componente ───────────────────────────────────────────────────────────────

interface CicloSubstituivel {
  id: number;
  label: string;
  meta: Record<string, any>;
}

export interface CicloFormDrawerProps {
  open: boolean;
  /** Ciclo em edição; ausente = novo ciclo. */
  ciclo: Ciclo | null;
  /** Ativo já escolhido ao abrir um novo ciclo a partir do detalhe do ativo. */
  prefilledAtivoId?: number | null;
  ativos: Ativo[];
  /** Projeto fixo (tela por projeto): sem escolha de projeto; contratos vêm do projeto. */
  project?: { id: number; codigo_projeto: string; nome_projeto: string } | null;
  projectContratos?: { id: number; numero_contrato: string; tipo?: string }[];
  loadingProjectContratos?: boolean;
  requireDataInicio?: boolean;
  canUpdate: boolean;
  /** Bloco B11 (ABI-07): a passagem para Cancelado só aparece com base_instalada excluir. */
  canDelete?: boolean;
  onClose: () => void;
  onSaved: () => void;
  /** Status alterado por uma transição feita dentro do formulário. */
  onStatusChanged: () => void;
}

export const CicloFormDrawer: React.FC<CicloFormDrawerProps> = ({
  open, ciclo, prefilledAtivoId, ativos, project, projectContratos = [],
  loadingProjectContratos, requireDataInicio = false, canUpdate, canDelete = true, onClose, onSaved, onStatusChanged,
}) => {
  const isEdit = !!ciclo;
  // Bloco B12 (ABI-17): a referência ao ciclo substituído da troca técnica é fixa.
  const trocaFixa = isEdit && ciclo?.troca_tecnica === 'SIM' && !!ciclo?.ciclo_substituto_id;
  const formId = 'form-ciclo';
  // Bloco B11 (ABI-10): a Data de Implantação gravada (a do detalhe, quando já carregado).
  const [implantacaoGravada, setImplantacaoGravada] = useState<string | null>(null);
  useEffect(() => { setImplantacaoGravada(ciclo?.data_ativacao ?? null); }, [ciclo]);
  const schema = useMemo(() => makeCicloSchema(requireDataInicio, isEdit, !!project, !!implantacaoGravada),
    [requireDataInicio, isEdit, project, implantacaoGravada]);
  const form = useZodForm(schema, { defaultValues: CREATE_DEFAULTS });
  const { watch, setValue, getValues, reset, resetField, setFocus, formState } = form;

  const [sections, setSections] = useState(() => initialSections(null));
  const toggleSection = (id: SectionId) => setSections(s => ({ ...s, [id]: !s[id] }));

  // Listas dependentes do projeto (AJ-BI-01: Projeto → Contrato → loja)
  const [projetos, setProjetos] = useState<SearchableSelectOption[]>([]);
  const [loadingProjetos, setLoadingProjetos] = useState(false);
  const [contratos, setContratos] = useState<SearchableSelectOption[]>([]);
  const [loadingContratos, setLoadingContratos] = useState(false);
  // Bloco B11 (ABI-13): os Aditivos do Contrato escolhido (o ciclo fica no Contrato de origem).
  const [aditivos, setAditivos] = useState<SearchableSelectOption[]>([]);
  const [loadingAditivos, setLoadingAditivos] = useState(false);
  const [filiais, setFiliais] = useState<SearchableSelectOption[]>([]);

  // NF-e
  const [parsingXml, setParsingXml] = useState(false);
  const [loadingDanfe, setLoadingDanfe] = useState(false);

  // Ciclo substituído (busca assíncrona)
  const [substQuery, setSubstQuery] = useState('');
  const [substResults, setSubstResults] = useState<CicloSubstituivel[]>([]);
  const [substLoading, setSubstLoading] = useState(false);
  const [substSelected, setSubstSelected] = useState<CicloSubstituivel | null>(null);
  const substTypedRef = useRef(false);
  const debouncedSubst = useDebouncedValue(substQuery);

  const [ativoId, projetoId, contratoId, dataInicio, status, monitoramento, trocaTecnica, xmlNf, nfSaida, nfSerie, dataNf] = watch([
    'ativo_id', 'projeto_id', 'contrato_id', 'data_inicio', 'status', 'monitoramento', 'troca_tecnica', 'xml_nf', 'nf_saida',
    'nf_saida_serie', 'data_nf_saida',
  ]);

  // Ao abrir: valores do ciclo (edição) ou padrões do cadastro.
  useEffect(() => {
    if (!open) return;
    const values = ciclo
      ? valuesFromCiclo(ciclo)
      : { ...CREATE_DEFAULTS, ativo_id: prefilledAtivoId ? String(prefilledAtivoId) : '' };
    reset(values);
    setSections(initialSections(ciclo ? values : null));
    substTypedRef.current = false;
    setSubstResults([]);
    if (ciclo?.ciclo_substituto_id) {
      const label = `ID: ${ciclo.ciclo_substituto_id}`;
      setSubstQuery(label);
      setSubstSelected({ id: ciclo.ciclo_substituto_id, label, meta: {} });
    } else {
      setSubstQuery('');
      setSubstSelected(null);
    }
  }, [open, ciclo, prefilledAtivoId, reset]);

  // Conflito de edição: a linha da lista não traz a versão → lê no ciclo completo. O ciclo completo também traz os
  // dados fiscais (a filial de saída gravada, com a situação, e a NF de devolução — AJ-BI-03): os campos que a linha da
  // lista não traz e que o usuário ainda não mexeu recebem os valores dele (sem a filial, salvar apagaria a gravada).
  const recordVersion = useRecordVersion();
  const cicloId = ciclo?.id;
  const [detalhe, setDetalhe] = useState<Ciclo | null>(null);
  useEffect(() => {
    recordVersion.clear();
    setDetalhe(null);
    if (!open || !cicloId) return;
    let cancelled = false;
    Promise.resolve()
      .then(() => baseInstaladaService.getById(cicloId))
      .then(res => {
        const fresh = res?.data?.data;
        if (cancelled || !fresh) return;
        recordVersion.remember(fresh);
        setDetalhe(fresh);
        if (fresh.data_ativacao !== undefined) setImplantacaoGravada(fresh.data_ativacao ?? null);
        if (ciclo) {
          // Os campos que a linha da lista já traz continuam os dela (o formulário abriu com eles); o detalhe completa os ausentes.
          const daLista = Object.fromEntries(Object.entries(ciclo).filter(([, v]) => v !== undefined));
          const values = valuesFromCiclo({ ...fresh, ...daLista } as Ciclo);
          reset(values, { keepDirtyValues: true });
          setSections(s => ({ ...s, nf: s.nf || initialSections(values).nf }));
        }
      })
      .catch(() => undefined);
    return () => { cancelled = true; };
  }, [open, cicloId, recordVersion]);

  /** "Recarregar" depois de um conflito: traz o ciclo atual para o formulário. */
  const reloadCurrent = async (id: number) => {
    try {
      const res = await baseInstaladaService.getById(id);
      const fresh = res?.data?.data;
      if (!fresh) return;
      reset(valuesFromCiclo(fresh));
      recordVersion.remember(fresh);
      setDetalhe(fresh);
      setImplantacaoGravada(fresh.data_ativacao ?? null);
      notify.info('Versão atual carregada. Refaça as alterações e salve de novo.');
    } catch (err) {
      notify.error(apiErrorMessage(err, 'Não foi possível recarregar o ciclo.'));
    }
  };

  // Projetos Ativos da empresa (os permitidos); o do ciclo em edição aparece mesmo que não esteja mais Ativo.
  useEffect(() => {
    if (!open || project) return;
    let cancelled = false;
    setLoadingProjetos(true);
    projetosService.list({ status: 'ATIVO', pageSize: 200 })
      .then(res => {
        if (cancelled) return;
        const opts: SearchableSelectOption[] = (res.data?.data?.data ?? [])
          .map((p: { id: number; codigo_projeto: string; nome_projeto: string }) => ({ value: String(p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }));
        if (ciclo?.projeto_id && !opts.some(o => o.value === String(ciclo.projeto_id))) {
          opts.push({ value: String(ciclo.projeto_id), label: [ciclo.codigo_projeto, ciclo.projeto_nome].filter(Boolean).join(' — ') || `#${ciclo.projeto_id}` });
        }
        setProjetos(opts);
      })
      .catch(() => { if (!cancelled) setProjetos([]); })
      .finally(() => { if (!cancelled) setLoadingProjetos(false); });
    return () => { cancelled = true; };
  }, [open, project, ciclo]);

  // Contratos do Projeto escolhido; o do ciclo em edição aparece mesmo que não esteja mais Ativo.
  useEffect(() => {
    if (!open || project) return;
    if (!projetoId) { setContratos([]); return; }
    let cancelled = false;
    setContratos([]);
    setLoadingContratos(true);
    // Bloco B11 (ABI-13): o Contrato do ciclo só do tipo Contrato (o Aditivo vai no campo próprio).
    contratosService.list({ projeto_id: Number(projetoId), status: 'ATIVO', tipo: 'CONTRATO', pageSize: 200 })
      .then(res => {
        if (cancelled) return;
        const opts: SearchableSelectOption[] = (res.data?.data?.data ?? []).map((c: { id: number; numero_contrato: string; tipo?: string }) => ({
          value: String(c.id),
          label: `${c.numero_contrato}${c.tipo ? ` (${enumLabel(TIPO_CONTRATO_LABELS, c.tipo)})` : ''}`,
        }));
        if (ciclo?.contrato_id && String(ciclo.projeto_id) === projetoId && !opts.some(o => o.value === String(ciclo.contrato_id))) {
          opts.push({ value: String(ciclo.contrato_id), label: ciclo.numero_contrato ?? `#${ciclo.contrato_id}` });
        }
        setContratos(opts);
      })
      .catch(() => { if (!cancelled) setContratos([]); })
      .finally(() => { if (!cancelled) setLoadingContratos(false); });
    return () => { cancelled = true; };
  }, [open, project, projetoId, ciclo]);

  // Bloco B11 (ABI-13): os Aditivos (Ativos) do Contrato escolhido; o do ciclo em edição aparece mesmo que não esteja mais na lista.
  useEffect(() => {
    if (!open) return;
    if (!contratoId) { setAditivos([]); return; }
    let cancelled = false;
    setLoadingAditivos(true);
    Promise.resolve()
      .then(() => lookupService.contratos({ contrato_pai_id: Number(contratoId), tipo: 'ADITIVO', pageSize: 50 }))
      .then(res => {
        if (cancelled) return;
        const opts: SearchableSelectOption[] = (res?.data?.data ?? []).map(a => ({ value: String(a.id), label: a.label.replace(/ \(ADITIVO\)$/, '') }));
        if (ciclo?.aditivo_id && String(ciclo.contrato_id) === contratoId && !opts.some(o => o.value === String(ciclo.aditivo_id))) {
          opts.push({ value: String(ciclo.aditivo_id), label: ciclo.numero_aditivo ?? `#${ciclo.aditivo_id}` });
        }
        setAditivos(opts);
      })
      .catch(() => { if (!cancelled) setAditivos([]); })
      .finally(() => { if (!cancelled) setLoadingAditivos(false); });
    return () => { cancelled = true; };
  }, [open, contratoId, ciclo]);

  // AJ-BI-01: a loja é buscada no servidor (a lista não é carregada inteira), na data efetiva da operação — a Data de Início na inclusão e a do
  // dia na alteração (a conferência do servidor usa as mesmas).
  const projetoDaLoja = project?.id ?? (projetoId ? Number(projetoId) : undefined);
  const dataDaLoja = isEdit ? hojeIso() : (dataInicio || hojeIso());
  const buscarLojas = async (search: string): Promise<LookupOption[]> => {
    if (!projetoDaLoja) return [];
    const res = await lookupService.lojasCiclo({
      projeto_id: projetoDaLoja, contrato_id: contratoId ? Number(contratoId) : undefined, data: dataDaLoja, search, pageSize: 20,
    });
    return res.data?.data ?? [];
  };

  useEffect(() => {
    if (!open) return;
    let cancelled = false;
    api.get('/v1/lookups/filiais', { params: { pageSize: 200 } })
      .then(res => {
        if (!cancelled) setFiliais((res.data?.data ?? []).map((f: any) => ({ value: String(f.id), label: f.label })));
      })
      .catch(() => { if (!cancelled) setFiliais([]); });
    return () => { cancelled = true; };
  }, [open]);

  useEffect(() => {
    if (!substTypedRef.current) return;
    const term = debouncedSubst.trim();
    if (term.length < 2) { setSubstResults([]); return; }
    let cancelled = false;
    setSubstLoading(true);
    api.get('/v1/lookups/ciclos-substituiveis', {
      params: { search: term, projeto_id: project?.id, pageSize: project ? 15 : 10 },
    })
      .then(res => { if (!cancelled) setSubstResults(res.data?.data ?? []); })
      .catch(() => { if (!cancelled) setSubstResults([]); })
      .finally(() => { if (!cancelled) setSubstLoading(false); });
    return () => { cancelled = true; };
  }, [debouncedSubst, project]);

  const revalidate = formState.submitCount > 0;
  const setField = (name: FieldName, value: string) =>
    setValue(name, value, { shouldDirty: true, shouldValidate: revalidate });

  const selectSubst = (item: CicloSubstituivel) => {
    substTypedRef.current = false;
    setSubstSelected(item);
    setSubstQuery(item.label);
    setSubstResults([]);
    setField('ciclo_substituto_id', String(item.id));
  };

  const clearSubst = () => {
    substTypedRef.current = false;
    setSubstSelected(null);
    setSubstQuery('');
    setSubstResults([]);
    setField('ciclo_substituto_id', '');
  };

  const handleXmlChange = async (xml: string) => {
    setField('xml_nf', xml);
    if (!xml.trim()) return;
    setParsingXml(true);
    try {
      const res = await baseInstaladaService.parseNfe(xml);
      const d = res.data?.data;
      if (d) {
        const v = getValues();
        if (!v.nf_saida && d.numero) setField('nf_saida', String(d.numero));
        if (!v.nf_saida_serie && d.serie) setField('nf_saida_serie', String(d.serie));
        if (!v.data_nf_saida && d.data_emissao) setField('data_nf_saida', toDateInputValue(d.data_emissao) || String(d.data_emissao));
        if (!v.chave_acesso_nf_saida && d.chave_acesso) setField('chave_acesso_nf_saida', String(d.chave_acesso));
      }
    } catch {
      // XML ilegível não impede o cadastro: os campos continuam editáveis.
    } finally {
      setParsingXml(false);
    }
  };

  const handleViewDanfe = async () => {
    if (!ciclo) return;
    setLoadingDanfe(true);
    try {
      await openDanfe(ciclo.id);
    } catch (err) {
      notify.error(apiErrorMessage(err, 'Não foi possível gerar a DANFE.'));
    } finally {
      setLoadingDanfe(false);
    }
  };

  const onSubmit = async (values: CicloFormValues) => {
    try {
      if (ciclo) {
        await baseInstaladaService.update(ciclo.id, { ...buildUpdatePayload(values, project?.id, implantacaoGravada), ...recordVersion.payload() });
        notify.success('Ciclo atualizado com sucesso.');
      } else {
        await baseInstaladaService.create(buildCreatePayload(values, project?.id));
        notify.success('Ciclo criado com sucesso.');
      }
      onSaved();
    } catch (err) {
      const apiError = applyApiErrors(form, err, 'Não foi possível salvar o ciclo.');
      if (ciclo) {
        const id = ciclo.id;
        offerReloadOnConflict(apiError, () => void reloadCurrent(id));
      }
    }
  };

  // Erro em seção recolhida: abre a seção e leva o foco ao primeiro campo inválido.
  const onInvalid = (errors: FieldErrors<CicloFormValues>) => {
    const names = FIELDS.filter(name => errors[name]);
    const closed = names.map(sectionOf).filter(id => !sections[id]);
    if (closed.length === 0) return;
    setSections(s => ({ ...s, ...Object.fromEntries(closed.map(id => [id, true])) }));
    setTimeout(() => { if (names[0]) setFocus(names[0]); }, 0);
  };

  const ativoOptions = useMemo(() => ativos.map(a => ({
    value: String(a.id),
    label: `${a.descricao}${a.numero_serie ? ` — SN: ${a.numero_serie}` : ''}${a.patrimonio ? ` — Pat: ${a.patrimonio}` : ''}`,
  })), [ativos]);
  const ativoSelecionado = ativos.find(a => String(a.id) === ativoId);
  // Bloco B11 (ABI-13): só Contratos do tipo Contrato (o do ciclo antigo que ainda aponta para um Aditivo continua na lista para o rótulo).
  const contratoOptions = project
    ? projectContratos
      .filter(c => !c.tipo || c.tipo === 'CONTRATO' || (ciclo?.contrato_id === c.id))
      .map(c => ({ value: String(c.id), label: c.numero_contrato }))
    : contratos;
  const loadingContratoOptions = project ? !!loadingProjectContratos : loadingContratos;
  // A loja já gravada continua com o rótulo dela enquanto o Projeto e o Contrato do ciclo não mudam.
  const lojaInicial = ciclo && String(ciclo.projeto_id ?? '') === String(projetoDaLoja ?? '') && String(ciclo.contrato_id ?? '') === contratoId
    ? lojaDoCiclo({ ...(detalhe ?? {}), ...ciclo } as Ciclo)
    : undefined;
  // AJ-BI-03: as opções são as filiais Ativas ("Código - Descrição"); a já gravada no ciclo aparece mesmo Inativa, com "(inativa)".
  const filialSaidaId = watch('filial_saida_id');
  const filialOptions = useMemo(() => {
    const gravada = detalhe?.filial_saida_id ? String(detalhe.filial_saida_id) : '';
    if (!gravada || gravada !== filialSaidaId || filiais.some(o => o.value === gravada)) return filiais;
    return [...filiais, { value: gravada, label: filialLabel(detalhe?.filial_saida_codigo, detalhe?.filial_saida_nome, detalhe?.filial_saida_status ?? 'INATIVO') }];
  }, [filiais, detalhe, filialSaidaId]);
  const submitting = formState.isSubmitting;
  const cicloCompleto = detalhe ?? ciclo;
  const devolucao = cicloCompleto?.nf_devolucao_numero ? cicloCompleto : null;

  return (
    <AppDrawer
      open={open}
      onClose={onClose}
      title={isEdit ? `Editar ciclo ${ciclo?.ciclo_codigo ?? ''}`.trim() : 'Novo ciclo'}
      description={project
        ? `Projeto ${project.codigo_projeto} — ${project.nome_projeto}. Campos com * são obrigatórios.`
        : 'Campos com * são obrigatórios.'}
      size="xl"
      isDirty={formState.isDirty}
      footer={(
        <>
          <DialogCancelButton disabled={submitting} />
          <Button type="submit" form={formId} loading={submitting} loadingText="Salvando...">
            {isEdit ? 'Salvar alterações' : 'Criar ciclo'}
          </Button>
        </>
      )}
    >
      <Form form={form} onSubmit={onSubmit} onInvalid={onInvalid} id={formId} className="space-y-4">
        <FormErrorSummary />
        <FormRootError />

        {/* ── Ciclo ─────────────────────────────────────────────────────── */}
        <FormSection id="secao-ciclo" title="Ciclo" summary="Equipamento, vínculos e situação operacional" open={sections.ciclo} onToggle={() => toggleSection('ciclo')}>
          <FormField name="ativo_id" label="Ativo" required disabled={isEdit}>
            {f => (
              <SearchableSelect
                portal
                ref={f.ref}
                name={f.name}
                value={f.value}
                onChange={f.onChange}
                onBlur={f.onBlur}
                options={ativoOptions}
                placeholder="Selecione um ativo"
                emptyLabel="Nenhum ativo selecionado"
                clearable={!isEdit}
              />
            )}
          </FormField>

          {ativoSelecionado && (
            <dl className="grid grid-cols-1 gap-3 rounded-lg bg-slate-50 px-3 py-2.5 sm:grid-cols-2">
              <ReadOnlyItem label="Número de série (físico)">
                <span className="font-mono">{ativoSelecionado.numero_serie || 'Não informado'}</span>
              </ReadOnlyItem>
              <ReadOnlyItem label="Número de série lógico">
                <span className="font-mono">{ativoSelecionado.numero_serie_logico || 'Não configurado'}</span>
              </ReadOnlyItem>
            </dl>
          )}

          {project && (
            <div>
              <p className="text-sm font-medium text-slate-700">Projeto (fixo)</p>
              <p className="mt-1 text-sm text-slate-800">{project.codigo_projeto} — {project.nome_projeto}</p>
            </div>
          )}

          <Grid>
            {!project && (
              <FormField
                name="projeto_id"
                label="Projeto"
                description={!loadingProjetos && projetos.length === 0 ? 'Nenhum projeto Ativo disponível.' : undefined}
              >
                {f => (
                  <SearchableSelect
                    portal
                    ref={f.ref}
                    value={f.value}
                    onBlur={f.onBlur}
                    onChange={v => { f.onChange(v); setField('contrato_id', ''); setField('cliente_id', ''); }}
                    options={projetos}
                    placeholder="Selecione o projeto"
                    emptyLabel="Nenhum projeto selecionado"
                    loading={loadingProjetos}
                  />
                )}
              </FormField>
            )}

            <FormField
              name="contrato_id"
              label={project ? 'Contrato (do projeto)' : 'Contrato'}
              disabled={!project && !projetoId}
              description={!project && !projetoId
                ? 'Selecione um projeto primeiro.'
                : !project && !loadingContratos && contratos.length === 0 ? 'Nenhum contrato Ativo neste projeto.' : undefined}
            >
              {f => (
                <SearchableSelect
                  portal
                  ref={f.ref}
                  value={f.value}
                  onBlur={f.onBlur}
                  onChange={v => { f.onChange(v); setField('cliente_id', ''); setField('aditivo_id', ''); }}
                  options={contratoOptions}
                  placeholder="Selecione o contrato"
                  emptyLabel="Nenhum contrato selecionado"
                  loading={loadingContratoOptions}
                />
              )}
            </FormField>

            <FormField
              name="aditivo_id"
              label="Aditivo"
              optional
              disabled={!contratoId}
              description={!contratoId
                ? 'Selecione o Contrato primeiro.'
                : 'Opcional: o Aditivo do Contrato pelo qual o equipamento entrou. A troca do Contrato limpa o Aditivo.'}
            >
              {f => (
                <SearchableSelect
                  portal
                  ref={f.ref}
                  value={f.value}
                  onBlur={f.onBlur}
                  onChange={f.onChange}
                  options={aditivos}
                  placeholder="Nenhum Aditivo"
                  emptyLabel="Nenhum Aditivo"
                  loading={loadingAditivos}
                />
              )}
            </FormField>

            <FormField
              name="cliente_id"
              label="Cliente (loja)"
              disabled={!projetoDaLoja}
              description={!projetoDaLoja
                ? 'Selecione um projeto primeiro.'
                : 'Lojas Ativas com Vínculo de Cliente vigente com o Projeto (sem Contrato ou com o Contrato escolhido). Busque pelo Código de Terceiros, Nome Fantasia ou cidade.'}
            >
              {f => (
                <AsyncSelect
                  key={`${projetoDaLoja ?? ''}-${contratoId}`}
                  ref={f.ref}
                  value={f.value}
                  onBlur={f.onBlur}
                  onChange={f.onChange}
                  fetcher={buscarLojas}
                  initialLabel={lojaInicial}
                  placeholder={projetoDaLoja ? 'Selecione a loja' : 'Selecione um projeto primeiro'}
                />
              )}
            </FormField>

            {isEdit ? (
              <div className="space-y-2 sm:col-span-2">
                <p className="text-sm font-medium text-slate-700">Status</p>
                <div className="flex flex-wrap items-center gap-2">
                  <StatusBadge domain="ciclo" status={status} size="md" />
                  <span className="text-xs text-slate-600">Para mudar o status, use as ações abaixo.</span>
                </div>
                {ciclo && (
                  <CicloActionsBar
                    cicloId={ciclo.id}
                    version={detalhe?.version}
                    currentStatus={status}
                    situacao="ATIVO"
                    canUpdate={canUpdate}
                    canDelete={canDelete}
                    proximasTransicoes={getLocalNextTransitions(status, 'ATIVO', canDelete)}
                    onTransitionSuccess={newStatus => {
                      resetField('status', { defaultValue: newStatus });
                      notify.success(`Status atualizado para "${statusLabel('ciclo', newStatus)}".`);
                      // ABI-14: a transição soma 1 na versão do ciclo — a tela passa a usar a versão nova (salvar ou mudar de novo).
                      void baseInstaladaService.getById(ciclo.id).then(res => {
                        const fresh = res?.data?.data;
                        if (!fresh) return;
                        recordVersion.remember(fresh);
                        setDetalhe(fresh);
                        // Bloco B11 (ABI-10): a passagem a Ativo grava a Data de Implantação — o campo passa a mostrá-la.
                        setImplantacaoGravada(fresh.data_ativacao ?? null);
                        resetField('data_ativacao', { defaultValue: toDateInputValue(fresh.data_ativacao) });
                      }).catch(() => undefined);
                      onStatusChanged();
                    }}
                  />
                )}
              </div>
            ) : (
              <FormField name="status" label="Status">
                {f => <Select {...f} options={statusOptions('ciclo', ['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO'])} />}
              </FormField>
            )}

            {(isEdit ? DE_ATIVO_EM_DIANTE.includes(status) : status === 'ATIVO') && (
              <FormField
                name="data_ativacao"
                label="Data de Implantação"
                required={isEdit ? !!implantacaoGravada && (status === 'ATIVO' || status === 'EM_MOVIMENTACAO') : status === 'ATIVO'}
                description={isEdit && !implantacaoGravada
                  ? 'Ainda não informada (pendência para o OE): informe a data real da instalação. Não pode ser futura nem anterior à Data de Envio.'
                  : 'A data real da instalação (o primeiro dia cobrado no OE). Não pode ser futura nem anterior à Data de Envio.'}
              >
                {f => <Input {...f} type="date" />}
              </FormField>
            )}

            <FormField
              name="status_operacional"
              label="Status operacional"
              description="Alocado: em uso no cliente · Backup: reserva · Em manutenção: fora de operação."
            >
              {f => <Select {...f} placeholder="Nenhum" options={STATUS_OPERACIONAL_OPTIONS} />}
            </FormField>

            {requireDataInicio && (
              <FormField
                name="data_inicio"
                label="Data de início"
                required={!isEdit}
                disabled={isEdit}
                description={isEdit ? 'A data de início não pode ser alterada depois da criação.' : undefined}
              >
                {f => <Input {...f} type="date" />}
              </FormField>
            )}

            <FormField name="monitoramento" label="Monitoramento" description="Indica se o equipamento é monitorado remotamente.">
              {f => <Select {...f} options={SIM_NAO_OPTIONS} />}
            </FormField>

            {monitoramento === 'NAO' && (
              <FormField name="motivo_monitoramento" label="Motivo sem monitoramento" required>
                {f => <Select {...f} placeholder="Selecione o motivo" options={MOTIVO_MONITORAMENTO_OPTIONS} />}
              </FormField>
            )}

            <FormField
              name="id_pricing"
              label="ID Pricing"
              optional={!isEdit}
              disabled={isEdit}
              description={isEdit
                ? 'Definido na criação do ciclo; não pode ser alterado.'
                : 'Identificador do item na precificação (Pricing), quando houver.'}
            >
              {f => <Input {...f} />}
            </FormField>

            <FormField
              name="numero_serial_logico"
              label="Serial lógico"
              optional={!isEdit}
              disabled={isEdit}
              description={isEdit
                ? 'Definido na criação do ciclo; não pode ser alterado.'
                : 'Número de série lógico configurado no equipamento, se for diferente do físico.'}
            >
              {f => <Input {...f} />}
            </FormField>
          </Grid>

          <FormField name="observacao" label="Observação" optional>
            {f => <Textarea {...f} rows={2} />}
          </FormField>
        </FormSection>

        {/* ── NF de envio ───────────────────────────────────────────────── */}
        <FormSection id="secao-nf" title="NF de envio ao cliente" summary="Opcional · o XML da NF-e preenche os dados" open={sections.nf} onToggle={() => toggleSection('nf')}>
          <Grid>
            <FormField name="nf_saida" label="Número da NF">
              {f => <Input {...f} />}
            </FormField>
            <FormField name="nf_saida_serie" label="Série">
              {f => <Input {...f} maxLength={20} />}
            </FormField>
            <FormField name="data_nf_saida" label="Data de emissão">
              {f => <Input {...f} type="date" />}
            </FormField>
            <FormField name="filial_saida_id" label="Filial de saída">
              {f => (
                <SearchableSelect
                  portal
                  ref={f.ref}
                  value={f.value}
                  onBlur={f.onBlur}
                  onChange={f.onChange}
                  options={filialOptions}
                  placeholder="Selecione a filial"
                  emptyLabel="Nenhuma filial selecionada"
                />
              )}
            </FormField>
          </Grid>
          <FormField name="observacao_fiscal" label="Observação fiscal">
            {f => <Textarea {...f} rows={2} />}
          </FormField>
          <div className="space-y-1.5">
            <FormField name="xml_nf" label="XML da NF de envio">
              {f => (
                <Textarea
                  ref={f.ref}
                  name={f.name}
                  value={f.value}
                  onBlur={f.onBlur}
                  onChange={e => { void handleXmlChange(e.target.value); }}
                  rows={5}
                  placeholder="Cole aqui o XML da NF-e de envio ao cliente. Número, série, data e chave de acesso serão preenchidos automaticamente."
                  className="resize-y font-mono text-xs"
                />
              )}
            </FormField>
            <div aria-live="polite" className="text-xs">
              {parsingXml && (
                <span className="inline-flex items-center gap-1.5 text-slate-600">
                  <Spinner /> Lendo o XML e preenchendo os dados fiscais...
                </span>
              )}
              {!parsingXml && xmlNf && nfSaida && (
                <span className="font-medium text-success-fg">
                  NF-e {nfSaida}{nfSerie ? `-${nfSerie}` : ''} reconhecida{dataNf ? ` · emitida em ${formatDate(dataNf)}` : ''}.
                </span>
              )}
            </div>
            {isEdit && xmlNf && (
              <Button
                variant="secondary"
                size="sm"
                loading={loadingDanfe}
                loadingText="Gerando DANFE..."
                onClick={handleViewDanfe}
                leftIcon={<FileText className="h-4 w-4" aria-hidden="true" />}
              >
                Visualizar NF de envio
              </Button>
            )}
          </div>
          {!isEdit && (
            <p className="flex items-start gap-2 rounded-lg border border-slate-200 bg-slate-50 px-3 py-2 text-sm text-slate-700">
              <Info className="mt-0.5 h-4 w-4 flex-shrink-0 text-slate-500" aria-hidden="true" />
              Após criar o ciclo, você poderá anexar documentos fiscais (XML, PDF, cartas) na tela de edição.
            </p>
          )}
        </FormSection>

        {/* ── NF de devolução (somente leitura; registrada na confirmação da devolução) ── */}
        {devolucao && (
          <FormSection id="secao-devolucao" title="NF de devolução/retorno" summary="Registrada ao confirmar a devolução" open={sections.devolucao} onToggle={() => toggleSection('devolucao')}>
            <dl className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <ReadOnlyItem label="Número">{devolucao.nf_devolucao_numero}</ReadOnlyItem>
              {devolucao.nf_devolucao_serie && <ReadOnlyItem label="Série">{devolucao.nf_devolucao_serie}</ReadOnlyItem>}
              {devolucao.nf_devolucao_data_emissao && (
                <ReadOnlyItem label="Data de emissão">{formatDate(devolucao.nf_devolucao_data_emissao)}</ReadOnlyItem>
              )}
              {devolucao.nf_devolucao_filial_entrada_id && (
                <ReadOnlyItem label="Filial de entrada">
                  {devolucao.nf_devolucao_filial_entrada_codigo
                    ? filialLabel(devolucao.nf_devolucao_filial_entrada_codigo, devolucao.nf_devolucao_filial_entrada_nome, devolucao.nf_devolucao_filial_entrada_status)
                    : `#${devolucao.nf_devolucao_filial_entrada_id}`}
                </ReadOnlyItem>
              )}
              {devolucao.nf_devolucao_chave_acesso && (
                <ReadOnlyItem label="Chave de acesso" wide><span className="break-all font-mono text-xs">{devolucao.nf_devolucao_chave_acesso}</span></ReadOnlyItem>
              )}
              {devolucao.nf_devolucao_observacao && <ReadOnlyItem label="Observação" wide>{devolucao.nf_devolucao_observacao}</ReadOnlyItem>}
            </dl>
            {devolucao.nf_devolucao_xml && (
              <div className="flex flex-col gap-1.5">
                <label htmlFor="xml-nf-devolucao" className="text-sm font-medium text-slate-700">XML da NF de devolução</label>
                <Textarea id="xml-nf-devolucao" value={devolucao.nf_devolucao_xml} rows={3} readOnly className="resize-none font-mono text-xs text-slate-700" />
              </div>
            )}
          </FormSection>
        )}

        {/* ── Financeiro ────────────────────────────────────────────────── */}
        <FormSection id="secao-financeiro" title="Financeiro" summary="Opcional · amortização e parcelas" open={sections.financeiro} onToggle={() => toggleSection('financeiro')}>
          <Grid>
            <FormField name="valor_amortizacao" label="Valor da amortização">
              {f => (
                <Input
                  ref={f.ref}
                  name={f.name}
                  value={f.value}
                  onBlur={f.onBlur}
                  onChange={e => f.onChange(maskBRL(e.target.value))}
                  inputMode="numeric"
                  placeholder="R$ 0,00"
                />
              )}
            </FormField>
            <FormField name="saldo_residual" label="Saldo residual">
              {f => (
                <Input
                  ref={f.ref}
                  name={f.name}
                  value={f.value}
                  onBlur={f.onBlur}
                  onChange={e => f.onChange(maskBRL(e.target.value))}
                  inputMode="numeric"
                  placeholder="R$ 0,00"
                />
              )}
            </FormField>
            <FormField name="parcela_total" label="Total de parcelas">
              {f => <Input {...f} type="number" min={0} />}
            </FormField>
            <FormField name="parcela_atual" label="Parcela atual">
              {f => <Input {...f} type="number" min={0} />}
            </FormField>
          </Grid>
        </FormSection>

        {/* ── Troca técnica ─────────────────────────────────────────────── */}
        <FormSection id="secao-troca" title="Troca técnica" summary="Opcional · substituição de outro equipamento" open={sections.troca} onToggle={() => toggleSection('troca')}>
          {/* Bloco B12 (ABI-17): a troca técnica é uma operação só — na inclusão, o substituído passa a Em processo de devolução e o ciclo novo
              recebe a loja, o Projeto e o Contrato dele; na edição, a referência ao substituído não muda. */}
          <p className="text-sm text-slate-600">
            {isEdit
              ? (trocaFixa
                ? 'O ciclo substituído da troca técnica não pode ser removido nem trocado.'
                : 'A troca técnica é registrada na inclusão ou pela ação "Troca técnica" do ciclo Ativo do equipamento substituído.')
              : 'Ao salvar, o ciclo substituído (Ativo) passa a Em processo de devolução, e o ciclo novo recebe a loja, o Projeto e o Contrato dele.'}
          </p>
          <Grid>
            <FormField name="troca_tecnica" label="Troca técnica?">
              {f => (
                <Select
                  {...f}
                  disabled={isEdit && (trocaFixa || ciclo?.troca_tecnica !== 'SIM')}
                  onChange={e => {
                    f.onChange(e);
                    if (e.target.value === 'NAO') clearSubst();
                  }}
                  options={[...SIM_NAO_OPTIONS].reverse()}
                />
              )}
            </FormField>
          </Grid>

          {trocaTecnica === 'SIM' && (
            <div className="space-y-2">
              <FormField
                name="ciclo_substituto_id"
                label="Equipamento ou ciclo substituído"
                required
                description="Busque por série, patrimônio, código do ciclo ou ativo (mínimo de 2 caracteres)."
              >
                {f => (
                  <div className="relative">
                    <Input
                      ref={f.ref}
                      name={f.name}
                      onBlur={f.onBlur}
                      disabled={isEdit}
                      value={substQuery}
                      autoComplete="off"
                      onChange={e => {
                        const value = e.target.value;
                        setSubstQuery(value);
                        if (!value) clearSubst();
                        else substTypedRef.current = true;
                      }}
                      placeholder="Buscar por série, patrimônio, código do ciclo ou ativo..."
                      className="pr-10"
                    />
                    {substLoading && (
                      <span className="absolute right-3 top-1/2 -translate-y-1/2"><Spinner label="Buscando ciclos" /></span>
                    )}
                  </div>
                )}
              </FormField>
              {!substLoading && substResults.length > 0 && (
                <ul aria-label="Ciclos encontrados" className="max-h-56 overflow-y-auto rounded-lg border border-slate-200 bg-white shadow-sm">
                  {substResults.map(r => (
                    <li key={r.id} className="border-b border-slate-100 last:border-0">
                      <button type="button" onClick={() => selectSubst(r)} className="w-full px-3 py-2.5 text-left text-sm hover:bg-slate-50">
                        <span className="block font-medium text-slate-800">{r.label}</span>
                        <span className="block text-xs text-slate-600">
                          {statusLabel('ciclo', r.meta?.status)}{r.meta?.loja_nome ? ` · ${r.meta.loja_nome}` : ''}
                        </span>
                      </button>
                    </li>
                  ))}
                </ul>
              )}
              {substSelected?.meta?.ciclo_codigo && (
                <div className="rounded-lg border border-slate-200 bg-slate-50 p-3">
                  <div className="mb-1.5 flex items-center justify-between">
                    <span className="text-sm font-semibold text-slate-800">Ciclo substituído</span>
                    {!isEdit && <IconButton label="Remover ciclo substituído" icon={<X />} size="sm" onClick={clearSubst} />}
                  </div>
                  <dl className="grid grid-cols-1 gap-x-4 gap-y-1 text-sm sm:grid-cols-2">
                    {[
                      ['Código', substSelected.meta.ciclo_codigo],
                      ['Ativo', substSelected.meta.ativo_descricao],
                      ['Série', substSelected.meta.numero_serie],
                      ['Patrimônio', substSelected.meta.patrimonio],
                      ['Cliente', substSelected.meta.cliente_nome],
                      ...(project ? [] : [['Projeto', substSelected.meta.codigo_projeto]]),
                      ['Contrato', substSelected.meta.numero_contrato],
                      ['Loja', substSelected.meta.loja_nome],
                      ['Status', substSelected.meta.status ? statusLabel('ciclo', substSelected.meta.status) : null],
                    ].map(([label, value]) => (
                      <div key={label as string} className="flex gap-1">
                        <dt className="font-medium text-slate-600">{label}:</dt>
                        <dd className="text-slate-800">{value ?? '—'}</dd>
                      </div>
                    ))}
                  </dl>
                </div>
              )}
              {substSelected && !substSelected.meta?.ciclo_codigo && (
                <p className="flex items-center gap-2 text-sm text-slate-600">
                  Ciclo atual: {substSelected.label}
                  <Button variant="link" size="sm" onClick={clearSubst}>Remover</Button>
                </p>
              )}
            </div>
          )}
        </FormSection>
      </Form>
    </AppDrawer>
  );
};
