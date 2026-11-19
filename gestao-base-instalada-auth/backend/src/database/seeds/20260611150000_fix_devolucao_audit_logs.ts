/**
 * 20260611150000_fix_devolucao_audit_logs.ts
 *
 * Patch: ciclos DEVOLVIDO+ENCERRADO dos seeds demo não tinham o passo
 * EM_PROCESSO_DEVOLUCAO no audit_log — o timeline ia direto ATIVO → Encerrado.
 *
 * Para cada ciclo DEVOLVIDO/ENCERRADO que ainda não tem a transição
 * ATIVO→EM_PROCESSO_DEVOLUCAO, insere o evento com data 14 dias antes
 * do encerramento.
 *
 * SEGURO: idempotente — verifica existência antes de inserir.
 */
import type { Knex } from 'knex';

function toDateStr(v: any): string {
  if (!v) return '2023-01-01';
  if (v instanceof Date) return v.toISOString().slice(0, 10);
  const s = String(v).slice(0, 10);
  return /^\d{4}-\d{2}-\d{2}/.test(s) ? s : '2023-01-01';
}

function addDays(dateVal: any, days: number, timeStr = '10:00:00'): string {
  const iso = toDateStr(dateVal);
  const d = new Date(iso + 'T12:00:00Z');
  if (isNaN(d.getTime())) return '2023-01-01 ' + timeStr;
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10) + ' ' + timeStr;
}

function jv(obj: Record<string, any>): string {
  return JSON.stringify(obj);
}

export async function seed(knex: Knex): Promise<void> {
  console.log('[fix_devolucao_audit_logs] Iniciando patch de EM_PROCESSO_DEVOLUCAO...');

  const bu = await knex('business_units').where({ code: 'TH_MATRIZ' }).whereNull('deleted_at').first();
  if (!bu) { console.warn('[fix_devolucao_audit_logs] BU não encontrada.'); return; }

  const adminUser = await knex('users').where({ login: 'admin' }).first();
  const adminId: number | null = adminUser?.id ?? null;

  // Todos os ciclos DEVOLVIDO+ENCERRADO dos seeds demo
  const ciclos = await knex('base_instalada_ciclos')
    .where({ business_unit_id: bu.id, status: 'DEVOLVIDO', situacao: 'ENCERRADO' })
    .whereNull('deleted_at')
    .whereRaw(
      "ciclo_codigo LIKE 'BI-DEMO-%' OR ciclo_codigo LIKE 'BI-HIST-%' OR ciclo_codigo LIKE 'BI-SAMPLE-%' OR ciclo_codigo LIKE 'TT-DEMO-%'"
    )
    .select('id', 'ciclo_codigo', 'data_inicio', 'data_fim');

  console.log(`[fix_devolucao_audit_logs] ${ciclos.length} ciclos DEVOLVIDO/ENCERRADO encontrados`);

  let patched = 0;
  let skipped = 0;

  for (const ciclo of ciclos) {
    // Verifica se já tem a transição para EM_PROCESSO_DEVOLUCAO
    const alreadyHas = await knex('audit_logs')
      .where({ entity: 'base_instalada_ciclos', record_id: ciclo.id, action: 'transicao_status_ciclo' })
      .whereRaw("new_values LIKE '%EM_PROCESSO_DEVOLUCAO%'")
      .first();

    if (alreadyHas) {
      skipped++;
      continue;
    }

    // Localiza o encerramento_ciclo para usar sua data como referência
    const encerramentoLog = await knex('audit_logs')
      .where({ entity: 'base_instalada_ciclos', record_id: ciclo.id, action: 'encerramento_ciclo' })
      .orderBy('created_at', 'asc')
      .first();

    // Data de referência: 14 dias antes do encerramento, ou data_fim-14, ou data_inicio+75
    let refDate: string;
    if (encerramentoLog?.created_at) {
      refDate = addDays(encerramentoLog.created_at, -14, '10:00:00');
    } else if (ciclo.data_fim) {
      refDate = addDays(ciclo.data_fim, -14, '10:00:00');
    } else {
      refDate = addDays(ciclo.data_inicio, 75, '10:00:00');
    }

    await knex('audit_logs').insert({
      actor_user_id: adminId,
      action: 'transicao_status_ciclo',
      entity: 'base_instalada_ciclos',
      record_id: ciclo.id,
      result: 'SUCCESS',
      old_values: jv({ status: 'ATIVO' }),
      new_values: jv({ status: 'EM_PROCESSO_DEVOLUCAO' }),
      created_at: refDate,
    });

    // Corrige o old_values do encerramento_ciclo para refletir que veio de EM_PROCESSO_DEVOLUCAO
    if (encerramentoLog) {
      await knex('audit_logs')
        .where({ id: encerramentoLog.id })
        .update({ old_values: jv({ status: 'EM_PROCESSO_DEVOLUCAO' }) });
    }

    patched++;
    console.log(`[fix_devolucao_audit_logs]  + patch: ${ciclo.ciclo_codigo}`);
  }

  console.log(`[fix_devolucao_audit_logs] ✓ ${patched} ciclos corrigidos, ${skipped} já estavam corretos`);
  console.log('[fix_devolucao_audit_logs] Done ✓');
}
