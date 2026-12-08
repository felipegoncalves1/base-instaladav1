import db from '../config/db';
import type { OperationalScope } from './OperationalScopeService';
import { AttachmentsService } from './AttachmentsService';

// ─── Helpers ──────────────────────────────────────────────────────────────────

function n(v: any): number { return Number(v ?? 0); }

/**
 * Apply PROJECT_RESTRICTED filter to a ciclos query.
 * Ciclo sem projeto entra, como na listagem da Base Instalada, na Início e no dashboard.
 */
function applyScopeFilter(q: any, scope: OperationalScope) {
  if (!scope.isGlobalBuAccess) {
    if (scope.allowedProjectIds.length === 0) return q.whereRaw('1=0');
    q = q.where(function (this: any) {
      this.whereIn('bic.projeto_id', scope.allowedProjectIds).orWhereNull('bic.projeto_id');
    });
  }
  return q;
}

// ─── Dossiê do Ativo ──────────────────────────────────────────────────────────

export class DossieService {

  public static async getAtivoDossie(
    ativoId: number,
    buId: number,
    scope: OperationalScope
  ): Promise<any> {
    // 1. Validate ativo exists in BU
    const ativo = await db('ativos as a')
      .leftJoin('fabricantes as fab',   'fab.id',  'a.fabricante_id')
      .leftJoin('tecnologias as tec',   'tec.id',  'a.tecnologia_id')
      .leftJoin('modelos_ativo as mod', 'mod.id',  'a.modelo_id')
      .leftJoin('tipos_ativo as tip',   'tip.id',  'a.tipo_ativo_id')
      .where({ 'a.id': ativoId, 'a.business_unit_id': buId })
      .whereNull('a.deleted_at')
      .select(
        'a.id', 'a.descricao', 'a.numero_serie', 'a.patrimonio', 'a.status',
        'a.codigo_terceiros', 'a.business_unit_id', 'a.created_at',
        'fab.nome as fabricante_nome',
        'fab.codigo_terceiros as fabricante_codigo_terceiros',
        'tec.nome as tecnologia_nome',
        'tec.codigo_terceiros as tecnologia_codigo_terceiros',
        'mod.nome as modelo_nome',
        'mod.part_number as modelo_part_number',
        'mod.codigo_terceiros as modelo_codigo_terceiros',
        'tip.nome as tipo_ativo_nome',
        'tip.codigo_terceiros as tipo_ativo_codigo_terceiros',
      )
      .first();

    if (!ativo) throw Object.assign(new Error('Ativo não encontrado ou não pertence à BU ativa.'), { status: 404 });

    // 2. All ciclos for this ativo (respect PROJECT_RESTRICTED)
    let ciclosQ = db('base_instalada_ciclos as bic')
      .leftJoin('clientes as cli',     'cli.id',     'bic.cliente_id')
      .leftJoin('projetos as proj',    'proj.id',    'bic.projeto_id')
      .leftJoin('contratos as ctr',    'ctr.id',     'bic.contrato_id')
      .leftJoin('localidades as loc',  'loc.id',     'bic.localidade_id')
      .leftJoin(db.raw('filiais as fil ON bic.filial_saida_id = fil.id AND fil.deleted_at IS NULL'))
      .where({ 'bic.ativo_id': ativoId, 'bic.business_unit_id': buId })
      .whereNull('bic.deleted_at');

    ciclosQ = applyScopeFilter(ciclosQ, scope);

    const allCiclos = await ciclosQ
      .select(
        'bic.id', 'bic.ciclo_codigo', 'bic.status', 'bic.situacao',
        'bic.data_inicio', 'bic.data_fim', 'bic.monitoramento',
        'bic.motivo_monitoramento', 'bic.status_operacional',
        'bic.valor_amortizacao', 'bic.saldo_residual',
        'bic.parcela_total', 'bic.parcela_atual',
        'bic.nf_saida', 'bic.nf_saida_serie', 'bic.filial_saida_id',
        'bic.data_nf_saida', 'bic.chave_acesso_nf_saida', 'bic.observacao_fiscal',
        'fil.codigo as filial_saida_codigo', 'fil.nome as filial_saida_nome',
        'bic.cliente_id', 'cli.razao_social as cliente_nome',
        'bic.projeto_id', 'proj.codigo_projeto', 'proj.nome_projeto',
        'bic.contrato_id', 'ctr.numero_contrato',
        'bic.localidade_id', 'loc.nome as localidade_nome', 'loc.cidade as localidade_cidade', 'loc.estado as localidade_estado',
        'bic.created_at as ciclo_created_at',
      )
      .orderBy('bic.data_inicio', 'desc');

    // 3. Summary
    // "Ciclo atual" = ciclo ainda não encerrado (situação ATIVO, qualquer status).
    // "Ciclos ativos" (D-15) = só status ATIVO.
    const totalCiclos  = allCiclos.length;
    const cicloAtual   = allCiclos.find((c: any) => c.situacao === 'ATIVO') ?? null;
    const ciclosAtivos = allCiclos.filter((c: any) => c.status === 'ATIVO').length;

    const stats = await db('base_instalada_ciclos as bic')
      .where({ 'bic.ativo_id': ativoId, 'bic.business_unit_id': buId })
      .whereNull('bic.deleted_at')
      .select(
        db.raw(`MAX(bic.created_at) as ultima_movimentacao`),
      ).first() as any;

    // Attachment counts per ciclo
    const cicloIds = allCiclos.map((c: any) => c.id);
    const attachmentCounts = await AttachmentsService.countByEntity('CICLO', cicloIds, buId);

    // 4. Related entities (unique)
    const clientes    = uniqueBy(allCiclos.filter((c: any) => c.cliente_id),  'cliente_id',   r => ({ id: r.cliente_id,   nome: r.cliente_nome }));
    const projetos    = uniqueBy(allCiclos.filter((c: any) => c.projeto_id),  'projeto_id',   r => ({ id: r.projeto_id,   codigo: r.codigo_projeto, nome: r.nome_projeto }));
    const contratos   = uniqueBy(allCiclos.filter((c: any) => c.contrato_id), 'contrato_id',  r => ({ id: r.contrato_id,  numero: r.numero_contrato }));
    const localidades = uniqueBy(allCiclos.filter((c: any) => c.localidade_id), 'localidade_id', r => ({ id: r.localidade_id, nome: r.localidade_nome, cidade: r.localidade_cidade, estado: r.localidade_estado }));

    // 5. Domain events (last 50)
    const eventos = await db('domain_events')
      .where({ ativo_id: ativoId, business_unit_id: buId })
      .orderBy('occurred_at', 'desc')
      .limit(50)
      .select('id', 'event_id', 'event_type', 'aggregate_type', 'aggregate_id', 'actor_user_id', 'actor_type', 'source', 'occurred_at', 'status');

    // 6. Audit (last 20 for ativo + last 20 for ciclo ids)
    const auditoria = await db('audit_logs')
      .where({ entity: 'ativos', record_id: ativoId })
      .orderBy('created_at', 'desc')
      .limit(20)
      .select('id', 'actor_user_id', 'action', 'entity', 'record_id', 'result', 'created_at', 'old_values', 'new_values');

    return {
      ativo,
      summary: {
        totalCiclos,
        ciclosAtivos,
        hasCicloAtual: !!cicloAtual,
        clienteAtual:    cicloAtual?.cliente_nome   ?? null,
        projetoAtual:    cicloAtual?.nome_projeto    ?? null,
        contratoAtual:   cicloAtual?.numero_contrato ?? null,
        localidadeAtual: cicloAtual?.localidade_nome ?? null,
        ultimaMovimentacao: stats?.ultima_movimentacao ?? null,
        statusOperacionalAtual: cicloAtual?.status ?? null,
      },
      cicloAtual: cicloAtual ? { ...cicloAtual, total_anexos: attachmentCounts[cicloAtual.id] ?? 0 } : null,
      historicoCiclos: allCiclos.map((c: any) => ({ ...c, total_anexos: attachmentCounts[c.id] ?? 0 })),
      relacionamentos: { clientes, projetos, contratos, localidades },
      eventos,
      auditoria,
    };
  }

