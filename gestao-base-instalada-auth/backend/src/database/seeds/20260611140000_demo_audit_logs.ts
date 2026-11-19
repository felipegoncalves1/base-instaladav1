/**
 * 20260611140000_demo_audit_logs.ts — AUDIT LOGS PARA TIMELINE DOS CICLOS
 *
 * Gera entradas na tabela `audit_logs` para todos os ciclos criados pelos
 * seeds demo, fazendo o timeline histórico aparecer na tela.
 *
 * Para cada ciclo insere a jornada completa de status:
 *   PENDENTE → EM_IMPLANTACAO → ATIVO → (encerramento/cancelamento)
 *
 * Também insere eventos de edição (monitoramento, financeiro, vínculo)
 * em ciclos selecionados para enriquecer o histórico.
 *
 * SEGURO: só insere se o ciclo ainda não tem audit_logs (idempotente).
 */
import type { Knex } from 'knex';

// ─── Helpers ──────────────────────────────────────────────────────────────────

/** Converte qualquer valor de data do MySQL para string YYYY-MM-DD */
function toDateStr(v: any): string {
  if (!v) return '2023-01-01';
  if (v instanceof Date) return v.toISOString().slice(0, 10);
  const s = String(v).slice(0, 10);
  return /^\d{4}-\d{2}-\d{2}/.test(s) ? s : '2023-01-01';
}

/** Adiciona `days` dias a uma data (string ou Date) e retorna 'YYYY-MM-DD HH:mm:ss' */
function addDays(dateVal: any, days: number, timeStr = '08:00:00'): string {
  const iso = toDateStr(dateVal);
  const d = new Date(iso + 'T12:00:00Z');
  if (isNaN(d.getTime())) return '2023-01-01 ' + timeStr;
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10) + ' ' + timeStr;
}

/** Retorna datetime próximo à data_fim, ou data_inicio+fallbackDays se data_fim nula */
function nearEnd(dataFim: any, dataInicio: any, fallbackDays: number): string {
  if (dataFim) return toDateStr(dataFim) + ' 15:00:00';
  return addDays(dataInicio, fallbackDays, '15:00:00');
}

type AuditRow = {
  actor_user_id: number | null;
  action: string;
  entity: string;
  record_id: number;
  result: string;
  old_values: string | null;
  new_values: string | null;
  created_at: string;
};

function jv(obj: Record<string, any> | null): string | null {
  return obj ? JSON.stringify(obj) : null;
}

/**
 * Gera a sequência de audit_logs para um ciclo baseado no seu status atual.
 */
