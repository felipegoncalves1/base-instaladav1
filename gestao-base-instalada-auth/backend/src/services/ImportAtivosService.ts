import ExcelJS from 'exceljs';
import db from '../config/db';
import { AtivosService } from './AtivosService';
import { AuditService } from './AuditService';

// ─── Importação de ativos por planilha, com prévia classificada ───────────────
// Cada linha vira: NOVA (não existe), SEM_ALTERACAO, SUBSTITUICAO (existe e algum
// campo muda — mostra de → para) ou INCONSISTENTE (com os motivos). A gravação
// reclassifica no servidor e aplica só as válidas, pelo MESMO serviço do cadastro
// (regras, unicidade e auditoria). Célula vazia = mantém o valor atual.

export const IMPORT_MAX_ROWS = 5000;
export const IMPORT_MAX_BYTES = 5 * 1024 * 1024;

export type Classificacao = 'NOVA' | 'SEM_ALTERACAO' | 'SUBSTITUICAO' | 'INCONSISTENTE';

export interface Mudanca { campo: string; de: string | null; para: string | null }

export interface LinhaImportacao {
  linha: number;
  classificacao: Classificacao;
  ativoId: number | null;
  /** Modelo resolvido na prévia; a gravação usa exatamente este. */
  modeloId: number | null;
  identificacao: string;
  dados: Record<string, string>;
  mudancas: Mudanca[];
  motivos: string[];
}

export interface PreviaImportacao {
  arquivo: string;
  total: number;
  contagem: Record<Classificacao, number>;
  linhas: LinhaImportacao[];
}

export class ImportError extends Error {
  constructor(message: string, public readonly status = 400) {
    super(message);
  }
}

/** Colunas aceitas (cabeçalho sem acento/caixa/espaço). */
const COLUMNS: Record<string, string[]> = {
  descricao: ['descricao'],
  modelo: ['modelo', 'codigomodelo', 'modelocodigo'],
  numero_serie: ['numerodeserie', 'numeroserie', 'serie', 'serial', 'sn'],
  numero_serie_logico: ['numerodeserielogico', 'numeroserielogico', 'serielogica', 'snl'],
  patrimonio: ['patrimonio'],
  codigo_terceiros: ['codigodeterceiros', 'codigoterceiros'],
  status: ['situacao', 'status'],
};

export const CAMPO_LABEL: Record<string, string> = {
  descricao: 'Descrição', modelo: 'Modelo', numero_serie: 'Número de série', numero_serie_logico: 'Número de série lógico',
  patrimonio: 'Patrimônio', codigo_terceiros: 'Código de terceiros', status: 'Situação',
};

const STATUS: Record<string, string> = {
  ativo: 'ATIVO', baixado: 'BAIXADO', inativo: 'INATIVO', emmanutencao: 'EM_MANUTENCAO', descartado: 'DESCARTADO',
};
const STATUS_LABEL: Record<string, string> = {
  ATIVO: 'Ativo', BAIXADO: 'Baixado', INATIVO: 'Inativo', EM_MANUTENCAO: 'Em manutenção', DESCARTADO: 'Descartado',
};

export const normalizeKey = (v: unknown) =>
  String(v ?? '').normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase().replace(/[^a-z0-9]/g, '');

function cellText(value: ExcelJS.CellValue): string {
  if (value === null || value === undefined) return '';
  if (typeof value === 'object') {
    const v = value as any;
    if (v.richText) return v.richText.map((t: any) => t.text).join('').trim();
    if (v.text !== undefined) return String(v.text).trim();
    if (v.result !== undefined) return String(v.result).trim();
    if (value instanceof Date) return value.toISOString().slice(0, 10);
  }
  return String(value).trim();
}

/**
 * CSV lido como TEXTO, célula a célula (aspas e "" escapadas). O leitor do
 * exceljs convertia o que parecia número/data: "000123" virava "123" (zero à
 * esquerda perdido em número de série e patrimônio) e "   " virava "0".
 */
export function parseCsv(text: string, delimiter: string): string[][] {
  const rows: string[][] = [];
  let row: string[] = [];
  let field = '';
  let inQuotes = false;
  for (let i = 0; i < text.length; i++) {
    const ch = text[i];
    if (inQuotes) {
      if (ch === '"') {
        if (text[i + 1] === '"') { field += '"'; i++; } else inQuotes = false;
      } else field += ch;
    } else if (ch === '"' && field === '') {
      inQuotes = true;
    } else if (ch === delimiter) {
      row.push(field); field = '';
    } else if (ch === '\n' || ch === '\r') {
      if (ch === '\r' && text[i + 1] === '\n') i++;
      row.push(field); rows.push(row); row = []; field = '';
    } else {
      field += ch;
    }
  }
  if (field !== '' || row.length > 0) { row.push(field); rows.push(row); }
  return rows;
}

