import { randomUUID } from 'crypto';
import db from '../config/db';
import { getRequestContext } from '../utils/requestContext';
import { normalizeCnpj } from '../utils/cnpj';
import { cicloCodigoYear, todaySaoPaulo } from '../utils/saoPauloTime';
import { sanitizePayload } from '../utils/sensitiveData';
import { AuditService } from './AuditService';
import { DomainEventService } from './DomainEventService';
import { EntitySnapshotService } from './EntitySnapshotService';
import type { OperationalScope } from './OperationalScopeService';

// ─── Payload types ─────────────────────────────────────────────────────────────

export interface ClienteInput {
  cnpj?: string;
  codigoTerceiros?: string;
  razaoSocial?: string;
  nomeFantasia?: string;
  endereco?: string;
  cidade?: string;
  estado?: string;
  cep?: string;
}

export interface ProjetoInput {
  codigoProjeto: string;
  nomeProjeto: string;
  descricao?: string;
  segmento?: string;
  dataInicio?: string;
  dataFim?: string;
}

export interface ContratoInput {
  numeroContrato: string;
  descricao?: string;
  tipo?: 'CONTRATO' | 'ADITIVO';
  dataInicio?: string;
  dataFim?: string;
  status?: 'ATIVO' | 'INATIVO' | 'ENCERRADO' | 'CANCELADO';
}

export interface LocalidadeInput {
  codigoLocalidade?: string;
  nome: string;
  tipo?: string;
  cidade?: string;
  estado?: string;
  endereco?: string;
  cep?: string;
  responsavel?: string;
  codigoTerceiros?: string;
}

export interface FabricanteInput {
  nome: string;
  codigoTerceiros?: string;
}

export interface TecnologiaInput {
  nome: string;
  codigoTerceiros?: string;
}

export interface TipoAtivoInput {
  nome: string;
  codigoTerceiros?: string;
}

export interface ModeloInput {
  nome: string;
  partNumber?: string;
  codigoTerceiros?: string;
}

export interface EscopoItemInput {
  externalItemId?: string;
  localidade: LocalidadeInput;
  fabricante: FabricanteInput;
  tipoAtivo: TipoAtivoInput;
  tecnologia?: TecnologiaInput;
  modelo: ModeloInput;
  quantidade: number;
  observacao?: string;
}

export interface EscopoContratadoPayload {
  sourceSystem: string;
  externalId?: string;
  description?: string;
  cliente: ClienteInput;
  projeto: ProjetoInput;
  contrato?: ContratoInput;
  itens: EscopoItemInput[];
}

export interface ProcessHeaders {
  correlationId?: string;
  idempotencyKey?: string;
}

// ─── Result types ──────────────────────────────────────────────────────────────

type ItemAction = 'CREATED' | 'UPDATED' | 'IGNORED' | 'REJECTED';
type ItemStatus = 'VALIDADO' | 'ERRO';
export type ImportStatus =
  | 'RECEBIDO'
  | 'PROCESSANDO'
  | 'PROCESSADO'
  | 'PROCESSADO_COM_ERROS'
  | 'ERRO'
  | 'IGNORADO_POR_IDEMPOTENCIA';

export interface ItemResult {
  externalItemId: string | null;
  status: ItemStatus;
  action: ItemAction;
  clienteId?: number | null;
  projetoId?: number | null;
  contratoId?: number | null;
  localidadeId?: number | null;
  modeloAtivoId?: number | null;
  quantidadeContratada?: number;
  quantidadeImplantada?: number;
  quantidadePendente?: number;
  ativosCreated?: number;
  ciclosCreated?: number;
  clienteAction?: 'CREATED' | 'UPDATED' | 'EXISTING';
  projetoAction?: 'CREATED' | 'UPDATED' | 'EXISTING';
  contratoAction?: 'CREATED' | 'EXISTING' | null;
  localidadeAction?: 'CREATED' | 'UPDATED' | 'EXISTING';
  modeloAction?: 'CREATED' | 'UPDATED' | 'EXISTING';
  errors?: string[];
}

export interface ProcessResult {
  importId: number;
  flowType: string;
  sourceSystem: string;
  externalId: string | null;
  status: ImportStatus;
  totalItems: number;
  processedItems: number;
  failedItems: number;
  items: ItemResult[];
}

// ─── Internal helpers ──────────────────────────────────────────────────────────
// normalizeCnpj vem de utils/cnpj (aceita o CNPJ alfanumérico, em maiúsculas).

// `localidades.tipo_localidade` is NOT NULL with no default — every caller of
// upsertLocalidade must resolve to one of these, never null/undefined.
const TIPOS_LOCALIDADE_VALIDOS = ['MATRIZ', 'FILIAL', 'CD', 'LOJA', 'ESCRITORIO', 'UNIDADE', 'OUTRO'];

function buildAppError(msg: string, status = 400): Error {
  return Object.assign(new Error(msg), { status });
}

export const ITEM_UNEXPECTED_ERROR = 'Erro inesperado no processamento do item.';
export const REPARO_ITEM_UNEXPECTED_ERROR = 'Erro inesperado no reparo do item.';
const IMPORT_NOT_FOUND = 'Importação não encontrada.';
export const IMPORT_ACCESS_DENIED = 'Acesso não autorizado a esta importação.';

/**
 * Status HTTP da resposta do recebimento para o status final da importação. O mesmo
 * valor vai para a resposta (controller) e para `integration_logs.http_status` —
 * antes o log gravava 200 mesmo quando a resposta era 201, 207 ou 422.
 */
export function httpStatusForImportStatus(status: ImportStatus): number {
  return status === 'IGNORADO_POR_IDEMPOTENCIA' ? 200
    : status === 'ERRO' ? 422
    : status === 'PROCESSADO_COM_ERROS' ? 207
    : 201;
}

/**
 * Mensagem do item que falhou: erro de regra (status 4xx) mantém o texto; erro
 * inesperado (banco, driver, falha de programação) vira a mensagem padrão e o
 * detalhe técnico fica só no log do servidor. Antes o texto do driver ia para a
 * resposta e para o `result_json`.
 */
export function itemFailureMessage(err: unknown, fallback = ITEM_UNEXPECTED_ERROR): string {
  const status = Number((err as { status?: unknown } | null)?.status);
  if (err instanceof Error && Number.isInteger(status) && status >= 400 && status < 500 && err.message.trim()) {
    return err.message;
  }
  console.error('[IntegracaoEscopoService] erro inesperado:', err);
  return fallback;
}

export const INTEGRACAO_PAGINATION = { defaultPageSize: 20, maxPageSize: 100 } as const;

/**
 * Página e tamanho das consultas da integração. Valor ausente, não numérico (NaN),
 * zero ou negativo → padrão (página 1, 20 por página); tamanho com teto de 100.
 * Antes `page=x` ecoava null, `pageSize=x` listava tudo e `pageSize=-1` dava 500.
 */
export function resolveIntegracaoPagination(page?: number, pageSize?: number): { page: number; pageSize: number; offset: number } {
  const validPositive = (value: unknown): number | null => {
    if (typeof value !== 'number' || !Number.isFinite(value)) return null;
    const floored = Math.floor(value);
    return floored >= 1 && Number.isSafeInteger(floored) ? floored : null;
  };
  const resolvedPage = validPositive(page) ?? 1;
  const resolvedPageSize = Math.min(validPositive(pageSize) ?? INTEGRACAO_PAGINATION.defaultPageSize, INTEGRACAO_PAGINATION.maxPageSize);
  return { page: resolvedPage, pageSize: resolvedPageSize, offset: (resolvedPage - 1) * resolvedPageSize };
}

/** Valor que o `sanitizePayload` grava para um identificador do resultado. */
function maskedIdentifier(value: string): string {
  return (sanitizePayload({ externalItemId: value }) as { externalItemId: string }).externalItemId;
}

/**
 * Resultado guardado em `integration_imports.result_json`: mascarado como antes,
 * exceto os identificadores (sourceSystem, externalId e externalItemId dos itens),
 * que já ficam sem máscara nas colunas `source_system`, `external_id` e
 * `external_item_id`. Antes um id numérico de 10 a 14 dígitos era gravado como
 * telefone/CPF/CNPJ mascarado e o reenvio idempotente respondia o id estragado.
 */
export function buildStoredResult(result: ProcessResult): ProcessResult {
  const masked = sanitizePayload(result);
  return {
    ...masked,
    sourceSystem: result.sourceSystem,
    externalId: result.externalId,
    items: masked.items.map((item, index) => ({ ...item, externalItemId: result.items[index]?.externalItemId ?? null })),
  };
}

/**
 * Resposta do reenvio idempotente a partir do `result_json` guardado: devolve os
 * identificadores como vieram na primeira resposta. Importações gravadas antes da
 * correção têm o `result_json` mascarado; os valores são recuperados das colunas
 * sem máscara (`source_system`/`external_id` da importação e `external_item_id`
 * dos itens) — o id do item só quando um único valor gravado gera aquela máscara.
 */
export function restoreStoredIdentifiers(
  stored: ProcessResult,
  raw: { sourceSystem?: string | null; externalId?: string | null; externalItemIds?: string[] },
): ProcessResult {
  const restored: ProcessResult = { ...stored };
  if (typeof raw.sourceSystem === 'string' && raw.sourceSystem) restored.sourceSystem = raw.sourceSystem;
  if (typeof raw.externalId === 'string' && raw.externalId && stored.externalId != null) restored.externalId = raw.externalId;

  const rawIds = [...new Set((raw.externalItemIds ?? []).filter((id): id is string => typeof id === 'string' && id !== ''))];
  if (Array.isArray(stored.items) && rawIds.length > 0) {
    restored.items = stored.items.map((item) => {
      const current = item?.externalItemId;
      if (typeof current !== 'string' || rawIds.includes(current)) return item;
      const candidates = rawIds.filter((id) => maskedIdentifier(id) === current);
      return candidates.length === 1 ? { ...item, externalItemId: candidates[0] } : item;
    });
  }
  return restored;
}

function parseStoredResult(resultJson: unknown): ProcessResult | null {
  if (typeof resultJson !== 'string' || !resultJson) return null;
  try {
    const parsed = JSON.parse(resultJson);
    return parsed && typeof parsed === 'object' ? parsed as ProcessResult : null;
  } catch {
    return null;
  }
}

