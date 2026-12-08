import db from '../config/db';
import type { OperationalScope } from './OperationalScopeService';

export interface DashboardFilters {
  data_inicio?: string;
  data_fim?: string;
  cliente_id?: number;
  projeto_id?: number;
  contrato_id?: number;
  ativo_id?: number;
  status_ciclo?: string;
  situacao?: string;
  status_operacional?: string;
  tipo_ativo_id?: number;
  fabricante_id?: number;
  modelo_id?: number;
}

export class DashboardService {
  static async getDashboard(businessUnitId: number, scope: OperationalScope, filters: DashboardFilters = {}) {
    const isRestricted = scope.accessMode === 'PROJECT_RESTRICTED';
    const allowedIds: number[] = scope.allowedProjectIds ?? [];

    const cicloBase = (): any => {
      let q = db('base_instalada_ciclos as bic')
        .where('bic.business_unit_id', businessUnitId)
        .whereNull('bic.deleted_at');
      if (isRestricted) {
        if (allowedIds.length === 0) {
          q = q.whereRaw('1 = 0');
        } else {
          q = q.where((b: any) => {
            b.whereIn('bic.projeto_id', allowedIds).orWhereNull('bic.projeto_id');
          });
        }
      }
      if (filters.cliente_id) q = q.where('bic.cliente_id', filters.cliente_id);
      if (filters.projeto_id) {
        if (isRestricted && !allowedIds.includes(filters.projeto_id)) {
          q = q.whereRaw('1 = 0');
        } else {
          q = q.where('bic.projeto_id', filters.projeto_id);
        }
      }
      if (filters.contrato_id) q = q.where('bic.contrato_id', filters.contrato_id);
      if (filters.ativo_id) q = q.where('bic.ativo_id', filters.ativo_id);
      if (filters.status_ciclo) q = q.where('bic.status', filters.status_ciclo);
      if (filters.situacao) q = q.where('bic.situacao', filters.situacao);
      if (filters.status_operacional) q = q.where('bic.status_operacional', filters.status_operacional);
      if (filters.data_inicio) q = q.where('bic.data_inicio', '>=', filters.data_inicio);
      if (filters.data_fim) q = q.where('bic.data_inicio', '<=', filters.data_fim);
      return q;
    };

    const ativoBase = (): any => {
      let q = db('ativos as a')
        .where('a.business_unit_id', businessUnitId)
        .whereNull('a.deleted_at');
      if (filters.tipo_ativo_id) q = q.where('a.tipo_ativo_id', filters.tipo_ativo_id);
      if (filters.fabricante_id) q = q.where('a.fabricante_id', filters.fabricante_id);
      if (filters.modelo_id) q = q.where('a.modelo_id', filters.modelo_id);
      if (filters.ativo_id) q = q.where('a.id', filters.ativo_id);
      return q;
    };

    const [
      totalAtivosRow,
      projetosAtivosRow,
      contratosAtivosRow,
      clientesAtivosRow,
      cicloKpis,
      ativosPorStatus,
      ciclosPorStatus,
      ciclosPorStatusOp,
      ativosPorTipo,
      ativosPorFabricante,
      ciclosPorProjeto,
      alertasDevolucao,
      alertasSemVinculo,
      alertasInconsistencia,
      ciclosRecentes,
      ativosRecentes,
    ] = await Promise.all([
      // 1
      ativoBase().count('a.id as count').first(),
      // 2
      db('projetos')
        .where('business_unit_id', businessUnitId)
        .whereNull('deleted_at')
        .where('status', 'ATIVO')
        .count('id as count')
        .first(),
      // 3
      db('contratos')
        .where('business_unit_id', businessUnitId)
        .whereNull('deleted_at')
        .where('status', 'ATIVO')
        .count('id as count')
        .first(),
      // 4
      db('clientes')
        .where('business_unit_id', businessUnitId)
        .whereNull('deleted_at')
        .where('status', 'ATIVO')
        .count('id as count')
        .first(),
      // 5
      // D-15 (B): "Ciclos ativos" conta só o STATUS ATIVO (mesma dimensão da
      // distribuição "Ciclos por status" e do filtro da Base Instalada). Os
      // demais indicadores seguem a situação do ciclo (ATIVO = não encerrado).
      cicloBase()
        .select(
          db.raw("SUM(CASE WHEN bic.status = 'ATIVO' THEN 1 ELSE 0 END) as ciclosAtivos"),
          db.raw("SUM(CASE WHEN bic.situacao = 'ENCERRADO' THEN 1 ELSE 0 END) as ciclosEncerrados"),
          db.raw("SUM(CASE WHEN bic.nf_devolucao IS NOT NULL AND bic.situacao = 'ATIVO' THEN 1 ELSE 0 END) as ciclosEmDevolucao"),
          db.raw("COUNT(DISTINCT CASE WHEN bic.situacao = 'ATIVO' THEN bic.ativo_id ELSE NULL END) as ativosEmCicloAtivo"),
          db.raw("COUNT(DISTINCT CASE WHEN bic.situacao = 'ENCERRADO' THEN bic.ativo_id ELSE NULL END) as ativosEncerrados"),
          db.raw("ROUND(AVG(CASE WHEN bic.situacao = 'ENCERRADO' AND bic.data_inicio IS NOT NULL AND bic.data_fim IS NOT NULL THEN DATEDIFF(bic.data_fim, bic.data_inicio) ELSE NULL END), 1) as tempoMedioCicloDias"),
          db.raw("COALESCE(SUM(CASE WHEN bic.situacao = 'ATIVO' THEN COALESCE(bic.valor_amortizacao, 0) ELSE 0 END), 0) as valorAmortizacaoTotal"),
          db.raw("COALESCE(SUM(CASE WHEN bic.situacao = 'ATIVO' THEN COALESCE(bic.saldo_residual, 0) ELSE 0 END), 0) as saldoResidualTotal")
        )
        .first(),
      // 6
      ativoBase()
        .select('a.status', db.raw('COUNT(*) as total'))
        .groupBy('a.status')
        .orderBy('total', 'desc'),
      // 7
      cicloBase()
        .select('bic.status', db.raw('COUNT(*) as total'))
        .groupBy('bic.status')
        .orderBy('total', 'desc'),
      // 8
      cicloBase()
        .select(
          db.raw("COALESCE(bic.status_operacional, 'Sem status') as status_operacional"),
          db.raw('COUNT(*) as total')
        )
        .groupBy('bic.status_operacional')
        .orderBy('total', 'desc'),
      // 9
      ativoBase()
        .leftJoin(db.raw('tipos_ativo as ta ON a.tipo_ativo_id = ta.id AND ta.deleted_at IS NULL'))
        .select(
          db.raw("COALESCE(ta.nome, 'Sem tipo') as tipo"),
          db.raw('COUNT(a.id) as total')
        )
        .groupBy('ta.nome')
        .orderBy('total', 'desc'),
      // 10
      ativoBase()
        .leftJoin(db.raw('fabricantes as f ON a.fabricante_id = f.id AND f.deleted_at IS NULL'))
        .select(
          db.raw("COALESCE(f.nome, 'Sem fabricante') as fabricante"),
          db.raw('COUNT(a.id) as total')
        )
        .groupBy('f.nome')
        .orderBy('total', 'desc'),
      // 11
      cicloBase()
        .leftJoin(db.raw('projetos as p ON bic.projeto_id = p.id AND p.deleted_at IS NULL'))
        .select(
          db.raw("COALESCE(p.nome_projeto, 'Sem projeto') as projeto"),
          db.raw('COUNT(bic.id) as total')
        )
        .groupBy('p.nome_projeto')
        .orderBy('total', 'desc'),
      // 12
      cicloBase()
        .whereNotNull('bic.nf_devolucao')
        .where('bic.situacao', 'ATIVO')
        .leftJoin('ativos as at', 'bic.ativo_id', 'at.id')
        .leftJoin('clientes as cl', 'bic.cliente_id', 'cl.id')
        .select(
          'bic.id',
          'bic.ciclo_codigo',
          'bic.situacao',
          'bic.nf_devolucao',
          'at.descricao as ativo_descricao',
          'cl.razao_social as cliente_nome'
        )
        .limit(20),
      // 13
      cicloBase()
        .where('bic.situacao', 'ATIVO')
        .where((b: any) => {
          b.whereNull('bic.cliente_id').orWhereNull('bic.projeto_id').orWhereNull('bic.contrato_id');
        })
        .leftJoin('ativos as at', 'bic.ativo_id', 'at.id')
        .select(
          'bic.id',
          'bic.ciclo_codigo',
          'bic.situacao',
          'bic.cliente_id',
          'bic.projeto_id',
          'bic.contrato_id',
          'at.descricao as ativo_descricao'
        )
        .limit(20),
      // 14
      cicloBase()
        .where('bic.situacao', 'ATIVO')
        .join('ativos as at', 'bic.ativo_id', 'at.id')
        .whereNot('at.status', 'ATIVO')
        .whereNull('at.deleted_at')
        .select(
          'bic.id',
          'bic.ciclo_codigo',
          'bic.situacao',
          'at.descricao as ativo_descricao',
          'at.status as ativo_status'
        )
        .limit(20),
      // 15
      cicloBase()
        .leftJoin('ativos as at', 'bic.ativo_id', 'at.id')
        .select(
          'bic.id',
          'bic.ciclo_codigo',
          'bic.situacao',
          'bic.status',
          'bic.updated_at',
          'bic.created_at',
          'at.descricao as ativo_descricao'
        )
        .orderBy('bic.updated_at', 'desc')
        .limit(10),
      // 16
      ativoBase()
        .select(
          'a.id',
          'a.descricao',
          'a.status',
          'a.numero_serie',
          'a.updated_at',
          'a.created_at'
        )
        .orderBy('a.updated_at', 'desc')
        .limit(10),
    ]);

    const kpi = cicloKpis as any;

    return {
      kpis: {
        totalAtivos: Number(totalAtivosRow?.count ?? 0),
        ativosEmCicloAtivo: Number(kpi?.ativosEmCicloAtivo ?? 0),
        ativosEncerrados: Number(kpi?.ativosEncerrados ?? 0),
        projetosAtivos: Number(projetosAtivosRow?.count ?? 0),
        contratosAtivos: Number(contratosAtivosRow?.count ?? 0),
        clientesAtivos: Number(clientesAtivosRow?.count ?? 0),
        ciclosAtivos: Number(kpi?.ciclosAtivos ?? 0),
        ciclosEncerrados: Number(kpi?.ciclosEncerrados ?? 0),
        ciclosEmDevolucao: Number(kpi?.ciclosEmDevolucao ?? 0),
        tempoMedioCicloDias: kpi?.tempoMedioCicloDias ? Number(kpi.tempoMedioCicloDias) : 0,
        valorAmortizacaoTotal: Number(kpi?.valorAmortizacaoTotal ?? 0),
        saldoResidualTotal: Number(kpi?.saldoResidualTotal ?? 0),
      },
      distribuicoes: {
        ativosPorStatus: (Array.isArray(ativosPorStatus) ? ativosPorStatus : []).map((r: any) => ({ status: r.status as string, total: Number(r.total) })),
        ciclosPorStatus: (Array.isArray(ciclosPorStatus) ? ciclosPorStatus : []).map((r: any) => ({ status: r.status as string, total: Number(r.total) })),
        ciclosPorStatusOperacional: (Array.isArray(ciclosPorStatusOp) ? ciclosPorStatusOp : []).map((r: any) => ({ status_operacional: r.status_operacional as string, total: Number(r.total) })),
        ativosPorTipo: (Array.isArray(ativosPorTipo) ? ativosPorTipo : []).map((r: any) => ({ tipo: r.tipo as string, total: Number(r.total) })),
        ativosPorFabricante: (Array.isArray(ativosPorFabricante) ? ativosPorFabricante : []).map((r: any) => ({ fabricante: r.fabricante as string, total: Number(r.total) })),
        ciclosPorProjeto: (Array.isArray(ciclosPorProjeto) ? ciclosPorProjeto : []).map((r: any) => ({ projeto: r.projeto as string, total: Number(r.total) })),
      },
      alertas: {
        ativosEmDevolucao: Array.isArray(alertasDevolucao) ? alertasDevolucao : [],
        ciclosSemVinculoCompleto: Array.isArray(alertasSemVinculo) ? alertasSemVinculo : [],
        ativosComInconsistencia: Array.isArray(alertasInconsistencia) ? alertasInconsistencia : [],
      },
      recentes: {
        ciclosRecentes: ciclosRecentes as any[],
        ativosRecentes: ativosRecentes as any[],
      },
      filtrosAplicados: filters,
    };
  }
}