function readCsv(buffer: Buffer): { headers: string[]; rows: { linha: number; values: Record<string, string> }[] } {
  const text = buffer.toString('utf8').replace(/^﻿/, '');
  const firstLine = text.split(/\r?\n/)[0] ?? '';
  const delimiter = (firstLine.match(/;/g)?.length ?? 0) > (firstLine.match(/,/g)?.length ?? 0) ? ';' : ',';
  const table = parseCsv(text, delimiter);
  const headers = (table[0] ?? []).map(h => h.trim());
  const rows: { linha: number; values: Record<string, string> }[] = [];
  table.slice(1).forEach((cells, i) => {
    const values: Record<string, string> = {};
    let filled = false;
    headers.forEach((h, col) => {
      if (!h) return;
      const v = (cells[col] ?? '').trim();
      if (v) filled = true;
      values[h] = v;
    });
    if (filled) rows.push({ linha: i + 2, values });
  });
  return { headers: headers.filter(Boolean), rows };
}

/** Lê a 1ª aba (.xlsx) ou o CSV: cabeçalho na linha 1. */
export async function readSheet(buffer: Buffer, fileName: string): Promise<{ headers: string[]; rows: { linha: number; values: Record<string, string> }[] }> {
  if (fileName.toLowerCase().endsWith('.csv')) return readCsv(buffer);
  const wb = new ExcelJS.Workbook();
  try {
    await wb.xlsx.load(buffer as any);
  } catch {
    throw new ImportError('Não foi possível ler o arquivo. Envie uma planilha .xlsx ou .csv válida.');
  }
  const ws = wb.worksheets[0];
  if (!ws) throw new ImportError('A planilha está vazia.');
  const headerRow = ws.getRow(1);
  const headers: string[] = [];
  headerRow.eachCell({ includeEmpty: true }, (cell, col) => { headers[col] = cellText(cell.value); });
  const rows: { linha: number; values: Record<string, string> }[] = [];
  ws.eachRow({ includeEmpty: false }, (row, rowNumber) => {
    if (rowNumber === 1) return;
    const values: Record<string, string> = {};
    let filled = false;
    headers.forEach((h, col) => {
      if (!h) return;
      const text = cellText(row.getCell(col).value);
      if (text) filled = true;
      values[h] = text;
    });
    if (filled) rows.push({ linha: rowNumber, values });
  });
  return { headers: headers.filter(Boolean), rows };
}

/** Cabeçalhos da planilha → campos do cadastro. Faltando Descrição ou Modelo → erro. */
export function mapHeaders(headers: string[]): Record<string, string> {
  const map: Record<string, string> = {};
  for (const header of headers) {
    const key = normalizeKey(header);
    const field = Object.entries(COLUMNS).find(([, aliases]) => aliases.includes(key))?.[0];
    if (field && !map[field]) map[field] = header;
  }
  const faltando = ['descricao', 'modelo'].filter(f => !map[f]);
  if (faltando.length) {
    throw new ImportError(`Colunas obrigatórias ausentes: ${faltando.map(f => CAMPO_LABEL[f]).join(', ')}. Use o modelo da planilha.`);
  }
  return map;
}

interface Modelo { id: number; nome: string; codigo_terceiros: string | null; status: string }
interface AtivoExistente {
  id: number; descricao: string; modelo_id: number | null; numero_serie: string | null; numero_serie_logico: string | null;
  patrimonio: string | null; codigo_terceiros: string | null; status: string;
}

export interface Contexto {
  modelos: Modelo[];
  ativos: AtivoExistente[];
}

const empty = (v: unknown) => v === null || v === undefined || String(v).trim() === '';