/**
 * Projetos liberados para o acesso restrito, ou null quando o acesso é à BU inteira
 * (ou não há escopo — chamadas internas). Lista vazia = nenhum projeto liberado.
 */
function restrictedProjectIds(scope?: OperationalScope | null): number[] | null {
  if (!scope || scope.accessMode !== 'PROJECT_RESTRICTED') return null;
  return Array.isArray(scope.allowedProjectIds) ? scope.allowedProjectIds : [];
}

// ─── Service ───────────────────────────────────────────────────────────────────

export class IntegracaoEscopoService {

  // ── Entry point ──────────────────────────────────────────────────────────────

  static async processarEscopoContratado(
    businessUnitId: number,
    actorId: number,
    ip: string,
    ua: string,
    headers: ProcessHeaders,
    payload: EscopoContratadoPayload,
  ): Promise<ProcessResult> {
    const startedAt = new Date();

    // 1. Check idempotency ──────────────────────────────────────────────────────
    const prior = await this.findPriorImport(businessUnitId, payload, headers.idempotencyKey);
    if (prior) {
      const stored = parseStoredResult(prior.result_json);
      const priorResult: ProcessResult = stored
        ? await this.restoreReplayIdentifiers(prior, stored)
        : { importId: prior.id, flowType: 'ESCOPO_CONTRATADO', sourceSystem: payload.sourceSystem, externalId: payload.externalId ?? null, status: 'IGNORADO_POR_IDEMPOTENCIA', totalItems: 0, processedItems: 0, failedItems: 0, items: [] };
      priorResult.status = 'IGNORADO_POR_IDEMPOTENCIA';
      return priorResult;
    }

    // 2. Create import record ───────────────────────────────────────────────────
    const [importId] = await db('integration_imports').insert({
      business_unit_id: businessUnitId,
      flow_type: 'ESCOPO_CONTRATADO',
      source_system: payload.sourceSystem,
      external_id: payload.externalId ?? null,
      correlation_id: headers.correlationId ?? null,
      idempotency_key: headers.idempotencyKey ?? null,
      status: 'PROCESSANDO',
      description: payload.description ?? null,
      total_items: payload.itens.length,
      processed_items: 0,
      failed_items: 0,
      requested_by: actorId,
      received_at: startedAt,
      raw_payload_json: JSON.stringify(sanitizePayload(payload)),
    });

    // 3. Emit received event ────────────────────────────────────────────────────
    DomainEventService.recordEvent({
      eventType: 'integracao.escopo_contratado_recebido',
      aggregateType: 'integration_import',
      aggregateId: importId,
      businessUnitId,
      actorUserId: actorId,
      actorType: 'USER',
      source: 'API',
      correlationId: headers.correlationId,
      payload: {
        importId,
        flowType: 'ESCOPO_CONTRATADO',
        sourceSystem: payload.sourceSystem,
        externalId: payload.externalId ?? null,
        totalItems: payload.itens.length,
      },
    }).catch(() => {});

    // 4. Process items ─────────────────────────────────────────────────────────
    const itemResults: ItemResult[] = [];
    let processedCount = 0;
    let failedCount = 0;

    for (const item of payload.itens) {
      try {
        const result = await this.processItem(
          importId, businessUnitId, payload, item, actorId, ip, ua, headers.idempotencyKey,
        );
        itemResults.push(result);
        if (result.status === 'VALIDADO') {
          processedCount++;
        } else {
          failedCount++;
        }
      } catch (err: unknown) {
        // Transação do item desfeita: com ela somem a trilha e os eventos do item.
        const errMsg = itemFailureMessage(err);
        itemResults.push({
          externalItemId: item.externalItemId ?? null,
          status: 'ERRO',
          action: 'REJECTED',
          errors: [errMsg],
        });
        failedCount++;
      }
    }

    // 4.5. Grant project access for PROJECT_RESTRICTED users ──────────────────
    const newProjectIds = [...new Set(
      itemResults
        .filter((r) => r.status === 'VALIDADO' && r.projetoId != null)
        .map((r) => r.projetoId as number),
    )];

    if (newProjectIds.length > 0) {
      const restrictedEntries = await db('user_project_access')
        .where({ user_id: actorId, business_unit_id: businessUnitId, access_type: 'PROJECT_RESTRICTED', ativo: true })
        .whereNull('deleted_at')
        .select('projeto_id')
        .orderBy('projeto_id', 'asc');

      if (Array.isArray(restrictedEntries) && restrictedEntries.length > 0) {
        const alreadyAllowed = new Set(restrictedEntries.map((e: any) => Number(e.projeto_id)));
        for (const projetoId of newProjectIds.filter((pid) => !alreadyAllowed.has(pid))) {
          const existing = await db('user_project_access')
            .where({ user_id: actorId, business_unit_id: businessUnitId, projeto_id: projetoId, access_type: 'PROJECT_RESTRICTED' })
            .whereNull('deleted_at')
            .andWhere('ativo', true)
            .first();
          if (!existing) {
            await db('user_project_access').insert({
              user_id: actorId, business_unit_id: businessUnitId, projeto_id: projetoId,
              access_type: 'PROJECT_RESTRICTED', ativo: true,
            });
            AuditService.log({ actorUserId: actorId, action: 'grant_project_access_integracao', entity: 'user_project_access', recordId: projetoId, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { user_id: actorId, business_unit_id: businessUnitId, projeto_id: projetoId } }).catch(() => {});
          }
        }
      }
    }

    // 5. Finalize import record ─────────────────────────────────────────────────
    const finalStatus: ImportStatus =
      failedCount === 0 ? 'PROCESSADO' :
      processedCount === 0 ? 'ERRO' :
      'PROCESSADO_COM_ERROS';

    const finalResult: ProcessResult = {
      importId,
      flowType: 'ESCOPO_CONTRATADO',
      sourceSystem: payload.sourceSystem,
      externalId: payload.externalId ?? null,
      status: finalStatus,
      totalItems: payload.itens.length,
      processedItems: processedCount,
      failedItems: failedCount,
      items: itemResults,
    };

    await db('integration_imports').where({ id: importId }).update({
      status: finalStatus,
      processed_items: processedCount,
      failed_items: failedCount,
      processed_at: new Date(),
      result_json: JSON.stringify(buildStoredResult(finalResult)),
    });

    // 6. Emit processed event ──────────────────────────────────────────────────
    const processedEventType = finalStatus === 'PROCESSADO'
      ? 'integracao.escopo_contratado_processado'
      : 'integracao.escopo_contratado_processado_com_erros';

    DomainEventService.recordEvent({
      eventType: processedEventType,
      aggregateType: 'integration_import',
      aggregateId: importId,
      businessUnitId,
      actorUserId: actorId,
      actorType: 'USER',
      source: 'API',
      correlationId: headers.correlationId,
      payload: {
        importId,
        flowType: 'ESCOPO_CONTRATADO',
        sourceSystem: payload.sourceSystem,
        externalId: payload.externalId ?? null,
        totalItems: payload.itens.length,
        processedItems: processedCount,
        failedItems: failedCount,
      },
    }).catch(() => {});

    // 7. Write integration log ─────────────────────────────────────────────────
    await this.writeLog({
      businessUnitId,
      sourceSystem: payload.sourceSystem,
      correlationId: headers.correlationId,
      idempotencyKey: headers.idempotencyKey,
      httpStatus: httpStatusForImportStatus(finalStatus),
      status: finalStatus,
      requestSummary: `itens=${payload.itens.length} externalId=${payload.externalId ?? '-'}`,
      responseSummary: `processados=${processedCount} falhas=${failedCount}`,
      startedAt,
    });

    return finalResult;
  }

  // ── Reenvio idempotente: identificadores da primeira resposta ────────────────

  private static async restoreReplayIdentifiers(prior: any, stored: ProcessResult): Promise<ProcessResult> {
    // Só importações gravadas antes da correção têm o id do item mascarado (contém "*").
    const needsItemIds = Array.isArray(stored.items)
      && stored.items.some((item) => typeof item?.externalItemId === 'string' && item.externalItemId.includes('*'));
    let externalItemIds: string[] = [];
    if (needsItemIds) {
      const rows = await db('escopo_contratado_itens')
        .where({ integration_import_id: prior.id })
        .whereNotNull('external_item_id')
        .select('external_item_id');
      externalItemIds = Array.isArray(rows) ? rows.map((row: any) => row.external_item_id) : [];
    }
    return restoreStoredIdentifiers(stored, {
      sourceSystem: prior.source_system ?? null,
      externalId: prior.external_id ?? null,
      externalItemIds,
    });
  }

  // ── Item já gravado (mesma importação ou reenvio do mesmo lote) ──────────────

  /**
   * Item já gravado com o mesmo id externo: primeiro na própria importação (id
   * repetido no lote, como antes); depois, item VALIDADO de importação anterior do
   * mesmo lote — mesmo sistema de origem + id externo do lote, ou mesma chave de
   * idempotência. Antes só a importação atual (sempre nova) era consultada e o
   * reenvio de uma importação PROCESSADO_COM_ERROS criava de novo os itens, ativos e
   * ciclos que já tinham dado certo. Itens com ERRO não casam: são reprocessados.
   */
  private static async findExistingItem(
    trx: any,
    buId: number,
    importId: number,
    payload: EscopoContratadoPayload,
    idempotencyKey: string | undefined,
    externalItemId: string,
  ): Promise<any | null> {
    const sameImport = await trx('escopo_contratado_itens')
      .where({ integration_import_id: importId, external_item_id: externalItemId })
      .whereNull('deleted_at')
      .first();
    if (sameImport) return sameImport;

    const byExternal = Boolean(payload.sourceSystem && payload.externalId);
    if (!byExternal && !idempotencyKey) return null;

    const previous = await trx('escopo_contratado_itens as ei')
      .where('ei.business_unit_id', buId)
      .where('ei.external_item_id', externalItemId)
      .where('ei.status', 'VALIDADO')
      .where('ei.integration_import_id', '<>', importId)
      .whereNull('ei.deleted_at')
      .whereIn('ei.integration_import_id', function batchImports(this: any) {
        this.select('ii.id')
          .from('integration_imports as ii')
          .where('ii.business_unit_id', buId)
          .where('ii.flow_type', 'ESCOPO_CONTRATADO')
          .whereNull('ii.deleted_at')
          .where(function sameBatch(this: any) {
            if (byExternal) {
              this.orWhere(function sameExternal(this: any) {
                this.where('ii.source_system', payload.sourceSystem).where('ii.external_id', payload.externalId);
              });
            }
            if (idempotencyKey) this.orWhere('ii.idempotency_key', idempotencyKey);
          });
      })
      .orderBy('ei.id', 'asc')
      .first('ei.*');
    return previous ?? null;
  }