function buildJourney(
  cicloId: number,
  status: string,
  situacao: string,
  dataInicio: string,
  dataFim: string | null,
  adminId: number | null,
  extras: {
    monitoramento?: boolean;
    nfSaida?: string;
    valorAmortizacao?: number | null;
    motivoEncerramento?: string;
    nfDevolucao?: string | null;
    observacao?: string | null;
  } = {}
): AuditRow[] {
  const rows: AuditRow[] = [];
  const di = dataInicio;

  // ── Criação ────────────────────────────────────────────────────────────────
  rows.push({
    actor_user_id: null,
    action: 'criacao_ciclo',
    entity: 'base_instalada_ciclos',
    record_id: cicloId,
    result: 'SUCCESS',
    old_values: null,
    new_values: jv({ status: 'PENDENTE', situacao: 'ATIVO' }),
    created_at: di + ' 08:30:00',
  });

  // ── Jornadas de status ─────────────────────────────────────────────────────

  // CANCELADO encerrado antecipadamente
  if (situacao === 'ENCERRADO' && status === 'CANCELADO') {
    rows.push({
      actor_user_id: adminId,
      action: 'cancelamento_ciclo',
      entity: 'base_instalada_ciclos',
      record_id: cicloId,
      result: 'SUCCESS',
      old_values: jv({ status: 'PENDENTE' }),
      new_values: jv({ status: 'CANCELADO', motivo: extras.motivoEncerramento ?? 'Cancelado a pedido do cliente' }),
      created_at: nearEnd(dataFim, di, 30),
    });
    return rows;
  }

  // Todos os outros passam por PENDENTE → EM_IMPLANTACAO
  rows.push({
    actor_user_id: adminId,
    action: 'transicao_status_ciclo',
    entity: 'base_instalada_ciclos',
    record_id: cicloId,
    result: 'SUCCESS',
    old_values: jv({ status: 'PENDENTE' }),
    new_values: jv({ status: 'EM_IMPLANTACAO' }),
    created_at: addDays(di, 7, '09:15:00'),
  });

  if (status === 'EM_IMPLANTACAO' && situacao === 'ATIVO') return rows;

  // Inserção de NF de saída como evento de edição (se houver)
  if (extras.nfSaida) {
    rows.push({
      actor_user_id: adminId,
      action: 'edicao_ciclo',
      entity: 'base_instalada_ciclos',
      record_id: cicloId,
      result: 'SUCCESS',
      old_values: jv({ nf_saida: null }),
      new_values: jv({ nf_saida: extras.nfSaida }),
      created_at: addDays(di, 10, '10:00:00'),
    });
  }

  // EM_IMPLANTACAO → ATIVO
  rows.push({
    actor_user_id: adminId,
    action: 'transicao_status_ciclo',
    entity: 'base_instalada_ciclos',
    record_id: cicloId,
    result: 'SUCCESS',
    old_values: jv({ status: 'EM_IMPLANTACAO' }),
    new_values: jv({ status: 'ATIVO' }),
    created_at: addDays(di, 21, '14:00:00'),
  });

  // Monitoramento ativado
  if (extras.monitoramento) {
    rows.push({
      actor_user_id: adminId,
      action: 'edicao_ciclo',
      entity: 'base_instalada_ciclos',
      record_id: cicloId,
      result: 'SUCCESS',
      old_values: jv({ monitoramento: false }),
      new_values: jv({ monitoramento: true }),
      created_at: addDays(di, 45, '11:30:00'),
    });
  }

  // Atualização financeira (parcela / saldo)
  if (extras.valorAmortizacao != null) {
    rows.push({
      actor_user_id: null,
      action: 'edicao_ciclo',
      entity: 'base_instalada_ciclos',
      record_id: cicloId,
      result: 'SUCCESS',
      old_values: jv({ parcela_atual: 0 }),
      new_values: jv({ parcela_atual: 1, saldo_residual: extras.valorAmortizacao }),
      created_at: addDays(di, 35, '08:00:00'),
    });
  }

  if (status === 'ATIVO' && situacao === 'ATIVO') return rows;

  // ATIVO → EM_PROCESSO_DEVOLUCAO
  if (status === 'EM_PROCESSO_DEVOLUCAO' && situacao === 'ATIVO') {
    rows.push({
      actor_user_id: adminId,
      action: 'transicao_status_ciclo',
      entity: 'base_instalada_ciclos',
      record_id: cicloId,
      result: 'SUCCESS',
      old_values: jv({ status: 'ATIVO' }),
      new_values: jv({ status: 'EM_PROCESSO_DEVOLUCAO' }),
      created_at: addDays(dataFim ?? di, dataFim ? -14 : 60, '10:00:00'),
    });
    if (extras.nfDevolucao) {
      rows.push({
        actor_user_id: adminId,
        action: 'edicao_ciclo',
        entity: 'base_instalada_ciclos',
        record_id: cicloId,
        result: 'SUCCESS',
        old_values: jv({ nf_devolucao: null }),
        new_values: jv({ nf_devolucao: extras.nfDevolucao }),
        created_at: addDays(dataFim ?? di, dataFim ? -10 : 65, '09:00:00'),
      });
    }
    return rows;
  }

  // ATIVO → encerramento (DEVOLVIDO, INATIVO, ENCERRADO)
  if (situacao === 'ENCERRADO') {
    // DEVOLVIDO sempre passa por EM_PROCESSO_DEVOLUCAO antes do encerramento
    if (status === 'DEVOLVIDO') {
      rows.push({
        actor_user_id: adminId,
        action: 'transicao_status_ciclo',
        entity: 'base_instalada_ciclos',
        record_id: cicloId,
        result: 'SUCCESS',
        old_values: jv({ status: 'ATIVO' }),
        new_values: jv({ status: 'EM_PROCESSO_DEVOLUCAO' }),
        created_at: addDays(dataFim ?? di, dataFim ? -14 : 75, '10:00:00'),
      });
    }

    if (extras.nfDevolucao) {
      rows.push({
        actor_user_id: adminId,
        action: 'edicao_ciclo',
        entity: 'base_instalada_ciclos',
        record_id: cicloId,
        result: 'SUCCESS',
        old_values: jv({ nf_devolucao: null }),
        new_values: jv({ nf_devolucao: extras.nfDevolucao }),
        created_at: addDays(dataFim ?? di, dataFim ? -7 : 80, '09:00:00'),
      });
    }

    rows.push({
      actor_user_id: adminId,
      action: 'encerramento_ciclo',
      entity: 'base_instalada_ciclos',
      record_id: cicloId,
      result: 'SUCCESS',
      old_values: jv({ status: status === 'DEVOLVIDO' ? 'EM_PROCESSO_DEVOLUCAO' : 'ATIVO' }),
      new_values: jv({
        status,
        motivo_encerramento: extras.motivoEncerramento ?? (status === 'INATIVO' ? 'Inativado administrativamente' : 'Fim do contrato'),
        observacao: extras.observacao ?? null,
        nf_devolucao: extras.nfDevolucao ?? null,
      }),
      created_at: nearEnd(dataFim, di, 90),
    });
  }

  return rows;
}