/** Classifica as linhas (função pura: o contexto vem do banco). */
export function classificarLinhas(
  rows: { linha: number; values: Record<string, string> }[],
  headerMap: Record<string, string>,
  ctx: Contexto,
): LinhaImportacao[] {
  const modeloPorChave = new Map<string, Modelo>();
  for (const m of ctx.modelos) {
    modeloPorChave.set(normalizeKey(m.nome), m);
    if (m.codigo_terceiros) modeloPorChave.set(normalizeKey(m.codigo_terceiros), m);
  }
  const modeloNome = new Map(ctx.modelos.map(m => [m.id, m.nome]));
  const porSerie = new Map(ctx.ativos.filter(a => a.numero_serie).map(a => [normalizeKey(a.numero_serie), a]));
  const porPatrimonio = new Map(ctx.ativos.filter(a => a.patrimonio).map(a => [normalizeKey(a.patrimonio), a]));
  const porCodigo = new Map(ctx.ativos.filter(a => a.codigo_terceiros).map(a => [normalizeKey(a.codigo_terceiros), a]));

  const get = (values: Record<string, string>, field: string) => (headerMap[field] ? (values[headerMap[field]] ?? '').trim() : '');

  // Repetidos na planilha (mesma série ou patrimônio em mais de uma linha)
  const vistos = new Map<string, number[]>();
  for (const r of rows) {
    for (const field of ['numero_serie', 'patrimonio']) {
      const v = normalizeKey(get(r.values, field));
      if (!v) continue;
      const key = `${field}:${v}`;
      vistos.set(key, [...(vistos.get(key) ?? []), r.linha]);
    }
  }

  return rows.map(r => {
    const dados: Record<string, string> = {};
    for (const field of Object.keys(COLUMNS)) dados[field] = get(r.values, field);
    const motivos: string[] = [];

    if (!dados.descricao) motivos.push('Descrição é obrigatória.');
    const modelo = dados.modelo ? modeloPorChave.get(normalizeKey(dados.modelo)) : undefined;
    if (!dados.modelo) motivos.push('Modelo é obrigatório.');
    else if (!modelo) motivos.push(`Modelo "${dados.modelo}" não encontrado no cadastro.`);
    else if (modelo.status !== 'ATIVO') motivos.push(`Modelo "${dados.modelo}" está inativo.`);

    let status: string | undefined;
    if (dados.status) {
      status = STATUS[normalizeKey(dados.status)] ?? (Object.values(STATUS).includes(dados.status.toUpperCase()) ? dados.status.toUpperCase() : undefined);
      if (!status) motivos.push(`Situação "${dados.status}" inválida. Use: ${Object.values(STATUS_LABEL).join(', ')}.`);
    }

    const identificacao = dados.numero_serie || dados.patrimonio || dados.codigo_terceiros;
    if (!identificacao) motivos.push('Informe número de série, patrimônio ou código de terceiros para identificar o ativo.');

    for (const field of ['numero_serie', 'patrimonio']) {
      const v = normalizeKey(dados[field]);
      const linhas = v ? vistos.get(`${field}:${v}`) ?? [] : [];
      if (linhas.length > 1) motivos.push(`${CAMPO_LABEL[field]} repetido na planilha (linhas ${linhas.join(', ')}).`);
    }

    const candidatos = [
      dados.numero_serie ? porSerie.get(normalizeKey(dados.numero_serie)) : undefined,
      dados.patrimonio ? porPatrimonio.get(normalizeKey(dados.patrimonio)) : undefined,
      dados.codigo_terceiros ? porCodigo.get(normalizeKey(dados.codigo_terceiros)) : undefined,
    ].filter((a): a is AtivoExistente => Boolean(a));
    const ids = [...new Set(candidatos.map(a => a.id))];
    if (ids.length > 1) motivos.push('Número de série, patrimônio e código de terceiros pertencem a ativos diferentes já cadastrados.');

    const base = { linha: r.linha, identificacao: identificacao || '—', dados, modeloId: modelo?.id ?? null };
    if (motivos.length) return { ...base, classificacao: 'INCONSISTENTE' as const, ativoId: null, mudancas: [], motivos };

    const existente = candidatos[0];
    if (!existente) return { ...base, classificacao: 'NOVA' as const, ativoId: null, mudancas: [], motivos };

    const mudancas: Mudanca[] = [];
    const compara = (campo: string, atual: unknown, novo: unknown, exibe = (v: unknown) => (empty(v) ? null : String(v))) => {
      if (empty(novo)) return; // vazio na planilha = mantém
      if (normalizeKey(atual) !== normalizeKey(novo)) mudancas.push({ campo, de: exibe(atual), para: exibe(novo) });
    };
    compara('descricao', existente.descricao, dados.descricao);
    if (modelo && modelo.id !== existente.modelo_id) {
      mudancas.push({ campo: 'modelo', de: existente.modelo_id ? modeloNome.get(existente.modelo_id) ?? null : null, para: modelo.nome });
    }
    compara('numero_serie', existente.numero_serie, dados.numero_serie);
    compara('numero_serie_logico', existente.numero_serie_logico, dados.numero_serie_logico);
    compara('patrimonio', existente.patrimonio, dados.patrimonio);
    compara('codigo_terceiros', existente.codigo_terceiros, dados.codigo_terceiros);
    if (status && status !== existente.status) mudancas.push({ campo: 'status', de: STATUS_LABEL[existente.status] ?? existente.status, para: STATUS_LABEL[status] });

    return {
      ...base,
      classificacao: mudancas.length ? 'SUBSTITUICAO' as const : 'SEM_ALTERACAO' as const,
      ativoId: existente.id,
      mudancas,
      motivos,
    };
  });
}