  // ── Process single item ───────────────────────────────────────────────────────

  private static async processItem(
    importId: number,
    businessUnitId: number,
    payload: EscopoContratadoPayload,
    item: EscopoItemInput,
    actorId: number,
    ip: string,
    ua: string,
    idempotencyKey?: string,
  ): Promise<ItemResult> {
    const errors: string[] = [];

    // Basic validation ──────────────────────────────────────────────────────────
    if (!item.quantidade || item.quantidade <= 0) {
      errors.push('Quantidade deve ser maior que zero.');
    }
    if (!item.localidade?.nome) errors.push('Localidade.nome é obrigatório.');
    if (item.localidade?.tipo && !TIPOS_LOCALIDADE_VALIDOS.includes(item.localidade.tipo.toUpperCase())) {
      errors.push(`Localidade.tipo inválido ("${item.localidade.tipo}"). Use: ${TIPOS_LOCALIDADE_VALIDOS.join(', ')}.`);
    }
    if (!item.fabricante?.nome) errors.push('Fabricante.nome é obrigatório.');
    if (!item.tipoAtivo?.nome) errors.push('TipoAtivo.nome é obrigatório.');
    if (!item.modelo?.nome) errors.push('Modelo.nome é obrigatório.');
    if (!payload.cliente?.razaoSocial && !payload.cliente?.cnpj && !payload.cliente?.codigoTerceiros) {
      errors.push('Cliente deve ter razaoSocial, cnpj ou codigoTerceiros.');
    }
    if (!payload.projeto?.codigoProjeto) errors.push('Projeto.codigoProjeto é obrigatório.');
    if (!payload.projeto?.nomeProjeto) errors.push('Projeto.nomeProjeto é obrigatório.');

    if (errors.length > 0) {
      await this.insertItemRecord(importId, businessUnitId, item.externalItemId, item.quantidade, null, null, null, null, null, 'ERRO', item.observacao, errors.join('; '));
      DomainEventService.recordEvent({ eventType: 'integracao.escopo_contratado_item_rejeitado', aggregateType: 'escopo_item', aggregateId: importId, businessUnitId, actorUserId: actorId, source: 'API', payload: { importId, externalItemId: item.externalItemId, errors } }).catch(() => {});
      return { externalItemId: item.externalItemId ?? null, status: 'ERRO', action: 'REJECTED', errors };
    }

    // Upserts inside a transaction ─────────────────────────────────────────────
    return await db.transaction(async (trx) => {
      const clienteId = await this.upsertCliente(trx, businessUnitId, payload.cliente, actorId, ip, ua);
      const projetoId = await this.upsertProjeto(trx, businessUnitId, payload.projeto, actorId, ip, ua);
      await this.linkClienteProjeto(trx, businessUnitId, clienteId, projetoId);

      let contratoId: number | null = null;
      if (payload.contrato?.numeroContrato) {
        contratoId = await this.upsertContrato(trx, businessUnitId, payload.contrato, projetoId, actorId, ip, ua);
      }

      const localidadeId = await this.upsertLocalidade(trx, businessUnitId, item.localidade, clienteId, actorId, ip, ua);
      const fabricanteId = await this.upsertFabricante(trx, businessUnitId, item.fabricante, actorId, ip, ua);

      let tecnologiaId: number | null = null;
      if (item.tecnologia?.nome) {
        tecnologiaId = await this.upsertTecnologia(trx, businessUnitId, item.tecnologia, actorId, ip, ua);
      }

      const tipoAtivoId = await this.upsertTipoAtivo(trx, businessUnitId, item.tipoAtivo, actorId, ip, ua);
      const modeloAtivoId = await this.upsertModelo(trx, businessUnitId, item.modelo, fabricanteId, tipoAtivoId, tecnologiaId, actorId, ip, ua);

      // Idempotency check for item ───────────────────────────────────────────────
      const existingItem = item.externalItemId
        ? await this.findExistingItem(trx, businessUnitId, importId, payload, idempotencyKey, item.externalItemId)
        : null;

      let itemDbId: number;
      let action: ItemAction = 'CREATED';

      if (existingItem) {
        await trx('escopo_contratado_itens')
          .where({ id: existingItem.id })
          .update({
            // Item de importação anterior do mesmo lote passa para a importação atual:
            // os ativos/ciclos que faltavam vão para ela, e o diagnóstico, o reparo, as
            // contagens e o escopo por projeto da importação nova precisam enxergar o item.
            integration_import_id: importId,
            quantidade_contratada: item.quantidade,
            quantidade_pendente: item.quantidade - (existingItem.quantidade_implantada ?? 0),
            observacao: item.observacao ?? existingItem.observacao,
            status: 'VALIDADO',
            error_message: null,
            updated_at: new Date(),
          });
        itemDbId = existingItem.id;
        action = 'UPDATED';
      } else {
        const [inserted] = await trx('escopo_contratado_itens').insert({
          business_unit_id: businessUnitId,
          integration_import_id: importId,
          external_item_id: item.externalItemId ?? null,
          cliente_id: clienteId,
          projeto_id: projetoId,
          contrato_id: contratoId,
          localidade_id: localidadeId,
          fabricante_id: fabricanteId,
          tecnologia_id: tecnologiaId,
          tipo_ativo_id: tipoAtivoId,
          modelo_ativo_id: modeloAtivoId,
          part_number: item.modelo.partNumber ?? null,
          codigo_terceiros_modelo: item.modelo.codigoTerceiros ?? null,
          quantidade_contratada: item.quantidade,
          quantidade_implantada: 0,
          quantidade_pendente: item.quantidade,
          status: 'VALIDADO',
          observacao: item.observacao ?? null,
          error_message: null,
        });
        itemDbId = inserted;
      }

      // Materialize ativos planejados and ciclos PENDENTES
      const { ativosCreated, ciclosCreated } = await this.materializeAtivosECiclos(
        trx, businessUnitId, itemDbId, item, modeloAtivoId, fabricanteId, tipoAtivoId, tecnologiaId,
        clienteId, projetoId, contratoId, localidadeId, importId, actorId, ip, ua,
      );

      const eventType = action === 'CREATED'
        ? 'integracao.escopo_contratado_item_criado'
        : 'integracao.escopo_contratado_item_atualizado';

      // Eventos pela transação do item: desfeito o item, os eventos somem junto
      // (antes ficavam gravados por outra conexão e o despachante de webhooks os enviava).
      await DomainEventService.recordEvent({
        eventType,
        aggregateType: 'escopo_item',
        aggregateId: itemDbId,
        businessUnitId,
        actorUserId: actorId,
        source: 'API',
        payload: { importId, itemId: itemDbId, externalItemId: item.externalItemId, clienteId, projetoId, modeloAtivoId, quantidade: item.quantidade, ativosCreated, ciclosCreated },
      }, trx);

      if (ciclosCreated > 0) {
        await DomainEventService.recordEvent({
          eventType: 'integracao.escopo_contratado_ciclos_pendentes_criados',
          aggregateType: 'escopo_item',
          aggregateId: itemDbId,
          businessUnitId,
          actorUserId: actorId,
          source: 'API',
          payload: { importId, itemId: itemDbId, clienteId, projetoId, localidadeId, modeloAtivoId, ciclosCreated, ativosCreated },
        }, trx);
      }

      return {
        externalItemId: item.externalItemId ?? null,
        status: 'VALIDADO' as ItemStatus,
        action,
        clienteId,
        projetoId,
        contratoId,
        localidadeId,
        modeloAtivoId,
        quantidadeContratada: item.quantidade,
        quantidadeImplantada: 0,
        quantidadePendente: item.quantidade,
        ativosCreated,
        ciclosCreated,
      };
    });
  }

  // ── Upsert: Cliente ──────────────────────────────────────────────────────────