  // ─── Dossiê do Contrato ──────────────────────────────────────────────────────

  public static async getContratoDossie(
    contratoId: number,
    buId: number,
    scope: OperationalScope
  ): Promise<any> {
    // 1. Validate contrato exists in BU + PROJECT_RESTRICTED
    const contrato = await db('contratos as ctr')
      .join('projetos as proj', 'proj.id', 'ctr.projeto_id')
      .where({ 'ctr.id': contratoId, 'ctr.business_unit_id': buId })
      .whereNull('ctr.deleted_at')
      .select(
        'ctr.id', 'ctr.numero_contrato', 'ctr.tipo', 'ctr.status',
        'ctr.descricao', 'ctr.data_inicio', 'ctr.data_fim',
        'ctr.projeto_id', 'proj.codigo_projeto', 'proj.nome_projeto',
        'ctr.business_unit_id', 'ctr.created_at',
      )
      .first();

    if (!contrato) throw Object.assign(new Error('Contrato não encontrado ou não pertence à BU ativa.'), { status: 404 });

    // PROJECT_RESTRICTED: check if the contrato's project is accessible
    if (!scope.isGlobalBuAccess && scope.allowedProjectIds.length > 0) {
      if (!scope.allowedProjectIds.includes(contrato.projeto_id)) {
        throw Object.assign(new Error('Acesso não autorizado a este contrato.'), { status: 403 });
      }
    } else if (!scope.isGlobalBuAccess && scope.allowedProjectIds.length === 0) {
      throw Object.assign(new Error('Acesso não autorizado a este contrato.'), { status: 403 });
    }

    // 2. Ciclos vinculados (paginated - first 50)
    let baseInstaladaQ = db('base_instalada_ciclos as bic')
      .leftJoin('ativos as a',        'a.id',     'bic.ativo_id')
      .leftJoin('clientes as cli',    'cli.id',   'bic.cliente_id')
      .leftJoin('projetos as proj',   'proj.id',  'bic.projeto_id')
      .leftJoin('localidades as loc', 'loc.id',   'bic.localidade_id')
      .leftJoin(db.raw('filiais as fil ON bic.filial_saida_id = fil.id AND fil.deleted_at IS NULL'))
      .where({ 'bic.contrato_id': contratoId, 'bic.business_unit_id': buId })
      .whereNull('bic.deleted_at');

    baseInstaladaQ = applyScopeFilter(baseInstaladaQ, scope);

    const baseInstalada = await baseInstaladaQ
      .select(
        'bic.id', 'bic.ciclo_codigo', 'bic.status', 'bic.situacao',
        'bic.data_inicio', 'bic.data_fim',
        'bic.ativo_id', 'a.descricao as ativo_descricao', 'a.numero_serie', 'a.patrimonio',
        'bic.cliente_id', 'cli.razao_social as cliente_nome',
        'bic.projeto_id', 'proj.codigo_projeto', 'proj.nome_projeto',
        'bic.localidade_id', 'loc.nome as localidade_nome',
        'bic.nf_saida', 'bic.nf_saida_serie', 'bic.filial_saida_id',
        'bic.data_nf_saida', 'bic.chave_acesso_nf_saida',
        'fil.codigo as filial_saida_codigo', 'fil.nome as filial_saida_nome',
      )
      .orderBy('bic.data_inicio', 'desc')
      .limit(50);

    // 3. Summary stats
    const cicloIdsContrato = baseInstalada.map((c: any) => c.id);
    const attachmentCountsContrato = await AttachmentsService.countByEntity('CICLO', cicloIdsContrato, buId);

    const statsQ = db('base_instalada_ciclos as bic')
      .where({ 'bic.contrato_id': contratoId, 'bic.business_unit_id': buId })
      .whereNull('bic.deleted_at');

    // D-15: "Ciclos ativos" conta só o STATUS ATIVO (não a situação do ciclo).
    const [statsRow] = await statsQ.select(
      db.raw(`COUNT(bic.id)                                                         AS total_ciclos`),
      db.raw(`SUM(CASE WHEN bic.status='ATIVO'                  THEN 1 ELSE 0 END) AS ciclos_ativos`),
      db.raw(`SUM(CASE WHEN bic.status='EM_IMPLANTACAO'         THEN 1 ELSE 0 END) AS em_implantacao`),
      db.raw(`SUM(CASE WHEN bic.status='EM_PROCESSO_DEVOLUCAO'  THEN 1 ELSE 0 END) AS em_devolucao`),
      db.raw(`SUM(CASE WHEN bic.status='DEVOLVIDO'              THEN 1 ELSE 0 END) AS devolvidos`),
      db.raw(`COUNT(DISTINCT bic.cliente_id)                                       AS clientes`),
      db.raw(`COUNT(DISTINCT bic.localidade_id)                                    AS localidades`),
    );

    const now = new Date();
    const dataFim = contrato.data_fim ? new Date(contrato.data_fim) : null;
    const diasParaVencimento = dataFim
      ? Math.ceil((dataFim.getTime() - now.getTime()) / 86400000)
      : null;

    // 4. Unique clientes with count
    const clienteRows = uniqueByWithCount(baseInstalada, 'cliente_id', r => ({
      id: r.cliente_id, nome: r.cliente_nome,
    }));

    // 5. Unique localidades with count
    const localidadeRows = uniqueByWithCount(baseInstalada, 'localidade_id', r => ({
      id: r.localidade_id, nome: r.localidade_nome,
    }));

    // 6. Domain events (last 50)
    const eventos = await db('domain_events')
      .where({ contrato_id: contratoId, business_unit_id: buId })
      .orderBy('occurred_at', 'desc')
      .limit(50)
      .select('id', 'event_id', 'event_type', 'aggregate_type', 'aggregate_id', 'actor_user_id', 'actor_type', 'source', 'occurred_at', 'status');

    // 7. Audit (last 20)
    const auditoria = await db('audit_logs')
      .where({ entity: 'contratos', record_id: contratoId })
      .orderBy('created_at', 'desc')
      .limit(20)
      .select('id', 'actor_user_id', 'action', 'entity', 'record_id', 'result', 'created_at', 'old_values', 'new_values');

    return {
      contrato,
      summary: {
        totalCiclos:        n(statsRow.total_ciclos),
        ciclosAtivos:       n(statsRow.ciclos_ativos),
        emImplantacao:      n(statsRow.em_implantacao),
        emDevolucao:        n(statsRow.em_devolucao),
        devolvidos:         n(statsRow.devolvidos),
        clientes:           n(statsRow.clientes),
        localidades:        n(statsRow.localidades),
        diasParaVencimento,
      },
      baseInstalada: baseInstalada.map((c: any) => ({ ...c, total_anexos: attachmentCountsContrato[c.id] ?? 0 })),
      clientes:    clienteRows,
      localidades: localidadeRows,
      aditivos:    [], // NOTE: aditivo governance is a future lote
      eventos,
      auditoria,
    };
  }
}

// ─── Utility helpers ──────────────────────────────────────────────────────────

function uniqueBy(arr: any[], key: string, mapper: (r: any) => any): any[] {
  const seen = new Set<number>();
  const result: any[] = [];
  for (const r of arr) {
    if (r[key] && !seen.has(r[key])) {
      seen.add(r[key]);
      result.push(mapper(r));
    }
  }
  return result;
}

function uniqueByWithCount(arr: any[], key: string, mapper: (r: any) => any): any[] {
  const countMap = new Map<number, number>();
  for (const r of arr) { if (r[key]) countMap.set(r[key], (countMap.get(r[key]) ?? 0) + 1); }
  const seen = new Set<number>();
  const result: any[] = [];
  for (const r of arr) {
    if (r[key] && !seen.has(r[key])) {
      seen.add(r[key]);
      result.push({ ...mapper(r), ciclosCount: countMap.get(r[key]) ?? 0 });
    }
  }
  return result;
}
