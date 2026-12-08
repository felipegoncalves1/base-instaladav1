import db from '../config/db';
import { BaseInstaladaService, type EncerrarCicloPayload } from './BaseInstaladaService';
import type { OperationalScope } from './OperationalScopeService';

// ─── Encerramento de ciclos em lote, com resumo do impacto ───────────────────
// Prévia (dryRun): classifica cada ciclo pelo que vai acontecer, sem gravar.
// Execução: encerra um por um pelo MESMO fluxo do encerramento individual
// (regras, auditoria e eventos), e devolve o resultado de cada ciclo.

export const LOTE_MAX = 200;
export const ENCERRAVEIS = ['ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'EM_IMPLANTACAO', 'PENDENTE'] as const;
/** Mesma lista do encerramento individual (BaseInstaladaService). */
export const STATUS_FINAIS = ['DEVOLVIDO', 'INATIVO', 'CANCELADO'] as const;

export type ResultadoLote = 'sera_encerrado' | 'ja_encerrado' | 'status_nao_permite' | 'sem_acesso' | 'nao_encontrado';

export interface ItemLote {
  id: number;
  ciclo_codigo: string | null;
  ativo_descricao: string | null;
  resultado: ResultadoLote;
  motivo: string | null;
}

export interface PreviaLote {
  total: number;
  contagem: Record<ResultadoLote, number>;
  itens: ItemLote[];
}

export interface ResultadoExecucao {
  encerrados: number;
  falhas: { id: number; ciclo_codigo: string | null; motivo: string }[];
  ignorados: number;
}

export class LoteError extends Error {
  constructor(message: string, public readonly status = 400, public readonly field?: string) {
    super(message);
  }
}

/**
 * Motivo mostrado ao usuário quando um ciclo do lote não encerra. Regra de negócio
 * (status 4xx, ex.: "Transição inválida") é repassada; erro técnico (banco, rede)
 * vira o texto padrão em vez da mensagem do driver.
 */
export function motivoDaFalha(err: any): string {
  const status = Number(err?.status ?? err?.statusCode);
  const negocio = Number.isInteger(status) && status >= 400 && status < 500;
  return negocio && typeof err?.message === 'string' && err.message.trim() ? err.message : 'Falha ao encerrar.';
}

export function parseIds(raw: unknown): number[] {
  if (!Array.isArray(raw)) throw new LoteError('Selecione ao menos um ciclo.', 400, 'ids');
  const ids = [...new Set(raw.map(Number).filter(n => Number.isInteger(n) && n > 0))];
  if (ids.length === 0) throw new LoteError('Selecione ao menos um ciclo.', 400, 'ids');
  if (ids.length > LOTE_MAX) throw new LoteError(`Selecione no máximo ${LOTE_MAX} ciclos por vez.`, 400, 'ids');
  return ids;
}

/** Valida os dados comuns do encerramento (iguais para todos os ciclos do lote). */
export function validarDadosEncerramento(payload: Partial<EncerrarCicloPayload>): EncerrarCicloPayload {
  const statusFinal = String(payload.statusFinal ?? '');
  if (!(STATUS_FINAIS as readonly string[]).includes(statusFinal)) {
    throw new LoteError(`Informe o status final: ${STATUS_FINAIS.join(', ')}.`, 400, 'statusFinal');
  }
  const motivo = String(payload.motivoEncerramento ?? '').trim();
  if (!motivo) throw new LoteError('Motivo de encerramento é obrigatório.', 400, 'motivoEncerramento');
  // Mesmo limite do encerramento individual: sem isto, cada ciclo do lote falhava um por um.
  if (motivo.length > 500) throw new LoteError('Motivo de encerramento deve ter no máximo 500 caracteres.', 400, 'motivoEncerramento');
  if (statusFinal === 'DEVOLVIDO' && !payload.nf_devolucao && !payload.observacao) {
    throw new LoteError('Para devolução, informe o NF de devolução ou uma justificativa na observação.', 400, 'observacao');
  }
  return {
    statusFinal,
    motivoEncerramento: motivo,
    observacao: payload.observacao ? String(payload.observacao) : undefined,
    nf_devolucao: payload.nf_devolucao ? String(payload.nf_devolucao) : undefined,
  };
}

const MOTIVOS: Record<ResultadoLote, string | null> = {
  sera_encerrado: null,
  ja_encerrado: 'Já está encerrado.',
  status_nao_permite: 'O status atual não permite encerrar.',
  sem_acesso: 'Sem acesso ao projeto deste ciclo.',
  nao_encontrado: 'Não encontrado nesta BU.',
};

export function classificar(row: any | undefined, scope: OperationalScope): ResultadoLote {
  if (!row) return 'nao_encontrado';
  if (row.situacao === 'ENCERRADO') return 'ja_encerrado';
  if (scope.accessMode === 'PROJECT_RESTRICTED' && row.projeto_id !== null && !scope.allowedProjectIds.includes(Number(row.projeto_id))) {
    return 'sem_acesso';
  }
  if (!(ENCERRAVEIS as readonly string[]).includes(row.status)) return 'status_nao_permite';
  return 'sera_encerrado';
}

export class CicloLoteService {
  static async previa(ids: number[], businessUnitId: number, scope: OperationalScope): Promise<PreviaLote> {
    const rows = await db('base_instalada_ciclos as c')
      .leftJoin('ativos as a', 'a.id', 'c.ativo_id')
      .whereIn('c.id', ids)
      .andWhere('c.business_unit_id', businessUnitId)
      .whereNull('c.deleted_at')
      .select('c.id', 'c.ciclo_codigo', 'c.status', 'c.situacao', 'c.projeto_id', 'a.descricao as ativo_descricao');
    const byId = new Map(rows.map((r: any) => [Number(r.id), r]));
    const contagem = { sera_encerrado: 0, ja_encerrado: 0, status_nao_permite: 0, sem_acesso: 0, nao_encontrado: 0 } as Record<ResultadoLote, number>;
    const itens = ids.map(id => {
      const row = byId.get(id);
      const resultado = classificar(row, scope);
      contagem[resultado]++;
      return {
        id,
        ciclo_codigo: row?.ciclo_codigo ?? null,
        ativo_descricao: row?.ativo_descricao ?? null,
        resultado,
        motivo: resultado === 'status_nao_permite' && row ? `Status atual: ${row.status}.` : MOTIVOS[resultado],
      };
    });
    return { total: ids.length, contagem, itens };
  }

  static async executar(
    ids: number[], businessUnitId: number, payload: EncerrarCicloPayload, scope: OperationalScope,
    actorId: number, ip?: string, ua?: string,
  ): Promise<ResultadoExecucao> {
    const previa = await this.previa(ids, businessUnitId, scope);
    const result: ResultadoExecucao = { encerrados: 0, falhas: [], ignorados: 0 };
    for (const item of previa.itens) {
      if (item.resultado !== 'sera_encerrado') { result.ignorados++; continue; }
      try {
        await BaseInstaladaService.encerrarCiclo(item.id, businessUnitId, payload, scope, actorId, ip, ua);
        result.encerrados++;
      } catch (err: any) {
        result.falhas.push({ id: item.id, ciclo_codigo: item.ciclo_codigo, motivo: motivoDaFalha(err) });
      }
    }
    return result;
  }
}