  private static async upsertCliente(
    trx: any,
    buId: number,
    data: ClienteInput,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<number> {
    const normalCnpj = data.cnpj ? normalizeCnpj(data.cnpj) : null;

    let existing: any = null;

    // Match priority: CNPJ → codigoTerceiros → razaoSocial + BU
    if (normalCnpj) {
      existing = await trx('clientes')
        .where({ business_unit_id: buId, cnpj: normalCnpj })
        .whereNull('deleted_at')
        .first();
    }
    if (!existing && data.codigoTerceiros) {
      existing = await trx('clientes')
        .where({ business_unit_id: buId, codigo_terceiros: data.codigoTerceiros })
        .whereNull('deleted_at')
        .first();
    }
    if (!existing && data.razaoSocial) {
      existing = await trx('clientes')
        .where({ business_unit_id: buId })
        .whereRaw('LOWER(razao_social) = LOWER(?)', [data.razaoSocial])
        .whereNull('deleted_at')
        .first();
    }

    const enderecoCompleto = [
      data.endereco,
      data.cidade ? `${data.cidade}${data.estado ? ` - ${data.estado}` : ''}` : null,
      data.cep,
    ].filter(Boolean).join(', ');

    if (existing) {
      const updates: Record<string, any> = {};
      if (data.nomeFantasia && !existing.nome_fantasia) updates.nome_fantasia = data.nomeFantasia;
      if (data.codigoTerceiros && !existing.codigo_terceiros) updates.codigo_terceiros = data.codigoTerceiros;
      if (normalCnpj && !existing.cnpj) updates.cnpj = normalCnpj;
      if (enderecoCompleto && !existing.endereco) updates.endereco = enderecoCompleto;
      if (Object.keys(updates).length > 0) {
        updates.updated_at = new Date();
        await trx('clientes').where({ id: existing.id }).update(updates);
        await AuditService.logWith(trx, { actorUserId: actorId, action: 'edicao_cliente_integracao', entity: 'clientes', recordId: existing.id, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: updates });
      }
      return existing.id;
    }

    if (!data.razaoSocial) {
      throw buildAppError('Cliente.razaoSocial é obrigatório para criar um novo cliente.');
    }

    const [clienteId] = await trx('clientes').insert({
      business_unit_id: buId,
      razao_social: data.razaoSocial,
      nome_fantasia: data.nomeFantasia ?? null,
      cnpj: normalCnpj ?? '',
      endereco: enderecoCompleto,
      codigo_terceiros: data.codigoTerceiros ?? null,
      status: 'ATIVO',
    });

    await AuditService.logWith(trx, { actorUserId: actorId, action: 'criacao_cliente_integracao', entity: 'clientes', recordId: clienteId, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { business_unit_id: buId, razao_social: data.razaoSocial } });
    return clienteId;
  }

  // ── Upsert: Projeto ───────────────────────────────────────────────────────────

  private static async upsertProjeto(
    trx: any,
    buId: number,
    data: ProjetoInput,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<number> {
    const existing = await trx('projetos')
      .where({ business_unit_id: buId, codigo_projeto: data.codigoProjeto })
      .whereNull('deleted_at')
      .first();

    if (existing) {
      const updates: Record<string, any> = {};
      if (data.segmento && !existing.segmento) updates.segmento = data.segmento;
      if (data.descricao && !existing.descricao) updates.descricao = data.descricao;
      if (data.dataInicio && !existing.data_inicio) updates.data_inicio = data.dataInicio;
      if (data.dataFim && !existing.data_fim) updates.data_fim = data.dataFim;
      if (Object.keys(updates).length > 0) {
        await trx('projetos').where({ id: existing.id }).update({ ...updates, updated_at: new Date() });
      }
      return existing.id;
    }

    const [projetoId] = await trx('projetos').insert({
      business_unit_id: buId,
      codigo_projeto: data.codigoProjeto,
      nome_projeto: data.nomeProjeto,
      descricao: data.descricao ?? null,
      segmento: data.segmento ?? null,
      data_inicio: data.dataInicio ?? null,
      data_fim: data.dataFim ?? null,
      status: 'ATIVO',
    });

    await AuditService.logWith(trx, { actorUserId: actorId, action: 'criacao_projeto_integracao', entity: 'projetos', recordId: projetoId, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { business_unit_id: buId, codigo_projeto: data.codigoProjeto } });
    return projetoId;
  }

  // ── Link: Cliente <-> Projeto ─────────────────────────────────────────────────

  private static async linkClienteProjeto(trx: any, buId: number, clienteId: number, projetoId: number): Promise<void> {
    const exists = await trx('cliente_projetos')
      .where({ business_unit_id: buId, cliente_id: clienteId, projeto_id: projetoId })
      .first();
    if (!exists) {
      await trx('cliente_projetos').insert({ business_unit_id: buId, cliente_id: clienteId, projeto_id: projetoId, ativo: true });
    }
  }

  // ── Upsert: Contrato ──────────────────────────────────────────────────────────

  private static async upsertContrato(
    trx: any,
    buId: number,
    data: ContratoInput,
    projetoId: number,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<number> {
    const existing = await trx('contratos')
      .where({ business_unit_id: buId, numero_contrato: data.numeroContrato, projeto_id: projetoId })
      .whereNull('deleted_at')
      .first();

    if (existing) return existing.id;

    const tiposValidos = ['CONTRATO', 'ADITIVO'];
    const tipoContrato = data.tipo && tiposValidos.includes(data.tipo) ? data.tipo : 'CONTRATO';

    const statusValidos = ['ATIVO', 'INATIVO', 'ENCERRADO', 'CANCELADO'];
    const statusContrato = data.status && statusValidos.includes(data.status) ? data.status : 'ATIVO';

    const [contratoId] = await trx('contratos').insert({
      business_unit_id: buId,
      projeto_id: projetoId,
      numero_contrato: data.numeroContrato,
      tipo: tipoContrato,
      descricao: data.descricao ?? null,
      data_inicio: data.dataInicio ?? null,
      data_fim: data.dataFim ?? null,
      status: statusContrato,
    });

    await AuditService.logWith(trx, { actorUserId: actorId, action: 'criacao_contrato_integracao', entity: 'contratos', recordId: contratoId, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { business_unit_id: buId, numero_contrato: data.numeroContrato } });
    return contratoId;
  }

  // ── Upsert: Localidade ────────────────────────────────────────────────────────

  private static async upsertLocalidade(
    trx: any,
    buId: number,
    data: LocalidadeInput,
    clienteId: number,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<number> {
    let existing: any = null;

    if (data.codigoLocalidade) {
      existing = await trx('localidades')
        .where({ business_unit_id: buId, cliente_id: clienteId, codigo_localidade: data.codigoLocalidade })
        .whereNull('deleted_at')
        .first();
    }
    if (!existing) {
      existing = await trx('localidades')
        .where({ business_unit_id: buId, cliente_id: clienteId })
        .whereRaw('LOWER(nome) = LOWER(?)', [data.nome])
        .whereNull('deleted_at')
        .first();
    }

    // Invalid values are already rejected earlier in processItem's validation pass —
    // this only has to resolve the "tipo omitted" case, since the field is optional
    // but the column is NOT NULL. Falls back to 'OUTRO' rather than null so a caller
    // who skips this optional field never crashes the insert below.
    const tipoLocalidade = data.tipo && TIPOS_LOCALIDADE_VALIDOS.includes(data.tipo.toUpperCase())
      ? data.tipo.toUpperCase()
      : 'OUTRO';

    if (existing) {
      const updates: Record<string, any> = {};
      if (data.cidade && !existing.cidade) updates.cidade = data.cidade;
      if (data.estado && !existing.estado) updates.estado = data.estado;
      if (data.codigoLocalidade && !existing.codigo_localidade) updates.codigo_localidade = data.codigoLocalidade;
      if (tipoLocalidade && !existing.tipo_localidade) updates.tipo_localidade = tipoLocalidade;
      if (data.responsavel && !existing.responsavel_nome) updates.responsavel_nome = data.responsavel;
      if (data.codigoTerceiros && !existing.codigo_terceiros) updates.codigo_terceiros = data.codigoTerceiros;
      if (Object.keys(updates).length > 0) {
        await trx('localidades').where({ id: existing.id }).update({ ...updates, updated_at: new Date() });
      }
      return existing.id;
    }

    const [localidadeId] = await trx('localidades').insert({
      business_unit_id: buId,
      cliente_id: clienteId,
      codigo_localidade: data.codigoLocalidade ?? null,
      nome: data.nome,
      tipo_localidade: tipoLocalidade,
      cidade: data.cidade ?? null,
      estado: data.estado ?? null,
      endereco: data.endereco ?? null,
      cep: data.cep ?? null,
      responsavel_nome: data.responsavel ?? null,
      codigo_terceiros: data.codigoTerceiros ?? null,
      status: 'ATIVO',
    });

    await AuditService.logWith(trx, { actorUserId: actorId, action: 'criacao_localidade_integracao', entity: 'localidades', recordId: localidadeId, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { business_unit_id: buId, nome: data.nome, cliente_id: clienteId } });
    return localidadeId;
  }

  // ── Upsert: Fabricante ────────────────────────────────────────────────────────

  private static async upsertFabricante(
    trx: any,
    buId: number,
    data: FabricanteInput,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<number> {
    let existing: any = null;

    if (data.codigoTerceiros) {
      existing = await trx('fabricantes')
        .where({ business_unit_id: buId, codigo_terceiros: data.codigoTerceiros })
        .whereNull('deleted_at')
        .first();
    }
    if (!existing) {
      existing = await trx('fabricantes')
        .where({ business_unit_id: buId })
        .whereRaw('LOWER(nome) = LOWER(?)', [data.nome])
        .whereNull('deleted_at')
        .first();
    }

    if (existing) {
      if (data.codigoTerceiros && !existing.codigo_terceiros) {
        await trx('fabricantes').where({ id: existing.id }).update({ codigo_terceiros: data.codigoTerceiros, updated_at: new Date() });
      }
      return existing.id;
    }

    const [id] = await trx('fabricantes').insert({
      business_unit_id: buId,
      nome: data.nome,
      codigo_terceiros: data.codigoTerceiros ?? null,
      status: 'ATIVO',
    });

    await AuditService.logWith(trx, { actorUserId: actorId, action: 'criacao_fabricante_integracao', entity: 'fabricantes', recordId: id, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { business_unit_id: buId, nome: data.nome } });
    return id;
  }

  // ── Upsert: Tecnologia ────────────────────────────────────────────────────────

  private static async upsertTecnologia(
    trx: any,
    buId: number,
    data: TecnologiaInput,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<number> {
    let existing: any = null;

    if (data.codigoTerceiros) {
      existing = await trx('tecnologias')
        .where({ business_unit_id: buId, codigo_terceiros: data.codigoTerceiros })
        .whereNull('deleted_at')
        .first();
    }
    if (!existing) {
      existing = await trx('tecnologias')
        .where({ business_unit_id: buId })
        .whereRaw('LOWER(nome) = LOWER(?)', [data.nome])
        .whereNull('deleted_at')
        .first();
    }

    if (existing) return existing.id;

    const [id] = await trx('tecnologias').insert({
      business_unit_id: buId,
      nome: data.nome,
      codigo_terceiros: data.codigoTerceiros ?? null,
      status: 'ATIVO',
    });

    await AuditService.logWith(trx, { actorUserId: actorId, action: 'criacao_tecnologia_integracao', entity: 'tecnologias', recordId: id, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { business_unit_id: buId, nome: data.nome } });
    return id;
  }

  // ── Upsert: Tipo Ativo ────────────────────────────────────────────────────────

  private static async upsertTipoAtivo(
    trx: any,
    buId: number,
    data: TipoAtivoInput,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<number> {
    let existing: any = null;

    if (data.codigoTerceiros) {
      existing = await trx('tipos_ativo')
        .where({ business_unit_id: buId, codigo_terceiros: data.codigoTerceiros })
        .whereNull('deleted_at')
        .first();
    }
    if (!existing) {
      existing = await trx('tipos_ativo')
        .where({ business_unit_id: buId })
        .whereRaw('LOWER(nome) = LOWER(?)', [data.nome])
        .whereNull('deleted_at')
        .first();
    }

    if (existing) return existing.id;

    const [id] = await trx('tipos_ativo').insert({
      business_unit_id: buId,
      nome: data.nome,
      codigo_terceiros: data.codigoTerceiros ?? null,
      status: 'ATIVO',
    });

    await AuditService.logWith(trx, { actorUserId: actorId, action: 'criacao_tipo_ativo_integracao', entity: 'tipos_ativo', recordId: id, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { business_unit_id: buId, nome: data.nome } });
    return id;
  }

  // ── Upsert: Modelo ────────────────────────────────────────────────────────────

  private static async upsertModelo(
    trx: any,
    buId: number,
    data: ModeloInput,
    fabricanteId: number,
    tipoAtivoId: number,
    tecnologiaId: number | null,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<number> {
    let existing: any = null;

    // Match priority: partNumber+fabricante → codigoTerceiros → nome+fabricante+tipo
    if (data.partNumber) {
      existing = await trx('modelos_ativo')
        .where({ business_unit_id: buId, fabricante_id: fabricanteId, part_number: data.partNumber })
        .whereNull('deleted_at')
        .first();
    }
    if (!existing && data.codigoTerceiros) {
      existing = await trx('modelos_ativo')
        .where({ business_unit_id: buId, codigo_terceiros: data.codigoTerceiros })
        .whereNull('deleted_at')
        .first();
    }
    if (!existing) {
      existing = await trx('modelos_ativo')
        .where({ business_unit_id: buId, fabricante_id: fabricanteId, tipo_ativo_id: tipoAtivoId })
        .whereRaw('LOWER(nome) = LOWER(?)', [data.nome])
        .whereNull('deleted_at')
        .first();
    }

    if (existing) {
      const updates: Record<string, any> = {};
      if (data.partNumber && !existing.part_number) updates.part_number = data.partNumber;
      if (data.codigoTerceiros && !existing.codigo_terceiros) updates.codigo_terceiros = data.codigoTerceiros;
      if (tecnologiaId && !existing.tecnologia_id) updates.tecnologia_id = tecnologiaId;
      if (Object.keys(updates).length > 0) {
        await trx('modelos_ativo').where({ id: existing.id }).update({ ...updates, updated_at: new Date() });
      }
      return existing.id;
    }

    const [id] = await trx('modelos_ativo').insert({
      business_unit_id: buId,
      nome: data.nome,
      fabricante_id: fabricanteId,
      tipo_ativo_id: tipoAtivoId,
      tecnologia_id: tecnologiaId,
      part_number: data.partNumber ?? null,
      codigo_terceiros: data.codigoTerceiros ?? null,
      status: 'ATIVO',
    });

    await AuditService.logWith(trx, { actorUserId: actorId, action: 'criacao_modelo_integracao', entity: 'modelos_ativo', recordId: id, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { business_unit_id: buId, nome: data.nome, fabricante_id: fabricanteId } });
    return id;
  }

  // ── Materialize ativos planejados + ciclos PENDENTES ─────────────────────────

  private static async materializeAtivosECiclos(
    trx: any,
    buId: number,
    escopoItemId: number,
    item: EscopoItemInput,
    modeloAtivoId: number,
    fabricanteId: number,
    tipoAtivoId: number,
    tecnologiaId: number | null,
    clienteId: number,
    projetoId: number,
    contratoId: number | null,
    localidadeId: number,
    importId: number,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<{ ativosCreated: number; ciclosCreated: number }> {
    const existingAtivos = await trx('ativos')
      .where({ business_unit_id: buId, escopo_contratado_item_id: escopoItemId })
      .whereNull('deleted_at')
      .orderBy('id', 'asc')
      .select('id');

    const existingCount = existingAtivos.length;
    const targetCount = item.quantidade;
    let ativosCreated = 0;
    let ciclosCreated = 0;

    if (existingCount < targetCount) {
      for (let seq = existingCount + 1; seq <= targetCount; seq++) {
        const ativoId = await this.createAtivoPlayned(
          trx, buId, item, modeloAtivoId, fabricanteId, tipoAtivoId, tecnologiaId,
          seq, targetCount, escopoItemId, importId, actorId, ip, ua,
        );
        await this.createCicloPendente(
          trx, buId, ativoId, clienteId, projetoId, contratoId, localidadeId,
          escopoItemId, importId, item.externalItemId, actorId, ip, ua,
        );
        ativosCreated++;
        ciclosCreated++;
      }
    } else if (existingCount > targetCount) {
      // Cancel excess PENDENTE ciclos created by this integration (keep the oldest ones)
      const toCancel = existingAtivos.slice(targetCount);
      for (const ativoRow of toCancel) {
        const pendenteCiclo = await trx('base_instalada_ciclos')
          .where({
            business_unit_id: buId,
            ativo_id: ativoRow.id,
            status: 'PENDENTE',
            origem_integracao: 'ESCOPO_CONTRATADO',
          })
          .whereNull('deleted_at')
          .first();
        if (pendenteCiclo) {
          await this.cancelExcessCiclo(trx, buId, pendenteCiclo, ativoRow.id, existingCount, targetCount, escopoItemId, importId, actorId, ip, ua);
        }
      }
    }

    return { ativosCreated, ciclosCreated };
  }

  /**
   * Cancela o ciclo PENDENTE excedente e exclui o ativo planejado (reenvio com
   * quantidade menor), com trilha e evento como o cancelamento pela tela
   * (`cancelamento_ciclo` + `ciclo.cancelado`) e trilha da exclusão do ativo —
   * tudo pela transação do item. Antes o cancelamento não deixava rastro.
   */
  private static async cancelExcessCiclo(
    trx: any,
    buId: number,
    ciclo: any,
    ativoId: number,
    existingCount: number,
    targetCount: number,
    escopoItemId: number,
    importId: number,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<void> {
    const now = new Date();
    const motivo = `Quantidade reduzida de ${existingCount} para ${targetCount} por reenvio de integração`;

    await trx('base_instalada_ciclos').where({ id: ciclo.id }).update({
      status: 'CANCELADO',
      situacao: 'ENCERRADO',
      data_cancelamento: now,
      motivo_cancelamento: motivo,
      updated_at: now,
    });
    await trx('ativos').where({ id: ativoId }).update({
      deleted_at: now,
      updated_at: now,
    });

    await AuditService.logWith(trx, {
      actorUserId: actorId,
      businessUnitId: buId,
      action: 'cancelamento_ciclo',
      entity: 'base_instalada_ciclos',
      recordId: ciclo.id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { status: ciclo.status, situacao: ciclo.situacao },
      newValues: { status: 'CANCELADO', situacao: 'ENCERRADO', motivo_cancelamento: motivo, origem: 'integracao', escopo_contratado_item_id: escopoItemId, integration_import_id: importId },
    });
    await AuditService.logWith(trx, {
      actorUserId: actorId,
      businessUnitId: buId,
      action: 'exclusao_ativo_integracao',
      entity: 'ativos',
      recordId: ativoId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { deleted_at: null },
      newValues: { deleted_at: now.toISOString(), motivo, escopo_contratado_item_id: escopoItemId, integration_import_id: importId },
    });

    const cicloSnapshot = await EntitySnapshotService.getCicloSnapshot(ciclo.id, trx);
    await DomainEventService.recordEvent({
      eventType: 'ciclo.cancelado',
      aggregateType: 'ciclo',
      aggregateId: ciclo.id,
      businessUnitId: buId,
      clienteId: ciclo.cliente_id ?? null,
      projetoId: ciclo.projeto_id ?? null,
      contratoId: ciclo.contrato_id ?? null,
      ativoId,
      cicloId: ciclo.id,
      localidadeId: ciclo.localidade_id ?? null,
      actorUserId: actorId,
      source: 'API',
      payload: { ...cicloSnapshot, statusAnterior: ciclo.status, motivo, ativoExcluido: true, escopoItemId, importId },
    }, trx);
  }

  // ── Create ativo planejado (sem número de série) ──────────────────────────────

  private static async createAtivoPlayned(
    trx: any,
    buId: number,
    item: EscopoItemInput,
    modeloAtivoId: number,
    fabricanteId: number,
    tipoAtivoId: number,
    tecnologiaId: number | null,
    seq: number,
    total: number,
    escopoItemId: number,
    importId: number,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<number> {
    const seqLabel = `${String(seq).padStart(3, '0')}/${String(total).padStart(3, '0')}`;
    const localRef = item.localidade?.codigoLocalidade ?? item.localidade?.nome ?? '?';
    const descricao = `Ativo pendente - ${item.modelo.nome} - ${localRef} - ${seqLabel}`;

    const [ativoId] = await trx('ativos').insert({
      business_unit_id: buId,
      descricao,
      numero_serie: null,
      modelo_id: modeloAtivoId,
      fabricante_id: fabricanteId,
      tipo_ativo_id: tipoAtivoId,
      tecnologia_id: tecnologiaId ?? null,
      status: 'ATIVO',
      escopo_contratado_item_id: escopoItemId,
      integration_import_id: importId,
      origem_integracao: 'ESCOPO_CONTRATADO',
    });

    await AuditService.logWith(trx, {
      actorUserId: actorId,
      action: 'criacao_ativo_integracao',
      entity: 'ativos',
      recordId: ativoId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { business_unit_id: buId, descricao, modelo_id: modeloAtivoId, escopo_contratado_item_id: escopoItemId },
    });

    const ativoSnapshot = await EntitySnapshotService.getAtivoSnapshot(ativoId, trx);
    await DomainEventService.recordEvent({
      eventType: 'ativo.criado_pendente_por_integracao',
      aggregateType: 'ativo',
      aggregateId: ativoId,
      businessUnitId: buId,
      actorUserId: actorId,
      source: 'API',
      payload: { ...ativoSnapshot, escopoItemId, importId, seq, total },
    }, trx);

    return ativoId;
  }

  // ── Create ciclo PENDENTE por integração ──────────────────────────────────────

  private static async createCicloPendente(
    trx: any,
    buId: number,
    ativoId: number,
    clienteId: number,
    projetoId: number,
    contratoId: number | null,
    localidadeId: number,
    escopoItemId: number,
    importId: number,
    externalItemId: string | undefined,
    actorId: number,
    ip: string,
    ua: string,
  ): Promise<number> {
    const today = todaySaoPaulo();

    const [cicloId] = await trx('base_instalada_ciclos').insert({
      business_unit_id: buId,
      ativo_id: ativoId,
      cliente_id: clienteId,
      projeto_id: projetoId,
      contrato_id: contratoId ?? null,
      localidade_id: localidadeId,
      ciclo_codigo: `INT-TMP-${randomUUID()}`,
      status: 'PENDENTE',
      situacao: 'ATIVO',
      data_inicio: today,
      monitoramento: false,
      observacao: `Criado por integração. ImportId: ${importId}. ExternalItemId: ${externalItemId ?? '-'}.`,
      escopo_contratado_item_id: escopoItemId,
      integration_import_id: importId,
      origem_integracao: 'ESCOPO_CONTRATADO',
    });

    const cicloCodigo = `BI-${cicloCodigoYear()}-${String(cicloId).padStart(6, '0')}`;
    await trx('base_instalada_ciclos').where({ id: cicloId }).update({ ciclo_codigo: cicloCodigo });

    await AuditService.logWith(trx, {
      actorUserId: actorId,
      action: 'criacao_ciclo_integracao',
      entity: 'base_instalada_ciclos',
      recordId: cicloId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { business_unit_id: buId, ativo_id: ativoId, status: 'PENDENTE', escopo_contratado_item_id: escopoItemId },
    });

    const cicloSnapshot = await EntitySnapshotService.getCicloSnapshot(cicloId, trx);
    await DomainEventService.recordEvent({
      eventType: 'ciclo.criado_pendente_por_integracao',
      aggregateType: 'ciclo',
      aggregateId: cicloId,
      businessUnitId: buId,
      actorUserId: actorId,
      source: 'API',
      payload: { ...cicloSnapshot, escopoItemId, importId },
    }, trx);

    return cicloId;
  }

  // ── Insert item record (for ERRO case) ───────────────────────────────────────

  private static async insertItemRecord(
    importId: number,
    buId: number,
    externalItemId: string | undefined,
    quantidade: number,
    clienteId: number | null,
    projetoId: number | null,
    localidadeId: number | null,
    modeloAtivoId: number | null,
    contratoId: number | null,
    status: string,
    observacao: string | undefined,
    errorMessage: string,
  ): Promise<void> {
    await db('escopo_contratado_itens').insert({
      business_unit_id: buId,
      integration_import_id: importId,
      external_item_id: externalItemId ?? null,
      cliente_id: clienteId,
      projeto_id: projetoId,
      contrato_id: contratoId,
      localidade_id: localidadeId,
      modelo_ativo_id: modeloAtivoId,
      quantidade_contratada: quantidade && quantidade > 0 ? quantidade : 0,
      quantidade_implantada: 0,
      quantidade_pendente: quantidade && quantidade > 0 ? quantidade : 0,
      status,
      observacao: observacao ?? null,
      error_message: errorMessage,
    }).catch(() => {});
  }

  // ── Prior import check (idempotency) ─────────────────────────────────────────

  private static async findPriorImport(
    buId: number,
    payload: EscopoContratadoPayload,
    idempotencyKey?: string,
  ): Promise<any | null> {
    // Only a fully successful import blocks reprocessing.
    // ERRO and PROCESSADO_COM_ERROS allow reenvio so the missing parts get created.
    const BLOCKING = ['PROCESSADO', 'IGNORADO_POR_IDEMPOTENCIA'];

    if (idempotencyKey) {
      const byKey = await db('integration_imports')
        .where({ business_unit_id: buId, flow_type: 'ESCOPO_CONTRATADO', idempotency_key: idempotencyKey })
        .whereIn('status', BLOCKING)
        .whereNull('deleted_at')
        .orderBy('id', 'desc')
        .first();
      if (byKey) return byKey;
    }

    if (payload.externalId && payload.sourceSystem) {
      const byExternal = await db('integration_imports')
        .where({
          business_unit_id: buId,
          flow_type: 'ESCOPO_CONTRATADO',
          source_system: payload.sourceSystem,
          external_id: payload.externalId,
        })
        .whereIn('status', BLOCKING)
        .whereNull('deleted_at')
        .orderBy('id', 'desc')
        .first();
      if (byExternal) return byExternal;
    }

    return null;
  }

  // ── Write integration log ──────────────────────────────────────────────────────

  static async writeLog(params: {
    businessUnitId?: number;
    sourceSystem?: string;
    correlationId?: string;
    idempotencyKey?: string;
    httpStatus?: number;
    status?: string;
    requestSummary?: string;
    responseSummary?: string;
    errorMessage?: string;
    startedAt: Date;
  }): Promise<void> {
    const requestContext = getRequestContext();
    const finishedAt = new Date();
    const durationMs = finishedAt.getTime() - params.startedAt.getTime();
    await db('integration_logs').insert({
      business_unit_id: params.businessUnitId ?? null,
      flow_type: 'ESCOPO_CONTRATADO',
      source_system: params.sourceSystem ?? null,
      endpoint: '/api/v1/integracoes/escopo-contratado',
      method: 'POST',
      request_id: requestContext?.requestId ?? null,
      correlation_id: params.correlationId ?? null,
      idempotency_key: params.idempotencyKey ?? null,
      http_status: params.httpStatus ?? null,
      status: params.status ?? 'OK',
      request_summary: params.requestSummary ? String(sanitizePayload(params.requestSummary)) : null,
      response_summary: params.responseSummary ? String(sanitizePayload(params.responseSummary)) : null,
      error_message: params.errorMessage ? String(sanitizePayload(params.errorMessage)) : null,
      started_at: params.startedAt,
      finished_at: finishedAt,
      duration_ms: durationMs,
    }).catch(() => {});
  }

  // ── List imports ──────────────────────────────────────────────────────────────

  static async listImports(
    businessUnitId: number,
    params: {
      page?: number;
      pageSize?: number;
      flowType?: string;
      sourceSystem?: string;
      externalId?: string;
      status?: string;
      dataInicio?: string;
      dataFim?: string;
    },
    scope?: OperationalScope | null,
  ): Promise<any> {
    const { page, pageSize, offset } = resolveIntegracaoPagination(params.page, params.pageSize);

    const allowed = restrictedProjectIds(scope);
    if (allowed !== null && allowed.length === 0) {
      return { data: [], total: 0, page, pageSize };
    }

    const query = db('integration_imports as ii')
      .where('ii.business_unit_id', businessUnitId)
      .whereNull('ii.deleted_at');

    if (allowed !== null) this.applyImportProjectScope(query, allowed);

    if (params.flowType) query.where('ii.flow_type', params.flowType);
    if (params.sourceSystem) query.where('ii.source_system', 'like', `%${params.sourceSystem}%`);
    if (params.externalId) query.where('ii.external_id', 'like', `%${params.externalId}%`);
    if (params.status) query.where('ii.status', params.status);
    if (params.dataInicio) query.where('ii.received_at', '>=', params.dataInicio);
    if (params.dataFim) query.where('ii.received_at', '<=', params.dataFim + ' 23:59:59');

    const totalRes = await query.clone().count('ii.id as count').first();
    const total = totalRes ? Number(totalRes.count) : 0;

    const data = await query
      .select([
        'ii.id', 'ii.flow_type', 'ii.source_system', 'ii.external_id',
        'ii.correlation_id', 'ii.status', 'ii.description',
        'ii.total_items', 'ii.processed_items', 'ii.failed_items',
        'ii.requested_by', 'ii.received_at', 'ii.processed_at', 'ii.created_at',
        db.raw('(SELECT COUNT(*) FROM ativos WHERE integration_import_id = ii.id AND deleted_at IS NULL) as total_ativos_criados'),
        db.raw('(SELECT COUNT(*) FROM base_instalada_ciclos WHERE integration_import_id = ii.id AND deleted_at IS NULL) as total_ciclos_criados'),
      ])
      .orderBy('ii.id', 'desc')
      .limit(pageSize)
      .offset(offset);

    return { data, total, page, pageSize };
  }

  // ── Escopo por projeto (acesso restrito) ──────────────────────────────────────

  /**
   * Importação visível ao acesso restrito: nenhum item dela pertence a projeto fora
   * dos liberados (itens sem projeto — rejeitados na validação — não restringem).
   * Mesma regra das outras listas: projeto liberado ou sem projeto. Antes o acesso
   * restrito via as importações de todos os projetos da BU.
   */
  private static applyImportProjectScope(query: any, allowedProjectIds: number[], importIdColumn = 'ii.id'): void {
    query.whereNotExists(function itemForaDoEscopo(this: any) {
      this.select(db.raw('1'))
        .from('escopo_contratado_itens as esc')
        .whereRaw('esc.integration_import_id = ??', [importIdColumn])
        .whereNull('esc.deleted_at')
        .whereNotNull('esc.projeto_id')
        .whereNotIn('esc.projeto_id', allowedProjectIds);
    });
  }

  /** Detalhe/diagnóstico: 403 se a importação tem item de projeto não liberado (como o detalhe do contrato e do ciclo). */
  private static async assertImportVisible(businessUnitId: number, importId: number, scope?: OperationalScope | null): Promise<void> {
    const allowed = restrictedProjectIds(scope);
    if (allowed === null) return;
    if (allowed.length === 0) throw buildAppError(IMPORT_ACCESS_DENIED, 403);
    const outside = await db('escopo_contratado_itens')
      .where({ integration_import_id: importId, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .whereNotNull('projeto_id')
      .whereNotIn('projeto_id', allowed)
      .first('id');
    if (outside) throw buildAppError(IMPORT_ACCESS_DENIED, 403);
  }

  // ── Get import by id ──────────────────────────────────────────────────────────

  static async getImport(businessUnitId: number, importId: number, scope?: OperationalScope | null): Promise<any> {
    const record = await db('integration_imports as ii')
      .where({ 'ii.id': importId, 'ii.business_unit_id': businessUnitId })
      .whereNull('ii.deleted_at')
      .select([
        'ii.id', 'ii.flow_type', 'ii.source_system', 'ii.external_id',
        'ii.correlation_id', 'ii.idempotency_key', 'ii.status', 'ii.description',
        'ii.total_items', 'ii.processed_items', 'ii.failed_items',
        'ii.requested_by', 'ii.received_at', 'ii.processed_at', 'ii.created_at',
      ])
      .first();

    if (!record) throw buildAppError(IMPORT_NOT_FOUND, 404);
    await this.assertImportVisible(businessUnitId, importId, scope);
    return record;
  }

  // ── List escopo itens ─────────────────────────────────────────────────────────

  static async listEscopoItens(
    businessUnitId: number,
    params: {
      page?: number;
      pageSize?: number;
      importId?: number;
      clienteId?: number;
      projetoId?: number;
      contratoId?: number;
      localidadeId?: number;
      modeloAtivoId?: number;
      status?: string;
      search?: string;
    },
    scope?: OperationalScope | null,
  ): Promise<any> {
    const { page, pageSize, offset } = resolveIntegracaoPagination(params.page, params.pageSize);

    const allowed = restrictedProjectIds(scope);
    if (allowed !== null && allowed.length === 0) {
      return { data: [], total: 0, page, pageSize };
    }

    const query = db('escopo_contratado_itens as ei')
      .leftJoin('clientes as cli', 'ei.cliente_id', 'cli.id')
      .leftJoin('projetos as proj', 'ei.projeto_id', 'proj.id')
      .leftJoin('contratos as con', 'ei.contrato_id', 'con.id')
      .leftJoin('localidades as loc', 'ei.localidade_id', 'loc.id')
      .leftJoin('modelos_ativo as mod', 'ei.modelo_ativo_id', 'mod.id')
      .leftJoin('fabricantes as fab', 'ei.fabricante_id', 'fab.id')
      .leftJoin('tipos_ativo as ta', 'ei.tipo_ativo_id', 'ta.id')
      .leftJoin('tecnologias as tec', 'ei.tecnologia_id', 'tec.id')
      .where('ei.business_unit_id', businessUnitId)
      .whereNull('ei.deleted_at');

    if (allowed !== null) {
      // Projeto liberado, ou item sem projeto (rejeitado) de importação visível.
      const service = this;
      query.where(function itemNoEscopo(this: any) {
        this.whereIn('ei.projeto_id', allowed)
          .orWhere(function itemSemProjeto(this: any) {
            this.whereNull('ei.projeto_id');
            service.applyImportProjectScope(this, allowed, 'ei.integration_import_id');
          });
      });
    }

    if (params.importId) query.where('ei.integration_import_id', params.importId);
    if (params.clienteId) query.where('ei.cliente_id', params.clienteId);
    if (params.projetoId) query.where('ei.projeto_id', params.projetoId);
    if (params.contratoId) query.where('ei.contrato_id', params.contratoId);
    if (params.localidadeId) query.where('ei.localidade_id', params.localidadeId);
    if (params.modeloAtivoId) query.where('ei.modelo_ativo_id', params.modeloAtivoId);
    if (params.status) query.where('ei.status', params.status);
    if (params.search) {
      query.andWhere((b: any) => {
        b.where('mod.nome', 'like', `%${params.search}%`)
          .orWhere('cli.razao_social', 'like', `%${params.search}%`)
          .orWhere('proj.nome_projeto', 'like', `%${params.search}%`)
          .orWhere('ei.external_item_id', 'like', `%${params.search}%`)
          .orWhere('ei.part_number', 'like', `%${params.search}%`);
      });
    }

    const totalRes = await query.clone().count('ei.id as count').first();
    const total = totalRes ? Number(totalRes.count) : 0;

    const data = await query
      .select([
        'ei.id', 'ei.integration_import_id', 'ei.external_item_id',
        'ei.cliente_id', 'ei.projeto_id', 'ei.contrato_id', 'ei.localidade_id',
        'ei.modelo_ativo_id', 'ei.fabricante_id', 'ei.tipo_ativo_id', 'ei.tecnologia_id',
        'ei.part_number', 'ei.codigo_terceiros_modelo',
        'ei.quantidade_contratada', 'ei.quantidade_implantada', 'ei.quantidade_pendente',
        'ei.status', 'ei.observacao', 'ei.error_message', 'ei.created_at',
        'cli.razao_social as cliente_nome',
        'proj.nome_projeto', 'proj.codigo_projeto',
        'con.numero_contrato',
        'loc.nome as localidade_nome', 'loc.cidade', 'loc.estado',
        'mod.nome as modelo_nome', 'mod.part_number as modelo_part_number',
        'fab.nome as fabricante_nome',
        'ta.nome as tipo_ativo_nome',
        'tec.nome as tecnologia_nome',
        db.raw('(SELECT COUNT(*) FROM ativos WHERE escopo_contratado_item_id = ei.id AND deleted_at IS NULL) as ativos_count'),
        db.raw('(SELECT COUNT(*) FROM base_instalada_ciclos WHERE escopo_contratado_item_id = ei.id AND deleted_at IS NULL) as ciclos_count'),
      ])
      .orderBy('ei.id', 'desc')
      .limit(pageSize)
      .offset(offset);

    return { data, total, page, pageSize };
  }

  // ── Diagnóstico de importação ─────────────────────────────────────────────────

  static async getDiagnostico(businessUnitId: number, importId: number, scope?: OperationalScope | null): Promise<any> {
    const record = await db('integration_imports as ii')
      .where({ 'ii.id': importId, 'ii.business_unit_id': businessUnitId })
      .whereNull('ii.deleted_at')
      .select(['ii.id', 'ii.flow_type', 'ii.source_system', 'ii.external_id', 'ii.status',
        'ii.total_items', 'ii.processed_items', 'ii.failed_items', 'ii.received_at', 'ii.processed_at',
        'ii.requested_by'])
      .first();

    if (!record) throw buildAppError(IMPORT_NOT_FOUND, 404);
    await this.assertImportVisible(businessUnitId, importId, scope);

    const itens = await db('escopo_contratado_itens as ei')
      .leftJoin('clientes as cli', 'ei.cliente_id', 'cli.id')
      .leftJoin('projetos as proj', 'ei.projeto_id', 'proj.id')
      .leftJoin('localidades as loc', 'ei.localidade_id', 'loc.id')
      .leftJoin('modelos_ativo as mod', 'ei.modelo_ativo_id', 'mod.id')
      .where({ 'ei.integration_import_id': importId, 'ei.business_unit_id': businessUnitId })
      .whereNull('ei.deleted_at')
      .select([
        'ei.id', 'ei.external_item_id', 'ei.status', 'ei.error_message',
        'ei.cliente_id', 'ei.projeto_id', 'ei.contrato_id', 'ei.localidade_id', 'ei.modelo_ativo_id',
        'ei.quantidade_contratada', 'ei.quantidade_implantada', 'ei.quantidade_pendente',
        'cli.razao_social as cliente_nome',
        'proj.nome_projeto',
        'loc.nome as localidade_nome',
        'mod.nome as modelo_nome',
        db.raw('(SELECT COUNT(*) FROM ativos WHERE escopo_contratado_item_id = ei.id AND deleted_at IS NULL) as ativos_count'),
        db.raw('(SELECT COUNT(*) FROM base_instalada_ciclos WHERE escopo_contratado_item_id = ei.id AND deleted_at IS NULL) as ciclos_count'),
        db.raw('(SELECT COUNT(*) FROM base_instalada_ciclos WHERE escopo_contratado_item_id = ei.id AND deleted_at IS NULL AND cliente_id IS NULL) as ciclos_sem_cliente'),
        db.raw('(SELECT COUNT(*) FROM base_instalada_ciclos WHERE escopo_contratado_item_id = ei.id AND deleted_at IS NULL AND localidade_id IS NULL) as ciclos_sem_localidade'),
      ])
      .orderBy('ei.id', 'asc');

    const totalAtivos = itens.reduce((s: number, i: any) => s + Number(i.ativos_count ?? 0), 0);
    const totalCiclos = itens.reduce((s: number, i: any) => s + Number(i.ciclos_count ?? 0), 0);
    const itensSemAtivos = itens.filter((i: any) => i.status !== 'ERRO' && Number(i.ativos_count ?? 0) < Number(i.quantidade_contratada ?? 0));
    const itensSemLocalidade = itens.filter((i: any) => !i.localidade_id);
    const itensSemCliente = itens.filter((i: any) => !i.cliente_id);
    const ciclosSemFk = itens.reduce((s: number, i: any) => s + Number(i.ciclos_sem_cliente ?? 0) + Number(i.ciclos_sem_localidade ?? 0), 0);

    const alertas: any[] = [
      ...itensSemAtivos.map((i: any) => ({ tipo: 'ATIVOS_FALTANDO', itemId: i.id, externalItemId: i.external_item_id, detalhe: `Contratado: ${i.quantidade_contratada}, Criados: ${i.ativos_count}` })),
      ...itensSemCliente.map((i: any) => ({ tipo: 'CLIENTE_NAO_RESOLVIDO', itemId: i.id, externalItemId: i.external_item_id, detalhe: 'cliente_id é nulo' })),
      ...itensSemLocalidade.map((i: any) => ({ tipo: 'LOCALIDADE_NAO_RESOLVIDA', itemId: i.id, externalItemId: i.external_item_id, detalhe: 'localidade_id é nulo' })),
    ];

    // Check visibility for requesting user (PROJECT_RESTRICTED scope)
    const requestedBy = record.requested_by;
    if (requestedBy) {
      const restrictedEntries = await db('user_project_access')
        .where({ user_id: requestedBy, business_unit_id: businessUnitId, access_type: 'PROJECT_RESTRICTED', ativo: true })
        .whereNull('deleted_at')
        .select('projeto_id')
        .orderBy('projeto_id', 'asc');

      if (Array.isArray(restrictedEntries) && restrictedEntries.length > 0) {
        const allowedProjectIds = new Set(restrictedEntries.map((e: any) => Number(e.projeto_id)));
        const importProjectIds = [...new Set(
          (itens as any[]).filter((i: any) => i.projeto_id).map((i: any) => Number(i.projeto_id)),
        )];
        for (const projetoId of importProjectIds) {
          if (!allowedProjectIds.has(projetoId)) {
            alertas.push({
              tipo: 'PROJETO_INACESSIVEL_AO_SOLICITANTE',
              projetoId,
              detalhe: `Projeto ID ${projetoId} não está na lista de acesso do usuário solicitante (PROJECT_RESTRICTED). Os dados desta importação não aparecem nas telas de Base Instalada, Localidades e Contratos para este usuário. Use o endpoint de reparo para conceder acesso.`,
            });
          }
        }
      }
    }

    return {
      importacao: record,
      kpis: {
        totalAtivos,
        totalCiclos,
        itensSemAtivos: itensSemAtivos.length,
        itensSemLocalidade: itensSemLocalidade.length,
        itensSemCliente: itensSemCliente.length,
        ciclosSemFkPopulada: ciclosSemFk,
      },
      alertas,
      itens,
    };
  }

  // ── Reparo de importação ──────────────────────────────────────────────────────

  static async repararImportacao(
    businessUnitId: number,
    importId: number,
    actorId: number,
    ip: string,
    ua: string,
    scope?: OperationalScope | null,
  ): Promise<any> {
    const record = await db('integration_imports as ii')
      .where({ 'ii.id': importId, 'ii.business_unit_id': businessUnitId })
      .whereNull('ii.deleted_at')
      .first();

    if (!record) throw buildAppError(IMPORT_NOT_FOUND, 404);

    // Mesmo escopo por projeto do detalhe/diagnóstico: acesso restrito não repara
    // importação com itens de projetos que não vê.
    await this.assertImportVisible(businessUnitId, importId, scope);

    // Only allow repair on imports with errors
    if (record.status === 'IGNORADO_POR_IDEMPOTENCIA') {
      throw buildAppError('Importações ignoradas por idempotência não podem ser reparadas.', 400);
    }

    const itens = await db('escopo_contratado_itens')
      .where({ integration_import_id: importId, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .select('*');

    let reparados = 0;
    const erros: string[] = [];

    for (const item of itens) {
      if (!item.cliente_id || !item.projeto_id || !item.localidade_id || !item.modelo_ativo_id) continue;

      const ativosCount = await db('ativos')
        .where({ escopo_contratado_item_id: item.id, business_unit_id: businessUnitId })
        .whereNull('deleted_at')
        .count('id as c')
        .first();

      const existingCount = Number((ativosCount as any)?.c ?? 0);
      const target = Number(item.quantidade_contratada ?? 0);

      if (existingCount >= target) continue;

      try {
        await db.transaction(async (trx: any) => {
          // Modelo da BU da importação (antes: qualquer BU, até excluído).
          const modelo = await trx('modelos_ativo')
            .where({ id: item.modelo_ativo_id, business_unit_id: businessUnitId })
            .whereNull('deleted_at')
            .first();
          if (!modelo) throw buildAppError(`Modelo ${item.modelo_ativo_id} não encontrado`, 400);

          let created = 0;
          for (let seq = existingCount + 1; seq <= target; seq++) {
            const seqLabel = `${String(seq).padStart(3, '0')}/${String(target).padStart(3, '0')}`;
            const descricao = `Ativo pendente - ${modelo.nome} - reparo - ${seqLabel}`;
            const [ativoId] = await trx('ativos').insert({
              business_unit_id: businessUnitId,
              descricao,
              numero_serie: null,
              modelo_id: item.modelo_ativo_id,
              fabricante_id: item.fabricante_id ?? null,
              tipo_ativo_id: item.tipo_ativo_id ?? null,
              tecnologia_id: item.tecnologia_id ?? null,
              status: 'ATIVO',
              escopo_contratado_item_id: item.id,
              integration_import_id: importId,
              origem_integracao: 'ESCOPO_CONTRATADO',
            });

            const today = todaySaoPaulo();
            const [cicloId] = await trx('base_instalada_ciclos').insert({
              business_unit_id: businessUnitId,
              ativo_id: ativoId,
              cliente_id: item.cliente_id,
              projeto_id: item.projeto_id,
              contrato_id: item.contrato_id ?? null,
              localidade_id: item.localidade_id,
              ciclo_codigo: `INT-TMP-${randomUUID()}`,
              status: 'PENDENTE',
              situacao: 'ATIVO',
              data_inicio: today,
              monitoramento: false,
              observacao: `Criado por reparo. ImportId: ${importId}.`,
              escopo_contratado_item_id: item.id,
              integration_import_id: importId,
              origem_integracao: 'ESCOPO_CONTRATADO',
            });

            const cicloCodigo = `BI-${cicloCodigoYear()}-${String(cicloId).padStart(6, '0')}`;
            await trx('base_instalada_ciclos').where({ id: cicloId }).update({ ciclo_codigo: cicloCodigo });

            // Trilha e eventos pela transação do reparo, como no recebimento (antes o
            // reparo não gravava os eventos *.criado_pendente_por_integracao).
            await AuditService.logWith(trx, { actorUserId: actorId, action: 'criacao_ativo_integracao', entity: 'ativos', recordId: ativoId, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { descricao, reparo: true } });
            await AuditService.logWith(trx, { actorUserId: actorId, action: 'criacao_ciclo_integracao', entity: 'base_instalada_ciclos', recordId: cicloId, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { status: 'PENDENTE', reparo: true } });

            const ativoSnapshot = await EntitySnapshotService.getAtivoSnapshot(ativoId, trx);
            await DomainEventService.recordEvent({
              eventType: 'ativo.criado_pendente_por_integracao',
              aggregateType: 'ativo',
              aggregateId: ativoId,
              businessUnitId,
              actorUserId: actorId,
              source: 'API',
              payload: { ...ativoSnapshot, escopoItemId: item.id, importId, seq, total: target, reparo: true },
            }, trx);

            const cicloSnapshot = await EntitySnapshotService.getCicloSnapshot(cicloId, trx);
            await DomainEventService.recordEvent({
              eventType: 'ciclo.criado_pendente_por_integracao',
              aggregateType: 'ciclo',
              aggregateId: cicloId,
              businessUnitId,
              actorUserId: actorId,
              source: 'API',
              payload: { ...cicloSnapshot, escopoItemId: item.id, importId, reparo: true },
            }, trx);
            created++;
          }

          if (created > 0) {
            await DomainEventService.recordEvent({
              eventType: 'integracao.escopo_contratado_ciclos_pendentes_criados',
              aggregateType: 'escopo_item',
              aggregateId: item.id,
              businessUnitId,
              actorUserId: actorId,
              source: 'API',
              payload: {
                importId, itemId: item.id, clienteId: item.cliente_id, projetoId: item.projeto_id,
                localidadeId: item.localidade_id, modeloAtivoId: item.modelo_ativo_id,
                ciclosCreated: created, ativosCreated: created, reparo: true,
              },
            }, trx);
          }

          await trx('escopo_contratado_itens').where({ id: item.id }).update({
            status: 'VALIDADO',
            error_message: null,
            quantidade_pendente: target,
            updated_at: new Date(),
          });
        });
        reparados++;
      } catch (err: any) {
        erros.push(`Item ${item.external_item_id ?? item.id}: ${itemFailureMessage(err, REPARO_ITEM_UNEXPECTED_ERROR)}`);
      }
    }

    if (reparados > 0) {
      const allItems = await db('escopo_contratado_itens')
        .where({ integration_import_id: importId, business_unit_id: businessUnitId })
        .whereNull('deleted_at')
        .select(['id', 'status']);

      const stillFailed = Array.isArray(allItems) ? allItems.filter((i: any) => i.status === 'ERRO').length : 0;
      const newStatus = stillFailed === 0 ? 'PROCESSADO' : 'PROCESSADO_COM_ERROS';
      await db('integration_imports').where({ id: importId }).update({ status: newStatus, updated_at: new Date() });
    }

    // Grant project access for PROJECT_RESTRICTED requesting user
    let accessGranted = 0;
    const requestedBy = record.requested_by;
    if (requestedBy) {
      const restrictedEntries = await db('user_project_access')
        .where({ user_id: requestedBy, business_unit_id: businessUnitId, access_type: 'PROJECT_RESTRICTED', ativo: true })
        .whereNull('deleted_at')
        .select('projeto_id')
        .orderBy('projeto_id', 'asc');

      if (Array.isArray(restrictedEntries) && restrictedEntries.length > 0) {
        const alreadyAllowed = new Set(restrictedEntries.map((e: any) => Number(e.projeto_id)));

        const itemProjectRows = await db('escopo_contratado_itens')
          .where({ integration_import_id: importId, business_unit_id: businessUnitId })
          .whereNull('deleted_at')
          .whereNotNull('projeto_id')
          .distinct('projeto_id');

        for (const row of (Array.isArray(itemProjectRows) ? itemProjectRows : [])) {
          const projetoId = Number(row.projeto_id);
          if (!alreadyAllowed.has(projetoId)) {
            const existing = await db('user_project_access')
              .where({ user_id: requestedBy, business_unit_id: businessUnitId, projeto_id: projetoId, access_type: 'PROJECT_RESTRICTED' })
              .whereNull('deleted_at')
              .andWhere('ativo', true)
              .first();
            if (!existing) {
              await db('user_project_access').insert({
                user_id: requestedBy, business_unit_id: businessUnitId, projeto_id: projetoId,
                access_type: 'PROJECT_RESTRICTED', ativo: true,
              });
              AuditService.log({ actorUserId: actorId, action: 'grant_project_access_reparo', entity: 'user_project_access', recordId: projetoId, result: 'SUCCESS', ipAddress: ip, userAgent: ua, newValues: { user_id: requestedBy, business_unit_id: businessUnitId, projeto_id: projetoId } }).catch(() => {});
              accessGranted++;
            }
          }
        }
      }
    }

    return { importId, reparados, accessGranted, erros };
  }
}