// ─── Seed ─────────────────────────────────────────────────────────────────────

export async function seed(knex: Knex): Promise<void> {
  console.log('[demo_audit_logs] Iniciando seed de audit logs para timeline...');

  // ── BU ────────────────────────────────────────────────────────────────────
  const bu = await knex('business_units').where({ code: 'TH_MATRIZ' }).whereNull('deleted_at').first();
  if (!bu) { console.warn('[demo_audit_logs] BU não encontrada.'); return; }
  const buId: number = bu.id;

  // ── Admin user ID ─────────────────────────────────────────────────────────
  const adminUser = await knex('users').where({ login: 'admin' }).first();
  const adminId: number | null = adminUser?.id ?? null;

  // ── Carregar todos os ciclos demo ──────────────────────────────────────────
  const ciclos = await knex('base_instalada_ciclos')
    .where({ business_unit_id: buId })
    .whereNull('deleted_at')
    .whereRaw("ciclo_codigo LIKE 'BI-DEMO-%' OR ciclo_codigo LIKE 'BI-HIST-%' OR ciclo_codigo LIKE 'TT-DEMO-%' OR ciclo_codigo LIKE 'BI-SAMPLE-%'")
    .select('id', 'ciclo_codigo', 'status', 'situacao', 'data_inicio', 'data_fim',
            'monitoramento', 'nf_saida', 'nf_devolucao', 'valor_amortizacao', 'observacao');

  console.log(`[demo_audit_logs] ${ciclos.length} ciclos encontrados para processar`);

  let inserted = 0;
  let skipped = 0;

  for (const ciclo of ciclos) {
    // Verifica se já tem audit logs (idempotência)
    const existingCount = await knex('audit_logs')
      .where({ entity: 'base_instalada_ciclos', record_id: ciclo.id })
      .count('id as cnt')
      .first();
    if (Number((existingCount as any)?.cnt ?? 0) > 0) {
      skipped++;
      continue;
    }

    const di: string = toDateStr(ciclo.data_inicio);
    const df: string | null = ciclo.data_fim ? toDateStr(ciclo.data_fim) : null;

    const rows = buildJourney(
      ciclo.id,
      ciclo.status,
      ciclo.situacao,
      di,
      df,
      adminId,
      {
        monitoramento:      Boolean(ciclo.monitoramento),
        nfSaida:            ciclo.nf_saida ?? undefined,
        valorAmortizacao:   ciclo.valor_amortizacao ?? null,
        nfDevolucao:        ciclo.nf_devolucao ?? null,
        observacao:         ciclo.observacao ?? null,
        motivoEncerramento: ciclo.situacao === 'ENCERRADO'
          ? (ciclo.status === 'CANCELADO'
              ? 'Cancelado antecipadamente — rescisão a pedido do cliente'
              : ciclo.status === 'INATIVO'
                ? 'Inativado administrativamente — ponto de presença descontinuado'
                : 'Encerrado por fim do período contratual')
          : undefined,
      }
    );

    if (rows.length > 0) {
      await knex('audit_logs').insert(rows);
      inserted += rows.length;
    }
  }

  console.log(`[demo_audit_logs] ${inserted} audit logs inseridos (${skipped} ciclos já tinham logs)`);

  // ── Logs extras para ciclos com troca técnica ─────────────────────────────
  // Adiciona evento de "troca técnica iniciada" nos ciclos TT-DEMO
  const ttCiclos = await knex('base_instalada_ciclos')
    .where({ business_unit_id: buId })
    .whereNull('deleted_at')
    .whereRaw("ciclo_codigo LIKE 'TT-DEMO-%'")
    .select('id', 'ciclo_codigo', 'ciclo_substituto_id', 'data_inicio');

  for (const tt of ttCiclos) {
    if (!tt.ciclo_substituto_id) continue;
    const di = toDateStr(tt.data_inicio);

    // Verifica se já tem evento de troca técnica
    const hasTrocaLog = await knex('audit_logs')
      .where({ entity: 'base_instalada_ciclos', record_id: tt.id, action: 'edicao_ciclo' })
      .whereRaw("new_values LIKE '%troca_tecnica%'")
      .first();
    if (hasTrocaLog) continue;

    await knex('audit_logs').insert({
      actor_user_id: adminId,
      action: 'edicao_ciclo',
      entity: 'base_instalada_ciclos',
      record_id: tt.id,
      result: 'SUCCESS',
      old_values: jv({ troca_tecnica: false, ciclo_substituto_id: null }),
      new_values: jv({ troca_tecnica: true, ciclo_substituto_id: tt.ciclo_substituto_id }),
      created_at: addDays(di, 1, '09:00:00'),
    });
    console.log(`[demo_audit_logs]  + troca_tecnica log: ${tt.ciclo_codigo}`);
  }

  // ── Logs extras variados para enriquecer histórico ────────────────────────
  // Ciclos ATIVO de longa duração recebem eventos adicionais de atualização financeira e vínculo
  const ciclosAtivosLongos = await knex('base_instalada_ciclos as bic')
    .where({ 'bic.business_unit_id': buId, 'bic.situacao': 'ATIVO', 'bic.status': 'ATIVO' })
    .whereNull('bic.deleted_at')
    .whereRaw("bic.ciclo_codigo LIKE 'BI-DEMO-%' OR bic.ciclo_codigo LIKE 'BI-SAMPLE-%'")
    .whereNotNull('bic.valor_amortizacao')
    .whereNotNull('bic.parcela_total')
    .select('bic.id', 'bic.ciclo_codigo', 'bic.data_inicio', 'bic.parcela_atual', 'bic.parcela_total', 'bic.saldo_residual');

  for (const c of ciclosAtivosLongos) {
    const hasParcela = await knex('audit_logs')
      .where({ entity: 'base_instalada_ciclos', record_id: c.id })
      .whereRaw("new_values LIKE '%parcela_atual%'")
      .first();
    if (hasParcela) continue;

    const di = toDateStr(c.data_inicio);
    // Insere 2-3 atualizações mensais de parcela para simular controle de amortização
    const maxParcelas = Math.min(Number(c.parcela_atual ?? 0), 3);
    for (let p = 1; p <= maxParcelas; p++) {
      await knex('audit_logs').insert({
        actor_user_id: null, // Sistema — atualização automática mensal
        action: 'edicao_ciclo',
        entity: 'base_instalada_ciclos',
        record_id: c.id,
        result: 'SUCCESS',
        old_values: jv({ parcela_atual: p - 1 }),
        new_values: jv({ parcela_atual: p }),
        created_at: addDays(di, 30 * p, '07:00:00'),
      });
    }
    inserted += maxParcelas;
  }

  console.log(`[demo_audit_logs] ✓ Total de ${inserted} entradas criadas`);
  console.log('[demo_audit_logs] Done ✓');
}
