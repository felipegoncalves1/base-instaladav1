/**
 * dossie.test.ts
 * Tests for DossieService — ativo and contrato dossiê
 */
import db from '../src/config/db';
import { DossieService } from '../src/services/DossieService';
import type { OperationalScope } from '../src/services/OperationalScopeService';

jest.setTimeout(25000);

// ─── Test fixtures ────────────────────────────────────────────────────────────
let buId: number;
let projetoId: number;
let contratoId: number;
let ativoId: number;
let clienteId: number;
let localidadeId: number;

const GLOBAL_SCOPE: OperationalScope = {
  userId: 1, businessUnitId: 0, roleId: 1,
  isGlobalBuAccess: true, allowedProjectIds: [],
  permissions: [], accessMode: 'GLOBAL_BU' as any,
};

function projectScope(ids: number[]): OperationalScope {
  return {
    userId: 1, businessUnitId: 0, roleId: 1,
    isGlobalBuAccess: false, allowedProjectIds: ids,
    permissions: [], accessMode: 'PROJECT_RESTRICTED' as any,
  };
}

beforeAll(async () => {
  // Clean up any previous test data
  const stale = await db('business_units').where({ code: 'DS_TST1' }).select('id');
  if (stale.length) {
    const ids = stale.map((r: any) => r.id);
    await db('base_instalada_ciclos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('contratos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('ativos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('clientes').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('localidades').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('projetos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('business_units').whereIn('id', ids).del().catch(() => {});
  }

  [buId]       = await db('business_units').insert({ name: 'DS Test BU', code: 'DS_TST1' });
  [projetoId]  = await db('projetos').insert({ nome_projeto: 'DS Proj', codigo_projeto: 'DSP-001', business_unit_id: buId, status: 'ATIVO' });
  [clienteId]  = await db('clientes').insert({ razao_social: 'DS Cliente', cnpj: '00.000.000/0001-DS', endereco: 'Rua DS, 1', business_unit_id: buId });
  [contratoId] = await db('contratos').insert({ numero_contrato: 'CTR-DS-001', tipo: 'CONTRATO', status: 'ATIVO', projeto_id: projetoId, business_unit_id: buId });
  [ativoId]    = await db('ativos').insert({ descricao: 'Notebook DS', numero_serie: 'SN-DS-001', status: 'ATIVO', business_unit_id: buId });
  [localidadeId] = await db('localidades').insert({ nome: 'Localidade DS', business_unit_id: buId, status: 'ATIVA' }).catch(async () => {
    const r = await db('localidades').where({ nome: 'Localidade DS', business_unit_id: buId }).first();
    return [r?.id ?? null];
  });

  // Create one ciclo
  await db('base_instalada_ciclos').insert({
    ativo_id: ativoId, cliente_id: clienteId, projeto_id: projetoId,
    contrato_id: contratoId, localidade_id: localidadeId ?? null,
    status: 'ATIVO', situacao: 'ATIVO', business_unit_id: buId,
    ciclo_codigo: 'BI-DS-0001', data_inicio: '2026-01-01',
  });
});

afterAll(async () => {
  await db('base_instalada_ciclos').whereIn('ativo_id', [ativoId]).del().catch(() => {});
  await db('contratos').where({ id: contratoId }).del().catch(() => {});
  await db('ativos').where({ id: ativoId }).del().catch(() => {});
  await db('clientes').where({ id: clienteId }).del().catch(() => {});
  if (localidadeId) await db('localidades').where({ id: localidadeId }).del().catch(() => {});
  await db('projetos').where({ id: projetoId }).del().catch(() => {});
  await db('business_units').where({ id: buId }).del().catch(() => {});
  await db.destroy();
});

// ─── Dossiê do Ativo ──────────────────────────────────────────────────────────

describe('DossieService.getAtivoDossie', () => {

  test('retorna estrutura completa do dossiê', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, GLOBAL_SCOPE);
    expect(result).toHaveProperty('ativo');
    expect(result).toHaveProperty('summary');
    expect(result).toHaveProperty('cicloAtual');
    expect(result).toHaveProperty('historicoCiclos');
    expect(result).toHaveProperty('relacionamentos');
    expect(result).toHaveProperty('eventos');
    expect(result).toHaveProperty('auditoria');
  });

  test('retorna dados corretos do ativo', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, GLOBAL_SCOPE);
    expect(result.ativo.id).toBe(ativoId);
    expect(result.ativo.descricao).toBe('Notebook DS');
    expect(result.ativo.numero_serie).toBe('SN-DS-001');
  });

  test('summary.totalCiclos retorna contagem correta', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, GLOBAL_SCOPE);
    expect(result.summary.totalCiclos).toBeGreaterThanOrEqual(1);
  });

  test('summary.hasCicloAtual = true quando há ciclo ATIVO', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, GLOBAL_SCOPE);
    expect(result.summary.hasCicloAtual).toBe(true);
  });

  test('cicloAtual retorna o ciclo com situacao=ATIVO', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, GLOBAL_SCOPE);
    expect(result.cicloAtual).not.toBeNull();
    expect(result.cicloAtual.situacao).toBe('ATIVO');
  });

  test('relacionamentos contém cliente do ciclo', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, GLOBAL_SCOPE);
    expect(result.relacionamentos.clientes.length).toBeGreaterThanOrEqual(1);
    expect(result.relacionamentos.clientes[0]).toHaveProperty('id');
    expect(result.relacionamentos.clientes[0]).toHaveProperty('nome');
  });

  test('relacionamentos contém projeto do ciclo', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, GLOBAL_SCOPE);
    expect(result.relacionamentos.projetos.length).toBeGreaterThanOrEqual(1);
    expect(result.relacionamentos.projetos[0]).toHaveProperty('codigo');
  });

  test('relacionamentos contém contrato do ciclo', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, GLOBAL_SCOPE);
    expect(result.relacionamentos.contratos.length).toBeGreaterThanOrEqual(1);
    expect(result.relacionamentos.contratos[0]).toHaveProperty('numero');
  });

  test('lança 404 para ativo de outra BU', async () => {
    await expect(DossieService.getAtivoDossie(ativoId, buId + 9999, GLOBAL_SCOPE))
      .rejects.toMatchObject({ status: 404 });
  });

  test('lança 404 para ativo inexistente', async () => {
    await expect(DossieService.getAtivoDossie(999999, buId, GLOBAL_SCOPE))
      .rejects.toMatchObject({ status: 404 });
  });

  test('PROJECT_RESTRICTED: retorna ciclos do projeto autorizado', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, projectScope([projetoId]));
    expect(result.historicoCiclos.length).toBeGreaterThanOrEqual(1);
  });

  test('PROJECT_RESTRICTED: sem projetos retorna 0 ciclos (não lança)', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, projectScope([]));
    expect(result.historicoCiclos.length).toBe(0);
    expect(result.summary.totalCiclos).toBe(0);
  });

  test('eventos é um array', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, GLOBAL_SCOPE);
    expect(Array.isArray(result.eventos)).toBe(true);
  });

  test('auditoria é um array', async () => {
    const result = await DossieService.getAtivoDossie(ativoId, buId, GLOBAL_SCOPE);
    expect(Array.isArray(result.auditoria)).toBe(true);
  });
});

