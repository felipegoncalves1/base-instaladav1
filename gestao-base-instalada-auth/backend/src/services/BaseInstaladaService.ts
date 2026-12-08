import db from '../config/db';
import { AuditService } from './AuditService';
import { calendarDay, computeFieldChanges } from '../utils/domainEventDiff';
import { EntitySnapshotService } from './EntitySnapshotService';
import type { OperationalScope } from './OperationalScopeService';
import { cicloCodigoYear, todaySaoPaulo } from '../utils/saoPauloTime';
import type { Knex } from 'knex';
import { versionedUpdate } from '../utils/concurrency';

// ─── Constants ───────────────────────────────────────────────────────────────

const VALID_STATUSES = ['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'INATIVO', 'CANCELADO'] as const;
const VALID_STATUS_OPERACIONAL = ['BACKUP', 'EM_MANUTENCAO', 'ALOCADO'] as const;
const VALID_MONITORAMENTO = ['SIM', 'NAO'] as const;
// D-14: a opção era gravada como "UBS" por engano; o valor correto é "USB" (nenhum ciclo tinha motivo preenchido).
const VALID_MOTIVO_MONITORAMENTO = ['USB', 'REDE', 'NAO_COMUNICAVEL', 'OUTRO'] as const;
const MSG_MOTIVO_MONITORAMENTO_OBRIGATORIO = 'Informe o motivo quando o monitoramento for “Não”.';
const VALID_SITUACAO = ['ATIVO', 'ENCERRADO'] as const;
const VALID_STATUS_ENCERRAMENTO = ['DEVOLVIDO', 'INATIVO', 'CANCELADO'] as const;
const ALLOWED_SORT = ['ciclo_codigo', 'status', 'situacao', 'data_inicio', 'data_fim', 'created_at', 'ativo_id', 'cliente_id', 'projeto_id', 'contrato_id'];

// Allowed transitions: key = current status, value = valid next statuses
const STATUS_TRANSITIONS: Record<string, string[]> = {
  PENDENTE: ['EM_IMPLANTACAO', 'ATIVO', 'CANCELADO'],
  EM_IMPLANTACAO: ['ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'CANCELADO'],
  ATIVO: ['EM_PROCESSO_DEVOLUCAO', 'CANCELADO'],
  EM_PROCESSO_DEVOLUCAO: ['DEVOLVIDO'],
  DEVOLVIDO: [],
  INATIVO: [],
  CANCELADO: [],
};

// ─── Helpers ─────────────────────────────────────────────────────────────────

function resolvePage(p?: number): number { return p && p > 0 ? p : 1; }
function resolvePageSize(ps?: number): number { return Math.min(ps && ps > 0 ? ps : 10, 100); }
function resolveSort(raw?: string): string { return raw && ALLOWED_SORT.includes(raw) ? raw : 'ciclo_codigo'; }

function toBool(val: any): boolean {
  if (val === 'SIM' || val === true || val === 1) return true;
  if (val === 'NAO' || val === false || val === 0) return false;
  return Boolean(val);
}

function fromBool(val: any): 'SIM' | 'NAO' {
  return (val === 1 || val === true) ? 'SIM' : 'NAO';
}

function mapCicloRow(row: any): any {
  if (!row) return row;
  return {
    ...row,
    monitoramento: fromBool(row.monitoramento),
    troca_tecnica: fromBool(row.troca_tecnica),
  };
}

// ─── Interfaces ───────────────────────────────────────────────────────────────

export interface ListBaseInstaladaParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  situacao?: string;
  status_operacional?: string;
  ativo_id?: number;
  cliente_id?: number;
  projeto_id?: number;
  contrato_id?: number;
  localidade_id?: number;
  numero_serie?: string;
  patrimonio?: string;
  ciclo_codigo?: string;
  data_inicio?: string;
  data_fim?: string;
  sort?: string;
  // fiscal filters
  nf_saida?: string;
  nf_saida_serie?: string;
  filial_id?: number;
  chave_acesso?: string;
}

export interface CreateCicloPayload {
  ativo_id: number;
  cliente_id?: number;
  projeto_id?: number;
  contrato_id?: number;
  localidade_id?: number;
  id_pricing?: string;
  numero_serial_logico?: string;
  status?: string;
  status_operacional?: string;
  monitoramento?: string;
  motivo_monitoramento?: string;
  nf_saida?: string;
  nf_saida_serie?: string | null;
  filial_saida_id?: number | null;
  data_nf_saida?: string | null;
  chave_acesso_nf_saida?: string | null;
  observacao_fiscal?: string | null;
  xml_nf?: string;
  nf_devolucao?: string;
  troca_tecnica?: string | boolean;
  ciclo_substituto_id?: number;
  observacao?: string;
  localizacao?: string;
  valor_amortizacao?: number;
  parcela_total?: number;
  parcela_atual?: number;
  saldo_residual?: number;
  data_inicio?: string;
}

export interface UpdateCicloPayload {
  status?: string;
  status_operacional?: string | null;
  monitoramento?: string;
  motivo_monitoramento?: string | null;
  nf_saida?: string | null;
  nf_saida_serie?: string | null;
  filial_saida_id?: number | null;
  data_nf_saida?: string | null;
  chave_acesso_nf_saida?: string | null;
  observacao_fiscal?: string | null;
  xml_nf?: string | null;
  nf_devolucao?: string | null;
  troca_tecnica?: string | boolean;
  ciclo_substituto_id?: number | null;
  observacao?: string | null;
  localizacao?: string | null;
  valor_amortizacao?: number | null;
  parcela_total?: number | null;
  parcela_atual?: number | null;
  saldo_residual?: number | null;
  cliente_id?: number;
  projeto_id?: number;
  contrato_id?: number;
  localidade_id?: number | null;
}

export interface EncerrarCicloPayload {
  statusFinal: string;
  motivoEncerramento: string;
  observacao?: string;
  nf_devolucao?: string;
}

// ─── Timeline helpers ─────────────────────────────────────────────────────────

function parseJsonSafe(val: any): any {
  if (!val) return null;
  if (typeof val === 'object') return val;
  try { return JSON.parse(val); } catch { return null; }
}

interface DurationObj { dias: number; horas: number; minutos: number; texto: string; }

function formatBR(dt: Date): string {
  const d = String(dt.getUTCDate()).padStart(2, '0');
  const m = String(dt.getUTCMonth() + 1).padStart(2, '0');
  const y = dt.getUTCFullYear();
  const h = String(dt.getUTCHours()).padStart(2, '0');
  const min = String(dt.getUTCMinutes()).padStart(2, '0');
  return `${d}/${m}/${y} ${h}:${min}`;
}

function calcDuration(from: Date, to: Date): DurationObj {
  const diffMs = Math.max(0, to.getTime() - from.getTime());
  const totalMinutes = Math.floor(diffMs / 60000);
  const dias = Math.floor(totalMinutes / 1440);
  const horas = Math.floor((totalMinutes % 1440) / 60);
  const minutos = totalMinutes % 60;
  const parts: string[] = [];
  if (dias > 0) parts.push(`${dias} dia${dias !== 1 ? 's' : ''}`);
  if (horas > 0) parts.push(`${horas}h`);
  if (minutos > 0 || parts.length === 0) parts.push(`${minutos}min`);
  return { dias, horas, minutos, texto: parts.join(' ') };
}

function buildTimelineEvents(logs: any[], row: any): any[] {
  const events: any[] = [];
  let counter = 1;
  let lastStatusTs: Date | null = null;
  let lastStatus: string | null = null;

  for (const log of logs) {
    const ts = new Date(log.created_at);
    const nv: any = log.new_values ?? {};
    const ov: any = log.old_values ?? {};

    if (log.action === 'criacao_ciclo' || log.action === 'criacao_ciclo_integracao') {
      const statusNovo = nv.status ?? 'PENDENTE';
      events.push({
        id: `evt-${counter++}`,
        tipo: 'CRIACAO',
        titulo: 'Ciclo criado',
        descricao: `Ciclo criado com status ${statusNovo}`,
        data_hora: log.created_at,
        usuario: log.usuario,
        status_anterior: null,
        status_novo: statusNovo,
        duracao_status_anterior: null,
        metadados: {},
      });
      lastStatusTs = ts;
      lastStatus = statusNovo;
      continue;
    }

    // transicao_status_ciclo events always represent a status change
    if (log.action === 'transicao_status_ciclo') {
      const dur = (lastStatusTs && lastStatus) ? calcDuration(lastStatusTs, ts) : null;
      events.push({
        id: `evt-${counter++}`,
        tipo: 'ALTERACAO_STATUS',
        titulo: 'Status alterado',
        descricao: `${ov.status} → ${nv.status}`,
        data_hora: log.created_at,
        usuario: log.usuario,
        status_anterior: ov.status ?? null,
        status_novo: nv.status,
        duracao_status_anterior: dur,
        metadados: { camposAlterados: ['status'], motivo: nv.motivo ?? null },
      });
      lastStatusTs = ts;
      lastStatus = nv.status;
      continue;
    }

    if (log.action === 'edicao_ciclo') {
      // Status change (highest priority)
      if (nv.status && nv.status !== ov.status) {
        const dur = (lastStatusTs && lastStatus) ? calcDuration(lastStatusTs, ts) : null;
        events.push({
          id: `evt-${counter++}`,
          tipo: 'ALTERACAO_STATUS',
          titulo: 'Status alterado',
          descricao: `${ov.status} → ${nv.status}`,
          data_hora: log.created_at,
          usuario: log.usuario,
          status_anterior: ov.status ?? null,
          status_novo: nv.status,
          duracao_status_anterior: dur,
          metadados: { camposAlterados: ['status'] },
        });
        lastStatusTs = ts;
        lastStatus = nv.status;
        continue;
      }

      // Status operacional change
      if ('status_operacional' in nv) {
        events.push({
          id: `evt-${counter++}`,
          tipo: 'ALTERACAO_STATUS_OPERACIONAL',
          titulo: 'Status operacional alterado',
          descricao: nv.status_operacional ? `→ ${nv.status_operacional}` : 'Status operacional removido',
          data_hora: log.created_at,
          usuario: log.usuario,
          status_anterior: ov.status_operacional ?? null,
          status_novo: nv.status_operacional ?? null,
          duracao_status_anterior: null,
          metadados: {},
        });
        continue;
      }

      // Financial changes
      const financialFields = ['valor_amortizacao', 'parcela_atual', 'parcela_total', 'saldo_residual'];
      const changedFinancial = financialFields.filter(f => f in nv);
      if (changedFinancial.length > 0) {
        events.push({
          id: `evt-${counter++}`,
          tipo: 'ALTERACAO_FINANCEIRA',
          titulo: 'Dados financeiros atualizados',
          descricao: changedFinancial.map(f => {
            const labels: Record<string, string> = {
              valor_amortizacao: 'Amortização', parcela_atual: 'Parcela atual',
              parcela_total: 'Parcela total', saldo_residual: 'Saldo residual',
            };
            return `${labels[f] ?? f}: ${nv[f] ?? 'removido'}`;
          }).join(', '),
          data_hora: log.created_at,
          usuario: log.usuario,
          status_anterior: null,
          status_novo: null,
          duracao_status_anterior: null,
          metadados: Object.fromEntries(changedFinancial.map(f => [f, nv[f]])),
        });
        continue;
      }

      // Vínculo changes (cliente/projeto/contrato)
      const vinculoFields = ['cliente_id', 'projeto_id', 'contrato_id'];
      const changedVinculo = vinculoFields.filter(f => f in nv);
      if (changedVinculo.length > 0) {
        const labels: Record<string, string> = { cliente_id: 'Cliente', projeto_id: 'Projeto', contrato_id: 'Contrato' };
        events.push({
          id: `evt-${counter++}`,
          tipo: 'ALTERACAO_VINCULO',
          titulo: 'Vínculos atualizados',
          descricao: changedVinculo.map(f => labels[f] ?? f).join(', ') + ' alterado(s)',
          data_hora: log.created_at,
          usuario: log.usuario,
          status_anterior: null,
          status_novo: null,
          duracao_status_anterior: null,
          metadados: {},
        });
        continue;
      }

      // Monitoramento change
      if ('monitoramento' in nv) {
        events.push({
          id: `evt-${counter++}`,
          tipo: 'ALTERACAO_MONITORAMENTO',
          titulo: 'Monitoramento alterado',
          descricao: `→ ${nv.monitoramento}`,
          data_hora: log.created_at,
          usuario: log.usuario,
          status_anterior: null,
          status_novo: null,
          duracao_status_anterior: null,
          metadados: { monitoramento: nv.monitoramento },
        });
        continue;
      }

      // Generic alteration
      events.push({
        id: `evt-${counter++}`,
        tipo: 'ALTERACAO',
        titulo: 'Ciclo atualizado',
        descricao: 'Dados do ciclo foram atualizados',
        data_hora: log.created_at,
        usuario: log.usuario,
        status_anterior: null,
        status_novo: null,
        duracao_status_anterior: null,
        metadados: {},
      });
      continue;
    }

    if (log.action === 'encerramento_ciclo') {
      const dur = (lastStatusTs && lastStatus) ? calcDuration(lastStatusTs, ts) : null;
      events.push({
        id: `evt-${counter++}`,
        tipo: 'ENCERRAMENTO',
        titulo: 'Ciclo encerrado',
        descricao: `Status final: ${nv.status ?? ov.status}`,
        data_hora: log.created_at,
        usuario: log.usuario,
        status_anterior: ov.status ?? null,
        status_novo: nv.status ?? null,
        duracao_status_anterior: dur,
        metadados: {
          motivo: nv.motivo_encerramento ?? null,
          observacao: nv.observacao ?? null,
          nf_devolucao: nv.nf_devolucao ?? null,
        },
      });
      lastStatusTs = null;
      lastStatus = null;
      continue;
    }

    if (log.action === 'cancelamento_ciclo') {
      const dur = (lastStatusTs && lastStatus) ? calcDuration(lastStatusTs, ts) : null;
      events.push({
        id: `evt-${counter++}`,
        tipo: 'CANCELAMENTO',
        titulo: 'Ciclo cancelado',
        descricao: 'Ciclo cancelado',
        data_hora: log.created_at,
        usuario: log.usuario,
        status_anterior: ov.status ?? null,
        status_novo: 'CANCELADO',
        duracao_status_anterior: dur,
        metadados: {},
      });
      lastStatusTs = null;
      lastStatus = null;
    }
  }

  return events;
}

function buildTimelineResumo(events: any[], row: any): any {
  const now = new Date();
  const transitions: { status: string; from: Date; to: Date | null }[] = [];
  let curStatus: string | null = null;
  let curFrom: Date | null = null;

  for (const ev of events) {
    if (ev.tipo === 'CRIACAO') {
      curStatus = ev.status_novo;
      curFrom = new Date(ev.data_hora);
    } else if (ev.tipo === 'ALTERACAO_STATUS') {
      if (curStatus && curFrom) transitions.push({ status: curStatus, from: curFrom, to: new Date(ev.data_hora) });
      curStatus = ev.status_novo;
      curFrom = new Date(ev.data_hora);
    } else if (ev.tipo === 'ENCERRAMENTO' || ev.tipo === 'CANCELAMENTO') {
      if (curStatus && curFrom) transitions.push({ status: curStatus, from: curFrom, to: new Date(ev.data_hora) });
      curStatus = null;
      curFrom = null;
    }
  }

  // Handle remaining open status
  if (curStatus && curFrom) {
    if (row.situacao === 'ATIVO') {
      transitions.push({ status: curStatus, from: curFrom, to: null });
    } else {
      // Encerrado but no encerramento event in audit — use data_fim as fallback
      const dataFimFallback = row.data_fim ? new Date(row.data_fim) : now;
      transitions.push({ status: curStatus, from: curFrom, to: dataFimFallback });
    }
  }

  const duracaoPorStatus = transitions.map(t => ({
    status: t.status,
    duracao: calcDuration(t.from, t.to ?? now),
    em_aberto: t.to === null,
  }));

  const periodosStatus = transitions.map(t => ({
    status: t.status,
    inicio: t.from.toISOString(),
    fim: t.to ? t.to.toISOString() : null,
    vigente: t.to === null,
    inicio_formatado: formatBR(t.from),
    fim_formatado: t.to ? formatBR(t.to) : 'Vigente',
  }));

  const dataInicio = row.data_inicio ? new Date(row.data_inicio) : null;
  const dataFim = row.data_fim ? new Date(row.data_fim) : null;
  const duracaoTotal = dataInicio ? calcDuration(dataInicio, dataFim ?? now) : null;

  return {
    duracao_total: duracaoTotal,
    situacao: row.situacao,
    duracao_por_status: duracaoPorStatus,
    periodos_status: periodosStatus,
  };
}

// ─── Service ─────────────────────────────────────────────────────────────────

export class BaseInstaladaService {

  // ── Overview de projeto (endpoint de leitura/UX — não substituir endpoints de integração) ──

  public static async getProjectOverview(
    projectId: number,
    businessUnitId: number,
    scope: OperationalScope
  ): Promise<any> {
    // 1. Validate project exists and belongs to BU
    const project = await db('projetos')
      .where({ id: projectId, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!project) {
      const err: any = new Error('Projeto não encontrado ou não pertence à BU ativa.');
      err.status = 404;
      throw err;
    }

    // 2. Validate PROJECT_RESTRICTED access
    if (!scope.isGlobalBuAccess) {
      if (!scope.allowedProjectIds.includes(projectId)) {
        const err: any = new Error('Acesso não autorizado a este projeto.');
        err.status = 403;
        throw err;
      }
    }

    // 3. Summary counts — single aggregate query + parallel client/contract counts
    const [cicloStats, clienteCount, contratoCount] = await Promise.all([
      db('base_instalada_ciclos as c')
        .where({ 'c.projeto_id': projectId })
        .whereNull('c.deleted_at')
        .select(
          db.raw(`COUNT(DISTINCT c.ativo_id)                                                        AS total_ativos`),
          db.raw(`COUNT(c.id)                                                                       AS total_ciclos`),
          // D-15: "Ciclos ativos" conta só o STATUS Ativo (não a situação).
          db.raw(`SUM(CASE WHEN c.status = 'ATIVO'                  THEN 1 ELSE 0 END)              AS ciclos_ativos`),
          db.raw(`SUM(CASE WHEN c.status = 'PENDENTE'               THEN 1 ELSE 0 END)              AS pendentes`),
          db.raw(`SUM(CASE WHEN c.status = 'EM_IMPLANTACAO'         THEN 1 ELSE 0 END)              AS em_implantacao`),
          db.raw(`SUM(CASE WHEN c.status = 'EM_PROCESSO_DEVOLUCAO'  THEN 1 ELSE 0 END)              AS em_devolucao`),
          db.raw(`SUM(CASE WHEN c.status = 'DEVOLVIDO'              THEN 1 ELSE 0 END)              AS devolvidos`),
          db.raw(`SUM(CASE WHEN c.monitoramento = 0 AND c.situacao = 'ATIVO' THEN 1 ELSE 0 END)     AS sem_monitoramento`)
        )
        .first(),

      db('cliente_projetos')
        .where({ projeto_id: projectId, ativo: true })
        .whereNull('deleted_at')
        .count('id as cnt')
        .first(),

      db('contratos')
        .where({ projeto_id: projectId })
        .whereNull('deleted_at')
        .count('id as cnt')
        .first(),
    ]);

    const n = (v: any) => Number(v ?? 0);

    return {
      project: {
        id: project.id,
        codigo_projeto: project.codigo_projeto,
        nome_projeto: project.nome_projeto,
        status: project.status,
        segmento: project.segmento ?? null,
        data_inicio: project.data_inicio ?? null,
        data_fim: project.data_fim ?? null,
        business_unit_id: project.business_unit_id,
      },
      summary: {
        totalAtivos:       n((cicloStats as any)?.total_ativos),
        totalCiclos:       n((cicloStats as any)?.total_ciclos),
        ciclosAtivos:      n((cicloStats as any)?.ciclos_ativos),
        pendentes:         n((cicloStats as any)?.pendentes),
        emImplantacao:     n((cicloStats as any)?.em_implantacao),
        emDevolucao:       n((cicloStats as any)?.em_devolucao),
        devolvidos:        n((cicloStats as any)?.devolvidos),
        semMonitoramento:  n((cicloStats as any)?.sem_monitoramento),
        clientes:          n((clienteCount as any)?.cnt),
        contratos:         n((contratoCount as any)?.cnt),
      },
    };
  }

  // ── Projetos com equipamentos ativos ──────────────────────────────────────

  public static async listProjetosComAtivos(
    businessUnitId: number,
    isGlobalAccess: boolean,
    allowedProjectIds: number[]
  ): Promise<any[]> {
    const TERMINAL = ['DEVOLVIDO', 'INATIVO', 'CANCELADO'];

    if (!isGlobalAccess && allowedProjectIds.length === 0) return [];

    let q = db('projetos as p')
      .join('base_instalada_ciclos as c', function () {
        this.on('c.projeto_id', '=', 'p.id').andOnNull('c.deleted_at');
      })
      // LEFT JOIN para pegar CNPJs dos clientes vinculados
      .leftJoin('cliente_projetos as cp', function () {
        this.on('cp.projeto_id', '=', 'p.id')
          .andOn('cp.business_unit_id', '=', db.raw('?', [businessUnitId]))
          .andOn('cp.ativo', '=', db.raw('?', [true]))
          .andOnNull('cp.deleted_at');
      })
      .leftJoin('clientes as cl', function () {
        this.on('cl.id', '=', 'cp.cliente_id')
          .andOnNull('cl.deleted_at');
      })
      .where('p.business_unit_id', businessUnitId)
      .whereNull('p.deleted_at')
      .whereNotIn('c.status', TERMINAL)
      .groupBy('p.id', 'p.codigo_projeto', 'p.nome_projeto', 'p.status')
      .select(
        'p.id',
        'p.codigo_projeto',
        'p.nome_projeto',
        'p.status as projeto_status',
        // DISTINCT: o join com os clientes repete cada ciclo uma vez por cliente vinculado
        // (projeto com 2 clientes mostrava o dobro de equipamentos).
        db.raw(`COUNT(DISTINCT CASE WHEN c.status = 'PENDENTE'              THEN c.id END) as pendente`),
        db.raw(`COUNT(DISTINCT CASE WHEN c.status = 'EM_IMPLANTACAO'        THEN c.id END) as em_implantacao`),
        db.raw(`COUNT(DISTINCT CASE WHEN c.status = 'ATIVO'                 THEN c.id END) as ativo`),
        db.raw(`COUNT(DISTINCT CASE WHEN c.status = 'EM_PROCESSO_DEVOLUCAO' THEN c.id END) as em_processo_devolucao`),
        db.raw('COUNT(DISTINCT c.id) as total_ciclos'),
        // CNPJs agregados (podem ser vários clientes por projeto)
        db.raw(`GROUP_CONCAT(DISTINCT cl.cnpj ORDER BY cl.cnpj SEPARATOR ',') as cnpjs_raw`),
        db.raw(`GROUP_CONCAT(DISTINCT cl.razao_social ORDER BY cl.razao_social SEPARATOR ' | ') as clientes_nomes`)
      )
      .orderBy('p.nome_projeto', 'asc');

    if (!isGlobalAccess) {
      q = q.whereIn('p.id', allowedProjectIds);
    }

    const rows = await q;
    return rows.map((r: any) => ({
      id: r.id,
      codigo_projeto: r.codigo_projeto,
      nome_projeto: r.nome_projeto,
      projeto_status: r.projeto_status,
      // CNPJs dos clientes vinculados (normalizados, sem formatação)
      cnpjs: r.cnpjs_raw ? r.cnpjs_raw.split(',').filter(Boolean) : [],
      clientes_nomes: r.clientes_nomes || null,
      contagem: {
        pendente: Number(r.pendente),
        em_implantacao: Number(r.em_implantacao),
        ativo: Number(r.ativo),
        em_processo_devolucao: Number(r.em_processo_devolucao),
        total: Number(r.total_ciclos),
      },
    }));
  }

  // ── List ──────────────────────────────────────────────────────────────────

  static async listCiclos(
    businessUnitId: number,
    scope: OperationalScope,
    params: ListBaseInstaladaParams
  ): Promise<any> {
    const page = resolvePage(params.page);
    const pageSize = resolvePageSize(params.pageSize);
    const sort = resolveSort(params.sort);
    const offset = (page - 1) * pageSize;

    const query = db('base_instalada_ciclos as bic')
      .leftJoin('ativos as a', 'bic.ativo_id', 'a.id')
      .leftJoin('fabricantes as fab', 'a.fabricante_id', 'fab.id')
      .leftJoin('modelos_ativo as mod', 'a.modelo_id', 'mod.id')
      .leftJoin('clientes as cli', 'bic.cliente_id', 'cli.id')
      .leftJoin('projetos as p', 'bic.projeto_id', 'p.id')
      .leftJoin('contratos as c', 'bic.contrato_id', 'c.id')
      .leftJoin(db.raw('localidades as loc ON bic.localidade_id = loc.id AND loc.deleted_at IS NULL'))
      .leftJoin(db.raw('base_instalada_ciclos as bic_sub ON bic.ciclo_substituto_id = bic_sub.id AND bic_sub.deleted_at IS NULL'))
      .leftJoin(db.raw('ativos as a_sub ON bic_sub.ativo_id = a_sub.id AND a_sub.deleted_at IS NULL'))
      .where('bic.business_unit_id', businessUnitId)
      .whereNull('bic.deleted_at');

    if (scope.accessMode === 'PROJECT_RESTRICTED') {
      if (scope.allowedProjectIds.length === 0) {
        return { data: [], total: 0, page, pageSize };
      }
      query.where(function () {
        this.whereIn('bic.projeto_id', scope.allowedProjectIds)
          .orWhereNull('bic.projeto_id');
      });
    }

    if (params.status) query.where('bic.status', params.status);
    if (params.situacao) query.where('bic.situacao', params.situacao);
    if (params.status_operacional) query.where('bic.status_operacional', params.status_operacional);
    if (params.ativo_id) query.where('bic.ativo_id', params.ativo_id);
    if (params.cliente_id) query.where('bic.cliente_id', params.cliente_id);
    if (params.projeto_id)    query.where('bic.projeto_id',    params.projeto_id);
    if (params.contrato_id)   query.where('bic.contrato_id',   params.contrato_id);
    if (params.localidade_id) query.where('bic.localidade_id', params.localidade_id);
    if (params.data_inicio) query.where('bic.data_inicio', '>=', params.data_inicio);
    if (params.data_fim) query.where('bic.data_fim', '<=', params.data_fim);
    if (params.ciclo_codigo) query.where('bic.ciclo_codigo', 'like', `%${params.ciclo_codigo}%`);
    if (params.numero_serie) query.where('a.numero_serie', 'like', `%${params.numero_serie}%`);
    if (params.patrimonio) query.where('a.patrimonio', 'like', `%${params.patrimonio}%`);
    if (params.nf_saida) query.where('bic.nf_saida', 'like', `%${params.nf_saida}%`);
    if (params.nf_saida_serie) query.where('bic.nf_saida_serie', 'like', `%${params.nf_saida_serie}%`);
    if (params.filial_id) query.where('bic.filial_saida_id', params.filial_id);
    if (params.chave_acesso) query.where('bic.chave_acesso_nf_saida', 'like', `%${params.chave_acesso}%`);

    if (params.search) {
      query.andWhere(function () {
        this.where('bic.ciclo_codigo', 'like', `%${params.search}%`)
          .orWhere('a.descricao', 'like', `%${params.search}%`)
          .orWhere('a.numero_serie', 'like', `%${params.search}%`)
          .orWhere('a.patrimonio', 'like', `%${params.search}%`)
          .orWhere('cli.razao_social', 'like', `%${params.search}%`)
          .orWhere('p.codigo_projeto', 'like', `%${params.search}%`)
          .orWhere('p.nome_projeto', 'like', `%${params.search}%`)
          .orWhere('c.numero_contrato', 'like', `%${params.search}%`);
      });
    }

    const totalRes = await query.clone().count('bic.id as count').first();
    const total = totalRes ? Number(totalRes.count) : 0;

    const data = await query
      .select(
        'bic.id', 'bic.business_unit_id', 'bic.ciclo_codigo',
        'bic.ativo_id', 'bic.cliente_id', 'bic.projeto_id', 'bic.contrato_id', 'bic.localidade_id',
        'bic.id_pricing', 'bic.numero_serial_logico',
        'bic.status', 'bic.status_operacional', 'bic.situacao',
        'bic.monitoramento', 'bic.motivo_monitoramento',
        'bic.troca_tecnica', 'bic.ciclo_substituto_id',
        'bic.data_inicio', 'bic.data_fim',
        'bic.created_at', 'bic.updated_at',
        // Usados pela exportação (as colunas saíam vazias sem eles)
        'bic.nf_saida', 'bic.parcela_total', 'bic.parcela_atual', 'bic.valor_amortizacao',
        'a.descricao as ativo_descricao',
        'a.numero_serie', 'a.patrimonio',
        'fab.nome as fabricante_nome', 'mod.nome as modelo_nome',
        'cli.razao_social as cliente_razao_social',
        'p.codigo_projeto', 'p.nome_projeto as projeto_nome',
        'c.numero_contrato', 'c.tipo as tipo_contrato',
        'loc.nome as localidade_nome', 'loc.codigo_localidade',
        'loc.cidade as localidade_cidade', 'loc.estado as localidade_estado',
        'bic_sub.ciclo_codigo as ciclo_substituido_codigo',
        'a_sub.descricao as ciclo_substituido_ativo_descricao',
        'a_sub.numero_serie as ciclo_substituido_numero_serie'
      )
      .orderBy(`bic.${sort}`, 'asc')
      .limit(pageSize)
      .offset(offset);

    return { data: data.map(mapCicloRow), total, page, pageSize };
  }

  // ── Get by ID ─────────────────────────────────────────────────────────────

  static async getCicloById(
    id: number,
    businessUnitId: number,
    scope: OperationalScope
  ): Promise<any> {
    const row = await db('base_instalada_ciclos as bic')
      .leftJoin('ativos as a', 'bic.ativo_id', 'a.id')
      .leftJoin('fabricantes as fab', 'a.fabricante_id', 'fab.id')
      .leftJoin('modelos_ativo as mod', 'a.modelo_id', 'mod.id')
      .leftJoin('clientes as cli', 'bic.cliente_id', 'cli.id')
      .leftJoin('projetos as p', 'bic.projeto_id', 'p.id')
      .leftJoin('contratos as c', 'bic.contrato_id', 'c.id')
      .leftJoin(db.raw('localidades as loc ON bic.localidade_id = loc.id AND loc.deleted_at IS NULL'))
      .leftJoin(db.raw('filiais as fil ON bic.filial_saida_id = fil.id AND fil.deleted_at IS NULL'))
      .leftJoin(db.raw('base_instalada_ciclos as bic_sub ON bic.ciclo_substituto_id = bic_sub.id AND bic_sub.deleted_at IS NULL'))
      .leftJoin(db.raw('ativos as a_sub ON bic_sub.ativo_id = a_sub.id AND a_sub.deleted_at IS NULL'))
      .where('bic.id', id)
      .where('bic.business_unit_id', businessUnitId)
      .whereNull('bic.deleted_at')
      .select(
        'bic.id', 'bic.business_unit_id', 'bic.ciclo_codigo',
        'bic.ativo_id', 'bic.cliente_id', 'bic.projeto_id', 'bic.contrato_id', 'bic.localidade_id',
        'bic.id_pricing', 'bic.numero_serial_logico',
        'bic.status', 'bic.status_operacional', 'bic.situacao',
        'bic.monitoramento', 'bic.motivo_monitoramento',
        'bic.nf_saida', 'bic.nf_saida_serie', 'bic.filial_saida_id',
        'bic.data_nf_saida', 'bic.chave_acesso_nf_saida', 'bic.observacao_fiscal',
        'bic.xml_nf', 'bic.nf_devolucao',
        'bic.troca_tecnica', 'bic.ciclo_substituto_id',
        'bic.observacao', 'bic.localizacao',
        'bic.valor_amortizacao', 'bic.parcela_total', 'bic.parcela_atual', 'bic.saldo_residual',
        'bic.data_inicio', 'bic.data_fim',
        'bic.created_at', 'bic.updated_at',
        'a.descricao as ativo_descricao', 'a.numero_serie', 'a.patrimonio',
        'a.status as ativo_status', 'a.codigo_terceiros',
        'fab.nome as fabricante_nome', 'mod.nome as modelo_nome',
        'cli.razao_social as cliente_razao_social', 'cli.cnpj as cliente_cnpj',
        'p.codigo_projeto', 'p.nome_projeto as projeto_nome', 'p.status as projeto_status',
        'c.numero_contrato', 'c.tipo as tipo_contrato', 'c.status as contrato_status',
        'loc.nome as localidade_nome', 'loc.codigo_localidade',
        'loc.cidade as localidade_cidade', 'loc.estado as localidade_estado',
        'fil.codigo as filial_saida_codigo', 'fil.nome as filial_saida_nome',
        'bic_sub.ciclo_codigo as ciclo_substituido_codigo',
        'a_sub.descricao as ciclo_substituido_ativo_descricao',
        'a_sub.numero_serie as ciclo_substituido_numero_serie'
      )
      .first();

    if (!row) throw Object.assign(new Error('Ciclo não encontrado.'), { status: 404 });

    if (scope.accessMode === 'PROJECT_RESTRICTED' &&
        row.projeto_id !== null &&
        !scope.allowedProjectIds.includes(Number(row.projeto_id))) {
      throw Object.assign(new Error('Acesso não autorizado a este ciclo.'), { status: 403 });
    }

    let historico: any[] = [];
    try {
      const rawHistorico = await db('audit_logs as al')
        .leftJoin('users as u', 'al.actor_user_id', 'u.id')
        .where('al.entity', 'base_instalada_ciclos')
        .where('al.record_id', id)
        .select(
          'al.id', 'al.action', 'al.result',
          'al.created_at as data_hora',
          db.raw("COALESCE(u.name, 'Sistema') as usuario"),
          'al.old_values', 'al.new_values'
        )
        .orderBy('al.created_at', 'desc')
        .limit(20);

      historico = rawHistorico.map((h: any) => {
        let oldValues: any = null;
        let newValues: any = null;
        try { oldValues = h.old_values ? (typeof h.old_values === 'string' ? JSON.parse(h.old_values) : h.old_values) : null; } catch { /* noop */ }
        try { newValues = h.new_values ? (typeof h.new_values === 'string' ? JSON.parse(h.new_values) : h.new_values) : null; } catch { /* noop */ }
        return { id: h.id, action: h.action, result: h.result, data_hora: h.data_hora, usuario: h.usuario, old_values: oldValues, new_values: newValues };
      });
    } catch {
      historico = [];
    }

    return { ...mapCicloRow(row), historico };
  }

  // ── Create ────────────────────────────────────────────────────────────────

  static async createCiclo(
    businessUnitId: number,
    payload: CreateCicloPayload,
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<{ id: number; ciclo_codigo: string }> {
    if (!businessUnitId) {
      throw Object.assign(new Error('Business Unit ativa é obrigatória.'), { status: 400 });
    }

    if (!payload.ativo_id) {
      throw Object.assign(new Error('Ativo é obrigatório.'), { status: 400, field: 'ativo_id' });
    }

    const status = payload.status && VALID_STATUSES.includes(payload.status as any)
      ? payload.status
      : 'PENDENTE';

    // Non-PENDENTE status requires cliente/projeto/contrato
    if (status !== 'PENDENTE') {
      if (!payload.cliente_id) throw Object.assign(new Error('Cliente é obrigatório para este status.'), { status: 400, field: 'cliente_id' });
      if (!payload.projeto_id) throw Object.assign(new Error('Projeto é obrigatório para este status.'), { status: 400, field: 'projeto_id' });
      if (!payload.contrato_id) throw Object.assign(new Error('Contrato é obrigatório para este status.'), { status: 400, field: 'contrato_id' });
    }

    const monitoramento = payload.monitoramento ? toBool(payload.monitoramento) : false;
    const monitoramentoStr = monitoramento ? 'SIM' : 'NAO';

    if (!monitoramento && !payload.motivo_monitoramento) {
      throw Object.assign(
        new Error(MSG_MOTIVO_MONITORAMENTO_OBRIGATORIO),
        { status: 400 }
      );
    }

    if (payload.motivo_monitoramento &&
        !VALID_MOTIVO_MONITORAMENTO.includes(payload.motivo_monitoramento as any)) {
      throw Object.assign(
        new Error(`Motivo de monitoramento inválido. Use: ${VALID_MOTIVO_MONITORAMENTO.join(', ')}.`),
        { status: 400 }
      );
    }

    if (payload.status_operacional &&
        !VALID_STATUS_OPERACIONAL.includes(payload.status_operacional as any)) {
      throw Object.assign(
        new Error(`Status operacional inválido. Use: ${VALID_STATUS_OPERACIONAL.join(', ')}.`),
        { status: 400 }
      );
    }

    // Validate ativo
    const ativo = await db('ativos')
      .where({ id: payload.ativo_id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!ativo) {
      throw Object.assign(new Error('Ativo não encontrado ou não pertence à Business Unit ativa.'), { status: 400, field: 'ativo_id' });
    }
    if (ativo.status !== 'ATIVO') {
      throw Object.assign(new Error('O ativo informado não está ativo.'), { status: 400, field: 'ativo_id' });
    }

    // Validate entities if provided
    if (payload.cliente_id || payload.projeto_id || payload.contrato_id || payload.localidade_id) {
      await this.validateEntitiesForCiclo(
        businessUnitId, scope,
        payload.cliente_id, payload.projeto_id, payload.contrato_id,
        payload.localidade_id
      );
    }

    // Validate troca_tecnica and ciclo_substituto
    const trocaTecnica = payload.troca_tecnica ? toBool(payload.troca_tecnica) : false;
    if (trocaTecnica && payload.ciclo_substituto_id) {
      await this.validateCicloSubstituto(payload.ciclo_substituto_id, businessUnitId);
    }

    // Validate filial_saida_id if provided
    if (payload.filial_saida_id) {
      const { FiliaisService } = await import('./FiliaisService');
      await FiliaisService.validateForCiclo(payload.filial_saida_id, businessUnitId);
    }

    // Validate chave_acesso length (NFe key = 44 digits)
    if (payload.chave_acesso_nf_saida && payload.chave_acesso_nf_saida.replace(/\D/g, '').length !== 44) {
      throw Object.assign(new Error('Chave de acesso NFe deve ter 44 dígitos.'), { status: 400 });
    }

    const dataInicio = payload.data_inicio || todaySaoPaulo();

    // Transactional insert with cycle uniqueness check
    return await db.transaction(async (trx: Knex.Transaction) => {
      // Lock existing active cycle rows for this ativo to prevent concurrent inserts
      const existingActiveCycle = await trx('base_instalada_ciclos')
        .where({ ativo_id: payload.ativo_id, situacao: 'ATIVO' })
        .whereNull('deleted_at')
        .forUpdate()
        .first();

      if (existingActiveCycle) {
        await AuditService.log({
          actorUserId:    actorId,
          businessUnitId: businessUnitId,
          action: 'tentativa_ciclo_duplicado',
          entity: 'base_instalada_ciclos',
          recordId: existingActiveCycle.id,
          result: 'ERROR',
          ipAddress: ip,
          userAgent: ua,
          newValues: { ativo_id: payload.ativo_id, business_unit_id: businessUnitId }
        });
        throw Object.assign(
          new Error('Este ativo já possui um ciclo ativo. Encerre o ciclo atual antes de criar um novo.'), { status: 409, field: 'ativo_id' }
        );
      }

      const cicloCodigo = await this.generateCicloCodigo(trx);

      const [id] = await trx('base_instalada_ciclos').insert({
        business_unit_id: businessUnitId,
        ciclo_codigo: cicloCodigo,
        ativo_id: payload.ativo_id,
        cliente_id: payload.cliente_id ?? null,
        projeto_id: payload.projeto_id ?? null,
        contrato_id: payload.contrato_id ?? null,
        localidade_id: payload.localidade_id ?? null,
        id_pricing: (payload.id_pricing || '').trim() || null,
        numero_serial_logico: (payload.numero_serial_logico || '').trim() || null,
        status,
        status_operacional: payload.status_operacional || null,
        monitoramento,
        motivo_monitoramento: !monitoramento ? (payload.motivo_monitoramento || null) : null,
        nf_saida: (payload.nf_saida || '').trim() || null,
        nf_saida_serie: (payload.nf_saida_serie || '').trim() || null,
        filial_saida_id: payload.filial_saida_id ?? null,
        data_nf_saida: payload.data_nf_saida ?? null,
        chave_acesso_nf_saida: (payload.chave_acesso_nf_saida || '').trim() || null,
        observacao_fiscal: (payload.observacao_fiscal || '').trim() || null,
        xml_nf: (payload.xml_nf || '').trim() || null,
        nf_devolucao: (payload.nf_devolucao || '').trim() || null,
        troca_tecnica: trocaTecnica,
        ciclo_substituto_id: trocaTecnica ? (payload.ciclo_substituto_id ?? null) : null,
        observacao: (payload.observacao || '').trim() || null,
        localizacao: (payload.localizacao || '').trim() || null,
        valor_amortizacao: payload.valor_amortizacao ?? null,
        parcela_total: payload.parcela_total ?? null,
        parcela_atual: payload.parcela_atual ?? null,
        saldo_residual: payload.saldo_residual ?? null,
        data_inicio: dataInicio,
        data_fim: null,
        situacao: 'ATIVO',
      });

      await AuditService.log({
        actorUserId:    actorId,
        businessUnitId: businessUnitId,
        action: 'criacao_ciclo',
        entity: 'base_instalada_ciclos',
        recordId: id,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        newValues: {
          business_unit_id: businessUnitId,
          ciclo_codigo: cicloCodigo,
          ativo_id: payload.ativo_id,
          cliente_id: payload.cliente_id,
          projeto_id: payload.projeto_id,
          contrato_id: payload.contrato_id,
          status,
          situacao: 'ATIVO',
          monitoramento: monitoramentoStr,
          data_inicio: dataInicio,
        }
      });

      // Domain event: ciclo.criado
      const { DomainEventService } = await import('./DomainEventService');
      const cicloSnapshot = await EntitySnapshotService.getCicloSnapshot(id, trx);
      await DomainEventService.recordEvent({
        eventType: 'ciclo.criado',
        aggregateType: 'ciclo',
        aggregateId: id,
        businessUnitId,
        clienteId: payload.cliente_id ?? null,
        projetoId: payload.projeto_id ?? null,
        contratoId: payload.contrato_id ?? null,
        ativoId: payload.ativo_id,
        cicloId: id,
        localidadeId: payload.localidade_id ?? null,
        actorUserId: actorId,
        payload: { ...cicloSnapshot },
      });

      if (trocaTecnica && payload.ciclo_substituto_id) {
        await DomainEventService.recordEvent({
          eventType: 'ciclo.troca_tecnica_iniciada',
          aggregateType: 'ciclo',
          aggregateId: id,
          businessUnitId,
          clienteId: payload.cliente_id ?? null,
          projetoId: payload.projeto_id ?? null,
          contratoId: payload.contrato_id ?? null,
          ativoId: payload.ativo_id,
          cicloId: id,
          localidadeId: payload.localidade_id ?? null,
          actorUserId: actorId,
          payload: {
            ...cicloSnapshot,
            novoCicloId: id,
            novoCicloCodigo: cicloCodigo,
            novoAtivoId: payload.ativo_id,
            cicloSubstituidoId: payload.ciclo_substituto_id,
          },
        });
      }

      return { id, ciclo_codigo: cicloCodigo };
    });
  }

  // ── Update ────────────────────────────────────────────────────────────────

  static async updateCiclo(
    id: number,
    businessUnitId: number,
    payload: UpdateCicloPayload,
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('base_instalada_ciclos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!row) throw Object.assign(new Error('Ciclo não encontrado.'), { status: 404 });

    if (row.situacao === 'ENCERRADO') {
      throw Object.assign(new Error('Ciclo encerrado não pode ser alterado.'), { status: 400 });
    }

    if (scope.accessMode === 'PROJECT_RESTRICTED' &&
        row.projeto_id !== null &&
        !scope.allowedProjectIds.includes(Number(row.projeto_id))) {
      throw Object.assign(new Error('Acesso não autorizado a este ciclo.'), { status: 403 });
    }

    const updates: Record<string, any> = {};

    // Status changes must go through /transicionar-status endpoint
    if (payload.status !== undefined && payload.status !== row.status) {
      throw Object.assign(
        new Error('Alteração de status deve ser feita pela ação de transição do ciclo (POST /transicionar-status).'),
        { status: 400 }
      );
    }

    if (payload.status_operacional !== undefined) {
      if (payload.status_operacional !== null &&
          !VALID_STATUS_OPERACIONAL.includes(payload.status_operacional as any)) {
        throw Object.assign(
          new Error(`Status operacional inválido. Use: ${VALID_STATUS_OPERACIONAL.join(', ')}.`),
          { status: 400 }
        );
      }
      updates.status_operacional = payload.status_operacional;
    }

    // Monitoramento
    const newMonitoramento = payload.monitoramento !== undefined
      ? toBool(payload.monitoramento)
      : toBool(row.monitoramento);

    if (payload.monitoramento !== undefined) {
      updates.monitoramento = newMonitoramento;
    }

    const newMotivoMonitoramento = payload.motivo_monitoramento !== undefined
      ? (payload.motivo_monitoramento || null)
      : row.motivo_monitoramento;

    if (!newMonitoramento) {
      if (!newMotivoMonitoramento) {
        throw Object.assign(
          new Error(MSG_MOTIVO_MONITORAMENTO_OBRIGATORIO),
          { status: 400 }
        );
      }
      if (newMotivoMonitoramento &&
          !VALID_MOTIVO_MONITORAMENTO.includes(newMotivoMonitoramento as any)) {
        throw Object.assign(
          new Error(`Motivo de monitoramento inválido. Use: ${VALID_MOTIVO_MONITORAMENTO.join(', ')}.`),
          { status: 400 }
        );
      }
    }

    if (payload.motivo_monitoramento !== undefined) {
      updates.motivo_monitoramento = newMonitoramento ? null : newMotivoMonitoramento;
    }

    if (payload.nf_saida !== undefined) updates.nf_saida = payload.nf_saida || null;
    if (payload.nf_saida_serie !== undefined) updates.nf_saida_serie = payload.nf_saida_serie || null;
    if (payload.data_nf_saida !== undefined) updates.data_nf_saida = payload.data_nf_saida ?? null;
    if (payload.observacao_fiscal !== undefined) updates.observacao_fiscal = payload.observacao_fiscal || null;

    if (payload.filial_saida_id !== undefined) {
      if (payload.filial_saida_id !== null) {
        const { FiliaisService } = await import('./FiliaisService');
        await FiliaisService.validateForCiclo(payload.filial_saida_id, businessUnitId);
      }
      updates.filial_saida_id = payload.filial_saida_id;
    }

    if (payload.chave_acesso_nf_saida !== undefined) {
      if (payload.chave_acesso_nf_saida && payload.chave_acesso_nf_saida.replace(/\D/g, '').length !== 44) {
        throw Object.assign(new Error('Chave de acesso NFe deve ter 44 dígitos.'), { status: 400 });
      }
      updates.chave_acesso_nf_saida = payload.chave_acesso_nf_saida || null;
    }

    if (payload.xml_nf !== undefined) {
      updates.xml_nf = payload.xml_nf || null;
      // Auto-populate fiscal fields from XML when not explicitly provided
      if (payload.xml_nf) {
        try {
          const { DanfeService } = await import('./DanfeService');
          const nfe = DanfeService.parseNfeXml(payload.xml_nf);
          if (payload.nf_saida === undefined && nfe.numero) updates.nf_saida = nfe.numero;
          if (payload.nf_saida_serie === undefined && nfe.serie) updates.nf_saida_serie = nfe.serie;
          if (payload.data_nf_saida === undefined && nfe.data_emissao) updates.data_nf_saida = nfe.data_emissao;
          if (payload.chave_acesso_nf_saida === undefined && nfe.chave_acesso) updates.chave_acesso_nf_saida = nfe.chave_acesso;
        } catch {
          // XML parse failure is non-fatal — fiscal fields stay as-is
        }
      }
    }
    if (payload.nf_devolucao !== undefined) updates.nf_devolucao = payload.nf_devolucao || null;

    if (payload.troca_tecnica !== undefined) {
      const trocaTecnica = toBool(payload.troca_tecnica);
      updates.troca_tecnica = trocaTecnica;
      if (!trocaTecnica) updates.ciclo_substituto_id = null;
    }

    if (payload.ciclo_substituto_id !== undefined) {
      if (payload.ciclo_substituto_id !== null) {
        await this.validateCicloSubstituto(payload.ciclo_substituto_id, businessUnitId, id);
      }
      updates.ciclo_substituto_id = payload.ciclo_substituto_id;
    }

    if (payload.observacao !== undefined) updates.observacao = payload.observacao || null;
    if (payload.localizacao !== undefined) updates.localizacao = payload.localizacao || null;
    if (payload.valor_amortizacao !== undefined) updates.valor_amortizacao = payload.valor_amortizacao ?? null;
    if (payload.parcela_total !== undefined) updates.parcela_total = payload.parcela_total ?? null;
    if (payload.parcela_atual !== undefined) updates.parcela_atual = payload.parcela_atual ?? null;
    if (payload.saldo_residual !== undefined) updates.saldo_residual = payload.saldo_residual ?? null;

    // Only restrict link (cliente/projeto/contrato) changes if the values ACTUALLY change.
    // Sending the same existing values as part of the payload (e.g. when the form re-submits
    // current data alongside a status change) must NOT trigger this restriction.
    const norm = (v: number | null | undefined) => (v == null ? null : Number(v));
    const clienteActuallyChanging = payload.cliente_id !== undefined &&
      norm(payload.cliente_id) !== norm(row.cliente_id);
    const projetoActuallyChanging = payload.projeto_id !== undefined &&
      norm(payload.projeto_id) !== norm(row.projeto_id);
    const contratoActuallyChanging = payload.contrato_id !== undefined &&
      norm(payload.contrato_id) !== norm(row.contrato_id);

    if (clienteActuallyChanging || projetoActuallyChanging || contratoActuallyChanging) {
      // Restrict actual link changes to PENDENTE / EM_IMPLANTACAO status
      // Use the CURRENT row status (not the target), so transitioning EM_IMPLANTACAO → ATIVO
      // while keeping the same links is allowed.
      const allowLinkChange = ['PENDENTE', 'EM_IMPLANTACAO'].includes(row.status);
      if (!allowLinkChange) {
        throw Object.assign(
          new Error('Não é permitido alterar cliente, projeto ou contrato após o ciclo estar ATIVO.'),
          { status: 400 }
        );
      }
      const targetClienteId    = payload.cliente_id    ?? (row.cliente_id    ? Number(row.cliente_id)    : undefined);
      const targetProjetoId    = payload.projeto_id    ?? (row.projeto_id    ? Number(row.projeto_id)    : undefined);
      const targetContratoId   = payload.contrato_id   ?? (row.contrato_id   ? Number(row.contrato_id)   : undefined);
      const targetLocalidadeId = payload.localidade_id ?? (row.localidade_id ? Number(row.localidade_id) : undefined);
      if (targetClienteId || targetProjetoId || targetContratoId || targetLocalidadeId) {
        await this.validateEntitiesForCiclo(
          businessUnitId, scope,
          targetClienteId, targetProjetoId, targetContratoId,
          targetLocalidadeId
        );
      }
    } else if (payload.localidade_id != null && norm(payload.localidade_id) !== norm(row.localidade_id)) {
      // Troca só da localidade: sem isto aceitava localidade de outra BU, inativa ou de outro cliente.
      const { LocalidadesService } = await import('./LocalidadesService');
      await LocalidadesService.validateForCiclo(
        Number(payload.localidade_id), businessUnitId, row.cliente_id ? Number(row.cliente_id) : null,
      );
    }

    // Always apply the link values that were explicitly included in the payload
    if (payload.cliente_id    !== undefined) updates.cliente_id    = payload.cliente_id    ?? null;
    if (payload.projeto_id    !== undefined) updates.projeto_id    = payload.projeto_id    ?? null;
    if (payload.contrato_id   !== undefined) updates.contrato_id   = payload.contrato_id   ?? null;
    if (payload.localidade_id !== undefined) updates.localidade_id = payload.localidade_id ?? null;

    if (Object.keys(updates).length === 0) return;

    await versionedUpdate(db, 'base_instalada_ciclos', { id }, (payload as any).version, updates);

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'edicao_ciclo',
      entity: 'base_instalada_ciclos',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: {
        status: row.status,
        status_operacional: row.status_operacional,
        situacao: row.situacao,
        monitoramento: fromBool(row.monitoramento),
        cliente_id: row.cliente_id,
        projeto_id: row.projeto_id,
        contrato_id: row.contrato_id,
      },
      newValues: updates
    });

    // Domain events for status/localidade changes
    const { DomainEventService } = await import('./DomainEventService');
    const cicloSnapshot = await EntitySnapshotService.getCicloSnapshot(id);

    // Troca técnica events (emit independently of status/localidade events)
    const trocaTecnicaChanging = payload.troca_tecnica !== undefined &&
      toBool(payload.troca_tecnica) !== !!row.troca_tecnica;
    if (trocaTecnicaChanging) {
      const newTrocaTecnica = toBool(payload.troca_tecnica!);
      if (newTrocaTecnica && updates.ciclo_substituto_id) {
        await DomainEventService.recordEvent({
          eventType: 'ciclo.troca_tecnica_iniciada', aggregateType: 'ciclo', aggregateId: id,
          businessUnitId, clienteId: row.cliente_id ?? null, projetoId: row.projeto_id ?? null,
          contratoId: row.contrato_id ?? null, ativoId: row.ativo_id, cicloId: id,
          localidadeId: row.localidade_id ?? null, actorUserId: actorId,
          payload: {
            ...cicloSnapshot,
            cicloSubstituidoAnteriorId: row.ciclo_substituto_id ?? null,
            cicloSubstituidoNovoId: updates.ciclo_substituto_id,
          },
        });
      } else if (!newTrocaTecnica) {
        await DomainEventService.recordEvent({
          eventType: 'ciclo.troca_tecnica_removida', aggregateType: 'ciclo', aggregateId: id,
          businessUnitId, clienteId: row.cliente_id ?? null, projetoId: row.projeto_id ?? null,
          contratoId: row.contrato_id ?? null, ativoId: row.ativo_id, cicloId: id,
          localidadeId: row.localidade_id ?? null, actorUserId: actorId,
          payload: { ...cicloSnapshot, cicloSubstituidoAnteriorId: row.ciclo_substituto_id ?? null },
        });
      }
    } else if (!trocaTecnicaChanging &&
               payload.ciclo_substituto_id !== undefined &&
               payload.ciclo_substituto_id !== row.ciclo_substituto_id) {
      await DomainEventService.recordEvent({
        eventType: 'ciclo.troca_tecnica_alterada', aggregateType: 'ciclo', aggregateId: id,
        businessUnitId, clienteId: row.cliente_id ?? null, projetoId: row.projeto_id ?? null,
        contratoId: row.contrato_id ?? null, ativoId: row.ativo_id, cicloId: id,
        localidadeId: row.localidade_id ?? null, actorUserId: actorId,
        payload: {
          ...cicloSnapshot,
          cicloSubstituidoAnteriorId: row.ciclo_substituto_id ?? null,
          cicloSubstituidoNovoId: payload.ciclo_substituto_id,
          changes: [{ field: 'ciclo_substituto_id', oldValue: row.ciclo_substituto_id ?? null, newValue: payload.ciclo_substituto_id }],
        },
      });
    }

    // Domain event for fiscal data changes
    const fiscalFields = ['nf_saida', 'nf_saida_serie', 'filial_saida_id', 'data_nf_saida', 'chave_acesso_nf_saida', 'observacao_fiscal'];
    const fiscalChanges = computeFieldChanges(row, updates, fiscalFields, { dateFields: ['data_nf_saida'] });
    if (fiscalChanges.length > 0) {
      await DomainEventService.recordEvent({
        eventType: 'ciclo.dados_fiscais_alterados', aggregateType: 'ciclo', aggregateId: id,
        businessUnitId, clienteId: row.cliente_id ?? null, projetoId: row.projeto_id ?? null,
        contratoId: row.contrato_id ?? null, ativoId: row.ativo_id, cicloId: id,
        localidadeId: row.localidade_id ?? null, actorUserId: actorId,
        payload: {
          ...cicloSnapshot,
          camposAlterados: fiscalChanges.map(c => c.field),
          novosDados: Object.fromEntries(fiscalChanges.map(c => [c.field, c.newValue])),
          changes: fiscalChanges,
        },
      });
    }

    // Localidade change — own dedicated event. Independent from the generic
    // catch-all below so a localidade change never masks other fields that
    // changed in the same request (status changes can't reach this method —
    // see the guard at the top of updateCiclo; they go through
    // transicionarStatusCiclo instead).
    const localidadeChanges = computeFieldChanges(row, updates, ['localidade_id']);
    if (localidadeChanges.length > 0) {
      await DomainEventService.recordEvent({
        eventType: 'ciclo.localidade_alterada', aggregateType: 'ciclo', aggregateId: id,
        businessUnitId, clienteId: row.cliente_id ?? null, projetoId: row.projeto_id ?? null,
        contratoId: row.contrato_id ?? null, ativoId: row.ativo_id, cicloId: id,
        localidadeId: updates.localidade_id ?? null, actorUserId: actorId,
        payload: {
          ...cicloSnapshot,
          localidadeAnterior: localidadeChanges[0].oldValue,
          localidadeNova: localidadeChanges[0].newValue,
          changes: localidadeChanges,
        },
      });
    }

    // Generic catch-all — every other field not covered by a dedicated event
    // above (fiscal fields, localidade, troca técnica). Fires independently
    // of those, so e.g. a request that changes both localidade_id and
    // valor_amortizacao produces both events instead of only one.
    const DEDICATED_FIELDS = new Set(['localidade_id', 'ciclo_substituto_id', 'troca_tecnica', ...fiscalFields]);
    const genericFields = Object.keys(updates).filter(k => !DEDICATED_FIELDS.has(k));
    const genericChanges = computeFieldChanges(row, updates, genericFields, {
      numericFields: ['valor_amortizacao', 'saldo_residual'],
      booleanFields: ['monitoramento'],
    });
    if (genericChanges.length > 0) {
      await DomainEventService.recordEvent({
        eventType: 'ciclo.alterado', aggregateType: 'ciclo', aggregateId: id,
        businessUnitId, clienteId: row.cliente_id ?? null, projetoId: row.projeto_id ?? null,
        contratoId: row.contrato_id ?? null, ativoId: row.ativo_id, cicloId: id,
        localidadeId: row.localidade_id ?? null, actorUserId: actorId,
        payload: {
          ...cicloSnapshot,
          alteracoes: genericChanges.map(c => c.field),
          changes: genericChanges,
        },
      });
    }
  }

  // ── Transicionar Status (state machine) ──────────────────────────────────

  /**
   * Executes a validated status transition for a ciclo.
   * Called by TransicaoController and integration tests.
   */
  static async transicionarStatusCiclo(
    id: number,
    businessUnitId: number,
    payload: {
      status: string;
      motivo?: string;
      justificativa?: string;
      data_evento?: string;
      // NF de Devolução fields (required for DEVOLVIDO transition)
      nf_devolucao_numero?: string;
      nf_devolucao_serie?: string;
      nf_devolucao_data_emissao?: string;
      nf_devolucao_chave_acesso?: string;
      nf_devolucao_xml?: string;
      nf_devolucao_filial_entrada_id?: number;
      nf_devolucao_observacao?: string;
    },
    scope: OperationalScope,
    actorId: number
  ): Promise<{ status: string; situacao: string; proximas_transicoes: any[] }> {
    const { CicloStateMachine } = await import('./CicloStateMachine');
    const { CICLO_STATUS_LABELS } = await import('../types/CicloStatus');
    const { AuditService } = await import('./AuditService');

    const {
      status: targetStatus, motivo, justificativa, data_evento,
      nf_devolucao_numero, nf_devolucao_serie, nf_devolucao_data_emissao,
      nf_devolucao_chave_acesso, nf_devolucao_xml,
      nf_devolucao_filial_entrada_id, nf_devolucao_observacao,
    } = payload;

    const nfDevolucaoFields = {
      nf_devolucao_numero, nf_devolucao_serie, nf_devolucao_data_emissao,
      nf_devolucao_chave_acesso, nf_devolucao_xml,
      nf_devolucao_filial_entrada_id, nf_devolucao_observacao,
    };

    const row = await db('base_instalada_ciclos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!row) throw Object.assign(new Error('Ciclo não encontrado.'), { status: 404 });

    if (scope.accessMode === 'PROJECT_RESTRICTED' && row.projeto_id !== null) {
      if (!scope.allowedProjectIds.includes(Number(row.projeto_id))) {
        throw Object.assign(new Error('Acesso não autorizado a este ciclo.'), { status: 403 });
      }
    }

    const currentStatus = row.status;
    const validation = CicloStateMachine.validateTransition(
      currentStatus, targetStatus, row,
      { motivo, justificativa, ...nfDevolucaoFields }
    );

    if (!validation.valid) {
      await AuditService.log({
        actorUserId:    actorId,
        businessUnitId: businessUnitId,
        action: 'tentativa_transicao_invalida',
        entity: 'base_instalada_ciclos',
        recordId: id,
        result: 'ERROR',
        oldValues: { status: currentStatus },
        newValues: { status: targetStatus, motivo },
      });
      throw Object.assign(new Error(validation.reason ?? 'Transição inválida.'), { status: 400 });
    }

    const newSituacao = CicloStateMachine.getSituacao(targetStatus);
    const fieldUpdates = CicloStateMachine.getTransitionFieldUpdates(
      targetStatus, motivo, justificativa, data_evento, actorId, nfDevolucaoFields
    );
    const updates: Record<string, any> = { status: targetStatus, situacao: newSituacao, ...fieldUpdates };

    await db.transaction(async trx => {
      await trx('base_instalada_ciclos').where({ id }).update(updates);
      await trx('ciclo_status_history').insert({
        ciclo_id:         id,
        business_unit_id: businessUnitId,
        status_anterior:  currentStatus,
        status_novo:      targetStatus,
        motivo:           motivo || null,
        justificativa:    justificativa || null,
        changed_by:       actorId,
        changed_at:       new Date(),
        metadata_json:    JSON.stringify({ data_evento, cicloCodigo: row.ciclo_codigo }),
      });
    });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'transicao_status_ciclo',
      entity: 'base_instalada_ciclos',
      recordId: id,
      result: 'SUCCESS',
      oldValues: { status: currentStatus, situacao: row.situacao },
      newValues: { status: targetStatus, situacao: newSituacao, motivo },
    });

    const { DomainEventService } = await import('./DomainEventService');
    const cicloSnapshot = await EntitySnapshotService.getCicloSnapshot(id);
    const basePayload = {
      ...cicloSnapshot,
      statusAnterior: currentStatus, statusNovo: targetStatus, motivo, changedBy: actorId,
      changes: [{ field: 'status', oldValue: currentStatus, newValue: targetStatus }],
    };
    await DomainEventService.recordEvent({
      eventType: 'ciclo.status_alterado', aggregateType: 'ciclo', aggregateId: id,
      businessUnitId, clienteId: row.cliente_id ?? null, projetoId: row.projeto_id ?? null,
      contratoId: row.contrato_id ?? null, ativoId: row.ativo_id,
      cicloId: id, localidadeId: row.localidade_id ?? null, actorUserId: actorId,
      payload: basePayload,
    });

    const updatedRow = { ...row, ...updates };
    const proximasTransicoes = CicloStateMachine.getNextTransitions(targetStatus, updatedRow);

    return { status: targetStatus, situacao: newSituacao, proximas_transicoes: proximasTransicoes };
  }

  // ── Encerrar ──────────────────────────────────────────────────────────────

  static async encerrarCiclo(
    id: number,
    businessUnitId: number,
    payload: EncerrarCicloPayload,
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    if (!payload.statusFinal || !VALID_STATUS_ENCERRAMENTO.includes(payload.statusFinal as any)) {
      throw Object.assign(
        new Error(`Status de encerramento inválido. Use: ${VALID_STATUS_ENCERRAMENTO.join(', ')}.`),
        { status: 400 }
      );
    }

    const row = await db('base_instalada_ciclos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!row) throw Object.assign(new Error('Ciclo não encontrado.'), { status: 404 });

    if (row.situacao === 'ENCERRADO') {
      throw Object.assign(new Error('Ciclo já está encerrado.'), { status: 400 });
    }

    if (scope.accessMode === 'PROJECT_RESTRICTED' &&
        row.projeto_id !== null &&
        !scope.allowedProjectIds.includes(Number(row.projeto_id))) {
      throw Object.assign(new Error('Acesso não autorizado a este ciclo.'), { status: 403 });
    }

    // Only ATIVO cycles can be terminated
    const allowedForEncerramento = ['ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'EM_IMPLANTACAO', 'PENDENTE'];
    if (!allowedForEncerramento.includes(row.status)) {
      throw Object.assign(
        new Error(`Ciclo com status ${row.status} não pode ser encerrado diretamente.`),
        { status: 400 }
      );
    }

    if (!payload.motivoEncerramento || !payload.motivoEncerramento.trim()) {
      throw Object.assign(new Error('Motivo de encerramento é obrigatório.'), { status: 400 });
    }
    if (payload.motivoEncerramento.trim().length > 500) {
      throw Object.assign(new Error('Motivo de encerramento deve ter no máximo 500 caracteres.'), { status: 400, field: 'motivoEncerramento' });
    }

    if (payload.statusFinal === 'DEVOLVIDO' && !payload.nf_devolucao && !payload.observacao) {
      throw Object.assign(
        new Error('Para devolução, informe o NF de devolução ou uma justificativa na observação.'),
        { status: 400 }
      );
    }

    const dataFim = todaySaoPaulo();

    const updateData: Record<string, any> = {
      status: payload.statusFinal,
      situacao: 'ENCERRADO',
      data_fim: dataFim,
      // O motivo ia só para a auditoria e o evento; o ciclo ficava sem ele.
      motivo_encerramento: payload.motivoEncerramento.trim(),
    };

    if (payload.nf_devolucao) updateData.nf_devolucao = payload.nf_devolucao;
    if (payload.observacao) updateData.observacao = payload.observacao;

    await db('base_instalada_ciclos').where({ id }).update(updateData);

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'encerramento_ciclo',
      entity: 'base_instalada_ciclos',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: {
        status: row.status,
        situacao: row.situacao,
        data_fim: row.data_fim,
      },
      newValues: {
        status: payload.statusFinal,
        situacao: 'ENCERRADO',
        data_fim: dataFim,
        motivo_encerramento: payload.motivoEncerramento.trim(),
        observacao: payload.observacao,
        nf_devolucao: payload.nf_devolucao,
      }
    });

    // Domain event: ciclo.encerrado
    const { DomainEventService: DE2 } = await import('./DomainEventService');
    const cicloSnapshotEncerrado = await EntitySnapshotService.getCicloSnapshot(id);
    await DE2.recordEvent({
      eventType: 'ciclo.encerrado', aggregateType: 'ciclo', aggregateId: id,
      businessUnitId, clienteId: row.cliente_id ?? null, projetoId: row.projeto_id ?? null,
      contratoId: row.contrato_id ?? null, ativoId: row.ativo_id, cicloId: id,
      localidadeId: row.localidade_id ?? null, actorUserId: actorId,
      payload: {
        ...cicloSnapshotEncerrado,
        statusFinal: payload.statusFinal, motivo: payload.motivoEncerramento.trim(), dataFim,
      },
    });
  }

  // ── Delete (logical cancel) ───────────────────────────────────────────────

  static async deleteCiclo(
    id: number,
    businessUnitId: number,
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('base_instalada_ciclos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!row) throw Object.assign(new Error('Ciclo não encontrado.'), { status: 404 });

    if (row.situacao === 'ENCERRADO') {
      throw Object.assign(new Error('Ciclo encerrado não pode ser cancelado.'), { status: 400 });
    }

    if (scope.accessMode === 'PROJECT_RESTRICTED' &&
        row.projeto_id !== null &&
        !scope.allowedProjectIds.includes(Number(row.projeto_id))) {
      throw Object.assign(new Error('Acesso não autorizado a este ciclo.'), { status: 403 });
    }

    const now = new Date();
    await db('base_instalada_ciclos').where({ id }).update({
      status: 'CANCELADO',
      situacao: 'ENCERRADO',
      data_fim: todaySaoPaulo(now), // dia de São Paulo (em UTC, das 21h à meia-noite gravava o dia seguinte)
      deleted_at: now,
    });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'cancelamento_ciclo',
      entity: 'base_instalada_ciclos',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { status: row.status, situacao: row.situacao },
      newValues: { status: 'CANCELADO', situacao: 'ENCERRADO', deleted_at: now.toISOString() }
    });

    // Domain event: ciclo.cancelado
    const { DomainEventService: DE3 } = await import('./DomainEventService');
    const cicloSnapshotCancelado = await EntitySnapshotService.getCicloSnapshot(id);
    await DE3.recordEvent({
      eventType: 'ciclo.cancelado', aggregateType: 'ciclo', aggregateId: id,
      businessUnitId, clienteId: row.cliente_id ?? null, projetoId: row.projeto_id ?? null,
      contratoId: row.contrato_id ?? null, ativoId: row.ativo_id, cicloId: id,
      localidadeId: row.localidade_id ?? null, actorUserId: actorId,
      payload: { ...cicloSnapshotCancelado, statusAnterior: row.status },
    });
  }

  // ── Check active cycle (used by other services) ───────────────────────────

  static async hasActiveCycle(entityField: 'ativo_id' | 'cliente_id' | 'projeto_id' | 'contrato_id', entityId: number): Promise<boolean> {
    const row = await db('base_instalada_ciclos')
      .where({ [entityField]: entityId, situacao: 'ATIVO' })
      .whereNull('deleted_at')
      .first();
    return !!row;
  }

  // ─── Private helpers ──────────────────────────────────────────────────────

  private static async generateCicloCodigo(trx: Knex.Transaction): Promise<string> {
    const year = cicloCodigoYear();
    const result = await trx.raw(
      `SELECT COALESCE(MAX(CAST(SUBSTRING_INDEX(ciclo_codigo, '-', -1) AS UNSIGNED)), 0) + 1 AS next_seq
       FROM base_instalada_ciclos
       FOR UPDATE`
    );
    const seq: number = result[0][0]?.next_seq ?? 1;
    return `BI-${year}-${String(seq).padStart(6, '0')}`;
  }

  private static async validateEntitiesForCiclo(
    businessUnitId: number,
    scope: OperationalScope,
    clienteId?: number,
    projetoId?: number,
    contratoId?: number,
    localidadeId?: number
  ): Promise<void> {
    if (clienteId) {
      const cliente = await db('clientes')
        .where({ id: clienteId, business_unit_id: businessUnitId })
        .whereNull('deleted_at')
        .first();
      if (!cliente) {
        throw Object.assign(new Error('Cliente não encontrado ou não pertence à Business Unit ativa.'), { status: 400, field: 'cliente_id' });
      }
      if (cliente.status !== 'ATIVO') {
        throw Object.assign(new Error('O cliente informado não está ativo.'), { status: 400, field: 'cliente_id' });
      }
    }

    if (projetoId) {
      const projeto = await db('projetos')
        .where({ id: projetoId, business_unit_id: businessUnitId })
        .whereNull('deleted_at')
        .first();
      if (!projeto) {
        throw Object.assign(new Error('Projeto não encontrado ou não pertence à Business Unit ativa.'), { status: 400, field: 'projeto_id' });
      }
      if (projeto.status !== 'ATIVO') {
        throw Object.assign(new Error('O projeto informado não está ativo.'), { status: 400, field: 'projeto_id' });
      }
      if (scope.accessMode === 'PROJECT_RESTRICTED' && !scope.allowedProjectIds.includes(projetoId)) {
        throw Object.assign(new Error('Acesso não autorizado ao projeto informado.'), { status: 403 });
      }
    }

    if (contratoId) {
      const contrato = await db('contratos')
        .where({ id: contratoId, business_unit_id: businessUnitId })
        .whereNull('deleted_at')
        .first();
      if (!contrato) {
        throw Object.assign(new Error('Contrato não encontrado ou não pertence à Business Unit ativa.'), { status: 400, field: 'contrato_id' });
      }
      if (contrato.status !== 'ATIVO') {
        throw Object.assign(new Error('O contrato informado não está ativo.'), { status: 400, field: 'contrato_id' });
      }

      if (projetoId && Number(contrato.projeto_id) !== projetoId) {
        throw Object.assign(new Error('O contrato informado não pertence ao projeto selecionado.'), { status: 400, field: 'contrato_id' });
      }
    }

    if (clienteId && projetoId) {
      const clienteProjeto = await db('cliente_projetos')
        .where({ cliente_id: clienteId, projeto_id: projetoId, ativo: true })
        .whereNull('deleted_at')
        .first();
      if (!clienteProjeto) {
        throw Object.assign(new Error('O cliente não está vinculado ao projeto selecionado.'), { status: 400, field: 'cliente_id' });
      }
    }

    if (clienteId && contratoId) {
      const clienteContrato = await db('cliente_contratos')
        .where({ cliente_id: clienteId, contrato_id: contratoId, ativo: true })
        .whereNull('deleted_at')
        .first();
      if (!clienteContrato) {
        throw Object.assign(new Error('O cliente não está vinculado ao contrato selecionado.'), { status: 400, field: 'cliente_id' });
      }
    }

    // Validate localidade if provided
    if (localidadeId) {
      const { LocalidadesService } = await import('./LocalidadesService');
      await LocalidadesService.validateForCiclo(localidadeId, businessUnitId, clienteId ?? null);
    }
  }

  private static async validateCicloSubstituto(cicloSubstitutoId: number, businessUnitId: number, currentCicloId?: number): Promise<void> {
    if (currentCicloId !== undefined && cicloSubstitutoId === currentCicloId) {
      throw Object.assign(
        new Error('O ciclo substituto não pode ser o próprio ciclo.'), { status: 400, field: 'ciclo_substituto_id' }
      );
    }
    const sub = await db('base_instalada_ciclos')
      .where({ id: cicloSubstitutoId, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    if (!sub) {
      throw Object.assign(
        new Error('Ciclo substituto não encontrado ou não pertence à Business Unit ativa.'), { status: 400, field: 'ciclo_substituto_id' }
      );
    }
    if (sub.situacao !== 'ATIVO') {
      throw Object.assign(
        new Error('O ciclo substituto informado não está ativo.'), { status: 400, field: 'ciclo_substituto_id' }
      );
    }
  }

  // ── Histórico paginado ────────────────────────────────────────────────────

  static async getHistorico(
    id: number,
    businessUnitId: number,
    scope: OperationalScope,
    params: { page?: number; pageSize?: number; sort?: 'asc' | 'desc' }
  ): Promise<any> {
    const row = await db('base_instalada_ciclos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .select('id', 'ciclo_codigo', 'projeto_id')
      .first();
    if (!row) throw Object.assign(new Error('Ciclo não encontrado.'), { status: 404 });

    if (scope.accessMode === 'PROJECT_RESTRICTED' &&
        row.projeto_id !== null &&
        !scope.allowedProjectIds.includes(Number(row.projeto_id))) {
      throw Object.assign(new Error('Acesso não autorizado a este ciclo.'), { status: 403 });
    }

    const page     = resolvePage(params.page);
    const pageSize = Math.min(resolvePageSize(params.pageSize), 100);
    const sort     = params.sort === 'asc' ? 'asc' : 'desc';
    const offset   = (page - 1) * pageSize;

    const [totalRow, rows] = await Promise.all([
      db('audit_logs').where('entity', 'base_instalada_ciclos').where('record_id', id).count('id as total').first(),
      db('audit_logs as al')
        .leftJoin('users as u', 'al.actor_user_id', 'u.id')
        .where('al.entity', 'base_instalada_ciclos')
        .where('al.record_id', id)
        .select(
          'al.id', 'al.action', 'al.result',
          'al.created_at as data_hora',
          db.raw("COALESCE(u.name, 'Sistema') as usuario"),
          'al.old_values', 'al.new_values'
        )
        .orderBy('al.created_at', sort)
        .limit(pageSize)
        .offset(offset),
    ]);

    const total = Number(totalRow?.total ?? 0);
    const data = rows.map((h: any) => {
      let oldValues: any = null;
      let newValues: any = null;
      try { oldValues = h.old_values ? (typeof h.old_values === 'string' ? JSON.parse(h.old_values) : h.old_values) : null; } catch { /* noop */ }
      try { newValues = h.new_values ? (typeof h.new_values === 'string' ? JSON.parse(h.new_values) : h.new_values) : null; } catch { /* noop */ }
      return { id: h.id, action: h.action, result: h.result, data_hora: h.data_hora, usuario: h.usuario, old_values: oldValues, new_values: newValues };
    });

    return { data, total, page, pageSize, ciclo_id: id, ciclo_codigo: row.ciclo_codigo };
  }

  // ── Timeline ─────────────────────────────────────────────────────────────

  static async getTimeline(id: number, businessUnitId: number, scope: OperationalScope): Promise<any> {
    const row = await db('base_instalada_ciclos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .select('id', 'ciclo_codigo', 'status', 'situacao', 'data_inicio', 'data_fim', 'projeto_id', 'created_at')
      .first();

    if (!row) throw Object.assign(new Error('Ciclo não encontrado.'), { status: 404 });

    if (scope.accessMode === 'PROJECT_RESTRICTED' &&
        row.projeto_id !== null &&
        !scope.allowedProjectIds.includes(Number(row.projeto_id))) {
      throw Object.assign(new Error('Acesso não autorizado a este ciclo.'), { status: 403 });
    }

    const auditRows = await db('audit_logs as al')
      .leftJoin('users as u', 'al.actor_user_id', 'u.id')
      .where('al.entity', 'base_instalada_ciclos')
      .where('al.record_id', id)
      .where('al.result', 'SUCCESS')
      .whereIn('al.action', ['criacao_ciclo', 'criacao_ciclo_integracao', 'edicao_ciclo', 'transicao_status_ciclo', 'encerramento_ciclo', 'cancelamento_ciclo'])
      .select(
        'al.id', 'al.action', 'al.created_at',
        db.raw("COALESCE(u.name, 'Sistema') as usuario"),
        'al.old_values', 'al.new_values'
      )
      .orderByRaw('al.created_at ASC, al.id ASC');

    const parsed = auditRows.map((r: any) => ({
      ...r,
      old_values: parseJsonSafe(r.old_values),
      new_values: parseJsonSafe(r.new_values),
    }));

    const timeline = buildTimelineEvents(parsed, row);
    const resumo = buildTimelineResumo(timeline, row);

    return {
      ciclo: {
        id: row.id,
        ciclo_codigo: row.ciclo_codigo,
        status_atual: row.status,
        situacao: row.situacao,
        // O driver devolve Date: String(Date) dava "Mon Jun 01" em vez de "2026-06-01".
        data_inicio: row.data_inicio ? calendarDay(row.data_inicio) : null,
        data_fim: row.data_fim ? calendarDay(row.data_fim) : null,
      },
      timeline,
      resumo,
      limitacao: timeline.length === 0 ? 'Histórico detalhado ainda não disponível para este ciclo.' : undefined,
    };
  }

  // ── List Ciclos Por Ativo (grouped view) ──────────────────────────────────

  static async listCiclosPorAtivo(
    businessUnitId: number,
    scope: OperationalScope,
    params: ListBaseInstaladaParams
  ): Promise<any> {
    const page = resolvePage(params.page);
    const pageSize = resolvePageSize(params.pageSize);
    const offset = (page - 1) * pageSize;

    if (scope.accessMode === 'PROJECT_RESTRICTED' && scope.allowedProjectIds.length === 0) {
      return { data: [], total: 0, page, pageSize };
    }

    const baseQuery = db('base_instalada_ciclos as bic')
      .leftJoin('ativos as a', 'bic.ativo_id', 'a.id')
      .leftJoin('clientes as cli', 'bic.cliente_id', 'cli.id')
      .where('bic.business_unit_id', businessUnitId)
      .whereNull('bic.deleted_at');

    if (scope.accessMode === 'PROJECT_RESTRICTED') {
      baseQuery.where(function () {
        this.whereIn('bic.projeto_id', scope.allowedProjectIds).orWhereNull('bic.projeto_id');
      });
    }

    if (params.status) baseQuery.where('bic.status', params.status);
    if (params.situacao) baseQuery.where('bic.situacao', params.situacao);
    if (params.status_operacional) baseQuery.where('bic.status_operacional', params.status_operacional);
    if (params.ativo_id) baseQuery.where('bic.ativo_id', params.ativo_id);
    if (params.cliente_id) baseQuery.where('bic.cliente_id', params.cliente_id);
    if (params.projeto_id)    baseQuery.where('bic.projeto_id',    params.projeto_id);
    if (params.contrato_id)   baseQuery.where('bic.contrato_id',   params.contrato_id);
    if (params.localidade_id) baseQuery.where('bic.localidade_id', params.localidade_id);
    if (params.data_inicio) baseQuery.where('bic.data_inicio', '>=', params.data_inicio);
    if (params.data_fim) baseQuery.where('bic.data_fim', '<=', params.data_fim);
    if (params.numero_serie) baseQuery.where('a.numero_serie', 'like', `%${params.numero_serie}%`);
    if (params.patrimonio) baseQuery.where('a.patrimonio', 'like', `%${params.patrimonio}%`);
    if (params.ciclo_codigo) baseQuery.where('bic.ciclo_codigo', 'like', `%${params.ciclo_codigo}%`);

    if (params.search) {
      baseQuery.andWhere(function () {
        this.where('bic.ciclo_codigo', 'like', `%${params.search}%`)
          .orWhere('a.descricao', 'like', `%${params.search}%`)
          .orWhere('a.numero_serie', 'like', `%${params.search}%`)
          .orWhere('a.patrimonio', 'like', `%${params.search}%`)
          .orWhere('cli.razao_social', 'like', `%${params.search}%`);
      });
    }

    const [totalRow, ativoIdRows] = await Promise.all([
      baseQuery.clone().countDistinct('bic.ativo_id as total').first(),
      baseQuery.clone()
        .select('bic.ativo_id')
        .groupBy('bic.ativo_id')
        .orderBy('bic.ativo_id', 'asc')
        .limit(pageSize)
        .offset(offset),
    ]);

    const total = Number(totalRow?.total ?? 0);
    if (ativoIdRows.length === 0) return { data: [], total, page, pageSize };

    const ativoIds = ativoIdRows.map((r: any) => r.ativo_id);

    const [ativosData, ciclosData] = await Promise.all([
      db('ativos as a')
        .whereIn('a.id', ativoIds)
        .leftJoin(db.raw('tipos_ativo as ta ON a.tipo_ativo_id = ta.id AND ta.deleted_at IS NULL'))
        .leftJoin(db.raw('fabricantes as f ON a.fabricante_id = f.id AND f.deleted_at IS NULL'))
        .leftJoin(db.raw('modelos_ativo as ma ON a.modelo_id = ma.id AND ma.deleted_at IS NULL'))
        .select(
          'a.id', 'a.descricao', 'a.numero_serie', 'a.numero_serie_logico', 'a.patrimonio', 'a.status',
          'ta.nome as tipo_ativo', 'f.nome as fabricante', 'ma.nome as modelo'
        ),
      db('base_instalada_ciclos as bic')
        .whereIn('bic.ativo_id', ativoIds)
        .where('bic.business_unit_id', businessUnitId)
        .whereNull('bic.deleted_at')
        .leftJoin('clientes as cli', 'bic.cliente_id', 'cli.id')
        .leftJoin('projetos as p', 'bic.projeto_id', 'p.id')
        .leftJoin('contratos as c', 'bic.contrato_id', 'c.id')
        .leftJoin(db.raw('localidades as loc ON bic.localidade_id = loc.id AND loc.deleted_at IS NULL'))
        .leftJoin(db.raw('base_instalada_ciclos as bic_sub ON bic.ciclo_substituto_id = bic_sub.id AND bic_sub.deleted_at IS NULL'))
        .leftJoin(db.raw('ativos as a_sub ON bic_sub.ativo_id = a_sub.id AND a_sub.deleted_at IS NULL'))
        .select(
          'bic.id', 'bic.ciclo_codigo', 'bic.ativo_id',
          'bic.status', 'bic.status_operacional', 'bic.situacao',
          'bic.monitoramento', 'bic.troca_tecnica',
          'bic.nf_saida', 'bic.nf_devolucao',
          'bic.valor_amortizacao', 'bic.parcela_total', 'bic.parcela_atual', 'bic.saldo_residual',
          'bic.data_inicio', 'bic.data_fim',
          'bic.cliente_id', 'bic.projeto_id', 'bic.contrato_id', 'bic.localidade_id',
          'bic.ciclo_substituto_id', 'bic.observacao',
          'bic.created_at', 'bic.updated_at',
          'cli.razao_social as cliente_razao_social',
          'p.codigo_projeto', 'p.nome_projeto as projeto_nome',
          'c.numero_contrato', 'c.tipo as tipo_contrato',
          'loc.nome as localidade_nome', 'loc.codigo_localidade',
          'loc.cidade as localidade_cidade', 'loc.estado as localidade_estado',
          'bic_sub.ciclo_codigo as ciclo_substituido_codigo',
          'a_sub.descricao as ciclo_substituido_ativo_descricao',
          'a_sub.numero_serie as ciclo_substituido_numero_serie'
        )
        .orderBy([{ column: 'bic.ativo_id', order: 'asc' }, { column: 'bic.data_inicio', order: 'desc' }]),
    ]);

    const ciclosMap: Record<number, any[]> = {};
    for (const c of ciclosData) {
      if (!ciclosMap[c.ativo_id]) ciclosMap[c.ativo_id] = [];
      ciclosMap[c.ativo_id].push(mapCicloRow(c));
    }

    const getStatusAtual = (ciclos: any[]): string => {
      const ativo = ciclos.find(c => c.situacao === 'ATIVO');
      return ativo ? ativo.status : (ciclos[0]?.status ?? '—');
    };

    const getProjetoAtual = (ciclos: any[]): { projeto_id_atual: number | null; projeto_codigo_atual: string | null; projeto_nome_atual: string | null } => {
      const cicloAtivo = ciclos.find(c => c.situacao === 'ATIVO');
      const ref = cicloAtivo ?? ciclos[0];
      return {
        projeto_id_atual: ref?.projeto_id ?? null,
        projeto_codigo_atual: ref?.codigo_projeto ?? null,
        projeto_nome_atual: ref?.projeto_nome ?? null,
      };
    };

    const data = ativoIds.map((id: number) => {
      const ativo = ativosData.find((a: any) => a.id === id);
      const ciclos = ciclosMap[id] ?? [];
      const projetoAtual = getProjetoAtual(ciclos);
      return {
        ativo_id: id,
        descricao: ativo?.descricao ?? '',
        numero_serie: ativo?.numero_serie ?? null,
        numero_serie_logico: ativo?.numero_serie_logico ?? null,
        patrimonio: ativo?.patrimonio ?? null,
        status_ativo: ativo?.status ?? '',
        tipo_ativo: ativo?.tipo_ativo ?? null,
        fabricante: ativo?.fabricante ?? null,
        modelo: ativo?.modelo ?? null,
        total_ciclos: ciclos.length,
        status_atual: getStatusAtual(ciclos),
        projeto_id_atual: projetoAtual.projeto_id_atual,
        projeto_codigo_atual: projetoAtual.projeto_codigo_atual,
        projeto_nome_atual: projetoAtual.projeto_nome_atual,
        ciclos,
      };
    });

    return { data, total, page, pageSize };
  }
}
