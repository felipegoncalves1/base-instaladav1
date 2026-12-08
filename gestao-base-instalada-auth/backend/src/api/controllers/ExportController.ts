import { Response } from 'express';
import { sendError, sendServiceError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { AtivosService } from '../../services/AtivosService';
import { ClientesService } from '../../services/ClientesService';
import { ContratosService } from '../../services/ContratosService';
import { ProjetosService } from '../../services/ProjetosService';
import { BaseInstaladaService } from '../../services/BaseInstaladaService';
import {
  buildWorkbook, cnpjText, collectAll, exportFileName, ExportError, label, type ExportColumn,
} from '../../services/ExportService';

// ─── GET /v1/<lista>/export — mesma consulta da listagem, em .xlsx ────────────

const int = (v: unknown) => (v !== undefined && v !== '' && Number.isFinite(Number(v)) ? Number(v) : undefined);
const str = (v: unknown) => (typeof v === 'string' && v !== '' ? v : undefined);

async function send<T>(res: Response, base: string, sheet: string, columns: ExportColumn<T>[], rows: T[]): Promise<void> {
  const buffer = await buildWorkbook(sheet, columns, rows);
  const file = exportFileName(base);
  res.setHeader('Content-Type', 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet');
  res.setHeader('Content-Disposition', `attachment; filename="${file}"; filename*=UTF-8''${encodeURIComponent(file)}`);
  res.setHeader('Content-Length', String(buffer.length));
  res.setHeader('Cache-Control', 'no-store');
  res.status(200).end(buffer);
}

function fail(res: Response, err: unknown, fallback: string): void {
  if (err instanceof ExportError) {
    sendError(res, err.message, null, err.status, err.code);
    return;
  }
  sendServiceError(res, err, fallback);
}

type Row = Record<string, any>;

const ATIVO_COLUMNS: ExportColumn<Row>[] = [
  { header: 'Descrição', value: r => r.descricao, width: 40 },
  { header: 'Modelo', value: r => r.modelo_nome },
  { header: 'Fabricante', value: r => r.fabricante_nome },
  { header: 'Tipo de ativo', value: r => r.tipo_ativo_nome },
  { header: 'Tecnologia', value: r => r.tecnologia_nome },
  { header: 'Número de série', value: r => r.numero_serie },
  { header: 'Número de série lógico', value: r => r.numero_serie_logico },
  { header: 'Patrimônio', value: r => r.patrimonio },
  { header: 'Código de terceiros', value: r => r.codigo_terceiros },
  { header: 'Situação', value: r => label('ativo', r.status) },
  { header: 'Cadastrado em', value: r => r.created_at, kind: 'datetime' },
];

const CLIENTE_COLUMNS: ExportColumn<Row>[] = [
  { header: 'Razão social', value: r => r.razao_social, width: 40 },
  { header: 'Nome fantasia', value: r => r.nome_fantasia },
  { header: 'CNPJ', value: r => cnpjText(r.cnpj), width: 20 },
  { header: 'Endereço', value: r => r.endereco, width: 40 },
  { header: 'Código de terceiros', value: r => r.codigo_terceiros },
  { header: 'Situação', value: r => label('cadastro', r.status) },
];

const CONTRATO_COLUMNS: ExportColumn<Row>[] = [
  { header: 'Número do contrato', value: r => r.numero_contrato, width: 22 },
  { header: 'Tipo', value: r => label('cadastro', r.tipo) },
  { header: 'Projeto', value: r => [r.projeto_codigo, r.projeto_nome].filter(Boolean).join(' - '), width: 36 },
  { header: 'Descrição', value: r => r.descricao, width: 36 },
  { header: 'Início', value: r => r.data_inicio, kind: 'date' },
  { header: 'Fim', value: r => r.data_fim, kind: 'date' },
  { header: 'Situação', value: r => label('contrato', r.status) },
];

const PROJETO_COLUMNS: ExportColumn<Row>[] = [
  { header: 'Código do projeto', value: r => r.codigo_projeto },
  { header: 'Nome do projeto', value: r => r.nome_projeto, width: 40 },
  { header: 'Segmento', value: r => r.segmento },
  { header: 'Início', value: r => r.data_inicio, kind: 'date' },
  { header: 'Fim', value: r => r.data_fim, kind: 'date' },
  { header: 'Situação', value: r => label('projeto', r.status) },
];

const CICLO_COLUMNS: ExportColumn<Row>[] = [
  { header: 'Ciclo', value: r => r.ciclo_codigo, width: 18 },
  { header: 'Status', value: r => label('ciclo', r.status) },
  { header: 'Situação', value: r => label('situacao', r.situacao) },
  { header: 'Ativo', value: r => r.ativo_descricao, width: 40 },
  { header: 'Fabricante', value: r => r.fabricante_nome },
  { header: 'Modelo', value: r => r.modelo_nome },
  { header: 'Número de série', value: r => r.numero_serie },
  { header: 'Patrimônio', value: r => r.patrimonio },
  { header: 'Cliente', value: r => r.cliente_razao_social, width: 36 },
  { header: 'Projeto', value: r => [r.codigo_projeto, r.projeto_nome].filter(Boolean).join(' - '), width: 36 },
  { header: 'Contrato', value: r => r.numero_contrato },
  { header: 'Localidade', value: r => r.localidade_nome },
  { header: 'Cidade/UF', value: r => [r.localidade_cidade, r.localidade_estado].filter(Boolean).join('/') },
  { header: 'Início do ciclo', value: r => r.data_inicio, kind: 'date' },
  { header: 'Fim do ciclo', value: r => r.data_fim, kind: 'date' },
  { header: 'Status operacional', value: r => label('statusOperacional', r.status_operacional) },
  { header: 'Monitoramento', value: r => label('simNao', r.monitoramento) },
  { header: 'NF de envio', value: r => r.nf_saida },
  { header: 'Parcelas', value: r => (r.parcela_total != null ? `${r.parcela_atual ?? 0}/${r.parcela_total}` : '') },
  { header: 'Valor da parcela', value: r => r.valor_amortizacao, kind: 'money' },
  { header: 'ID Pricing', value: r => r.id_pricing },
];

export class ExportController {
  static async ativos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const q = req.query as Record<string, unknown>;
      const rows = await collectAll<Row>((page, pageSize) => AtivosService.listAtivos(req.activeBusinessUnitId!, {
        page, pageSize, search: str(q.search), status: str(q.status), sort: str(q.sort),
        fabricante_id: int(q.fabricante_id), tecnologia_id: int(q.tecnologia_id), modelo_id: int(q.modelo_id),
        tipo_ativo_id: int(q.tipo_ativo_id), numero_serie: str(q.numero_serie), patrimonio: str(q.patrimonio),
        codigo_terceiros: str(q.codigo_terceiros),
      }));
      await send(res, 'ativos', 'Ativos', ATIVO_COLUMNS, rows);
    } catch (err) {
      fail(res, err, 'Não foi possível exportar os ativos.');
    }
  }

  static async clientes(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const q = req.query as Record<string, unknown>;
      const rows = await collectAll<Row>((page, pageSize) => ClientesService.listClientes(req.activeBusinessUnitId!, req.operationalScope!, {
        page, pageSize, search: str(q.search), status: str(q.status), cnpj: str(q.cnpj), codigo_terceiros: str(q.codigo_terceiros),
        projeto_id: int(q.projeto_id), contrato_id: int(q.contrato_id), sort: str(q.sort),
      }));
      await send(res, 'clientes', 'Clientes', CLIENTE_COLUMNS, rows);
    } catch (err) {
      fail(res, err, 'Não foi possível exportar os clientes.');
    }
  }

  static async contratos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const q = req.query as Record<string, unknown>;
      const rows = await collectAll<Row>((page, pageSize) => ContratosService.listContratos(req.activeBusinessUnitId!, req.operationalScope!, {
        page, pageSize, search: str(q.search), status: str(q.status), tipo: str(q.tipo), projeto_id: int(q.projeto_id),
        numero_contrato: str(q.numero_contrato), data_inicio: str(q.data_inicio), data_fim: str(q.data_fim), sort: str(q.sort),
      }));
      await send(res, 'contratos', 'Contratos', CONTRATO_COLUMNS, rows);
    } catch (err) {
      fail(res, err, 'Não foi possível exportar os contratos.');
    }
  }

  static async projetos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const q = req.query as Record<string, unknown>;
      const rows = await collectAll<Row>((page, pageSize) => ProjetosService.listProjetos(req.activeBusinessUnitId!, {
        page, pageSize, search: str(q.search), status: str(q.status), segmento: str(q.segmento),
        codigo_projeto: str(q.codigo_projeto), data_inicio: str(q.data_inicio), data_fim: str(q.data_fim), sort: str(q.sort),
      }));
      await send(res, 'projetos', 'Projetos', PROJETO_COLUMNS, rows);
    } catch (err) {
      fail(res, err, 'Não foi possível exportar os projetos.');
    }
  }

  /** Ciclos da base instalada com os filtros das telas Visão geral e Projeto. */
  static async ciclos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const q = req.query as Record<string, unknown>;
      const rows = await collectAll<Row>((page, pageSize) => BaseInstaladaService.listCiclos(req.activeBusinessUnitId!, req.operationalScope!, {
        page, pageSize, search: str(q.search), status: str(q.status), situacao: str(q.situacao),
        status_operacional: str(q.status_operacional), ativo_id: int(q.ativo_id), cliente_id: int(q.cliente_id),
        projeto_id: int(q.projeto_id), contrato_id: int(q.contrato_id), localidade_id: int(q.localidade_id),
        numero_serie: str(q.numero_serie), patrimonio: str(q.patrimonio), ciclo_codigo: str(q.ciclo_codigo),
        data_inicio: str(q.data_inicio), data_fim: str(q.data_fim), sort: str(q.sort),
      } as any));
      await send(res, 'base-instalada', 'Base instalada', CICLO_COLUMNS, rows);
    } catch (err) {
      fail(res, err, 'Não foi possível exportar a base instalada.');
    }
  }
}