// ─── Dossiê do Contrato ───────────────────────────────────────────────────────

describe('DossieService.getContratoDossie', () => {

  test('retorna estrutura completa do dossiê', async () => {
    const result = await DossieService.getContratoDossie(contratoId, buId, GLOBAL_SCOPE);
    expect(result).toHaveProperty('contrato');
    expect(result).toHaveProperty('summary');
    expect(result).toHaveProperty('baseInstalada');
    expect(result).toHaveProperty('clientes');
    expect(result).toHaveProperty('localidades');
    expect(result).toHaveProperty('aditivos');
    expect(result).toHaveProperty('eventos');
    expect(result).toHaveProperty('auditoria');
  });

  test('retorna dados corretos do contrato', async () => {
    const result = await DossieService.getContratoDossie(contratoId, buId, GLOBAL_SCOPE);
    expect(result.contrato.id).toBe(contratoId);
    expect(result.contrato.numero_contrato).toBe('CTR-DS-001');
    expect(result.contrato.projeto_id).toBe(projetoId);
  });

  test('summary.totalCiclos conta ciclos vinculados', async () => {
    const result = await DossieService.getContratoDossie(contratoId, buId, GLOBAL_SCOPE);
    expect(result.summary.totalCiclos).toBeGreaterThanOrEqual(1);
  });

  test('summary.ciclosAtivos conta ciclos ATIVO', async () => {
    const result = await DossieService.getContratoDossie(contratoId, buId, GLOBAL_SCOPE);
    expect(result.summary.ciclosAtivos).toBeGreaterThanOrEqual(1);
  });

  test('baseInstalada contém ativos vinculados', async () => {
    const result = await DossieService.getContratoDossie(contratoId, buId, GLOBAL_SCOPE);
    expect(result.baseInstalada.length).toBeGreaterThanOrEqual(1);
    expect(result.baseInstalada[0]).toHaveProperty('ativo_id');
    expect(result.baseInstalada[0]).toHaveProperty('ativo_descricao');
  });

  test('clientes é lista única', async () => {
    const result = await DossieService.getContratoDossie(contratoId, buId, GLOBAL_SCOPE);
    const ids = result.clientes.map((c: any) => c.id);
    const unique = new Set(ids);
    expect(unique.size).toBe(ids.length);
  });

  test('summary.diasParaVencimento é null quando data_fim é null', async () => {
    const result = await DossieService.getContratoDossie(contratoId, buId, GLOBAL_SCOPE);
    // contratoId was created with no data_fim
    expect(result.summary.diasParaVencimento).toBeNull();
  });

  test('lança 404 para contrato de outra BU', async () => {
    await expect(DossieService.getContratoDossie(contratoId, buId + 9999, GLOBAL_SCOPE))
      .rejects.toMatchObject({ status: 404 });
  });

  test('lança 404 para contrato inexistente', async () => {
    await expect(DossieService.getContratoDossie(999999, buId, GLOBAL_SCOPE))
      .rejects.toMatchObject({ status: 404 });
  });

  test('PROJECT_RESTRICTED: acessa contrato do projeto autorizado', async () => {
    const result = await DossieService.getContratoDossie(contratoId, buId, projectScope([projetoId]));
    expect(result.contrato.id).toBe(contratoId);
  });

  test('PROJECT_RESTRICTED: nega acesso a contrato de projeto não autorizado', async () => {
    await expect(DossieService.getContratoDossie(contratoId, buId, projectScope([projetoId + 9999])))
      .rejects.toMatchObject({ status: 403 });
  });

  test('PROJECT_RESTRICTED: sem projetos nega acesso', async () => {
    await expect(DossieService.getContratoDossie(contratoId, buId, projectScope([])))
      .rejects.toMatchObject({ status: 403 });
  });

  test('aditivos é array vazio (futuro)', async () => {
    const result = await DossieService.getContratoDossie(contratoId, buId, GLOBAL_SCOPE);
    expect(result.aditivos).toEqual([]);
  });

  test('eventos e auditoria são arrays', async () => {
    const result = await DossieService.getContratoDossie(contratoId, buId, GLOBAL_SCOPE);
    expect(Array.isArray(result.eventos)).toBe(true);
    expect(Array.isArray(result.auditoria)).toBe(true);
  });
});