async function carregarContexto(businessUnitId: number, rows: { values: Record<string, string> }[], headerMap: Record<string, string>): Promise<Contexto> {
  const valores = (field: string) =>
    [...new Set(rows.map(r => (headerMap[field] ? (r.values[headerMap[field]] ?? '').trim() : '')).filter(Boolean))];
  const series = valores('numero_serie');
  const patrimonios = valores('patrimonio');
  const codigos = valores('codigo_terceiros');
  const modelos = await db('modelos_ativo').where({ business_unit_id: businessUnitId }).whereNull('deleted_at')
    .select('id', 'nome', 'codigo_terceiros', 'status');
  const ativos = series.length || patrimonios.length || codigos.length
    ? await db('ativos')
      .where({ business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .andWhere(q => {
        if (series.length) q.orWhereIn('numero_serie', series);
        if (patrimonios.length) q.orWhereIn('patrimonio', patrimonios);
        if (codigos.length) q.orWhereIn('codigo_terceiros', codigos);
      })
      .select('id', 'descricao', 'modelo_id', 'numero_serie', 'numero_serie_logico', 'patrimonio', 'codigo_terceiros', 'status')
    : [];
  return { modelos, ativos };
}

export class ImportAtivosService {
  static async previa(businessUnitId: number, buffer: Buffer, fileName: string): Promise<PreviaImportacao> {
    const { headers, rows } = await readSheet(buffer, fileName);
    if (rows.length === 0) throw new ImportError('A planilha não tem linhas preenchidas abaixo do cabeçalho.');
    if (rows.length > IMPORT_MAX_ROWS) throw new ImportError(`A planilha tem ${rows.length} linhas; o limite é ${IMPORT_MAX_ROWS}. Divida o arquivo.`);
    const headerMap = mapHeaders(headers);
    const ctx = await carregarContexto(businessUnitId, rows, headerMap);
    const linhas = classificarLinhas(rows, headerMap, ctx);
    const contagem = { NOVA: 0, SEM_ALTERACAO: 0, SUBSTITUICAO: 0, INCONSISTENTE: 0 } as Record<Classificacao, number>;
    linhas.forEach(l => { contagem[l.classificacao]++; });
    return { arquivo: fileName, total: linhas.length, contagem, linhas };
  }

  /** Reclassifica e aplica só as válidas (novas e substituições). */
  static async importar(
    businessUnitId: number, buffer: Buffer, fileName: string, actorId: number, justificativa: string | undefined,
    ip?: string, ua?: string,
  ): Promise<{ criados: number; atualizados: number; ignorados: number; falhas: { linha: number; motivo: string }[] }> {
    const previa = await this.previa(businessUnitId, buffer, fileName);
    if (previa.contagem.SUBSTITUICAO > 0 && !justificativa?.trim()) {
      throw new ImportError('Informe a justificativa das substituições.');
    }
    const statusDe = (texto: string) => (texto ? STATUS[normalizeKey(texto)] ?? texto.toUpperCase() : undefined);

    const result = { criados: 0, atualizados: 0, ignorados: 0, falhas: [] as { linha: number; motivo: string }[] };
    for (const l of previa.linhas) {
      try {
        if (l.classificacao === 'NOVA') {
          await AtivosService.createAtivo(businessUnitId, {
            descricao: l.dados.descricao,
            modelo_id: Number(l.modeloId),
            numero_serie: l.dados.numero_serie || undefined,
            numero_serie_logico: l.dados.numero_serie_logico || undefined,
            patrimonio: l.dados.patrimonio || undefined,
            codigo_terceiros: l.dados.codigo_terceiros || undefined,
            status: statusDe(l.dados.status) ?? 'ATIVO',
          }, actorId, ip, ua);
          result.criados++;
        } else if (l.classificacao === 'SUBSTITUICAO' && l.ativoId) {
          const update: Record<string, unknown> = {};
          for (const m of l.mudancas) {
            if (m.campo === 'modelo') update.modelo_id = Number(l.modeloId);
            else if (m.campo === 'status') update.status = statusDe(l.dados.status);
            else update[m.campo] = l.dados[m.campo];
          }
          await AtivosService.updateAtivo(l.ativoId, businessUnitId, update, actorId, ip, ua);
          result.atualizados++;
        } else {
          result.ignorados++;
        }
      } catch (err: any) {
        const negocio = Number.isInteger(Number(err?.status)) && Number(err.status) < 500 && err?.message;
        result.falhas.push({ linha: l.linha, motivo: negocio ? String(err.message) : 'Falha ao gravar a linha.' });
      }
    }

    await AuditService.log({
      actorUserId: actorId,
      businessUnitId,
      action: 'importacao_ativos',
      entity: 'ativos',
      result: result.falhas.length && !result.criados && !result.atualizados ? 'ERROR' : 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { arquivo: fileName, ...result, falhas: result.falhas.length, justificativa: justificativa?.trim() || null },
    });
    return result;
  }
}
