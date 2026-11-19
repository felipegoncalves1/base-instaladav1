/**
 * ciclo-fiscal.test.ts
 * Tests for fiscal fields on ciclos — create/update, validations, domain event
 */
import db from '../src/config/db';
import { BaseInstaladaService } from '../src/services/BaseInstaladaService';
import { FiliaisService } from '../src/services/FiliaisService';
import type { OperationalScope } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

const actorId = 1;

function makeScope(buId: number): OperationalScope {
  return {
    userId: actorId,
    businessUnitId: buId,
    roleId: 10,
    isGlobalBuAccess: true,
    allowedProjectIds: [],
    permissions: [],
    accessMode: 'GLOBAL_BU',
  };
}

// ─── Fixture ──────────────────────────────────────────────────────────────────

let buId: number, ativoId: number, filialId: number;
let fabricanteId: number, modeloId: number, tipoId: number, tecnologiaId: number;

beforeAll(async () => {
  for (const code of ['CFBU1']) {
    const stale = await db('business_units').where({ code }).select('id');
    if (stale.length) {
      const ids = stale.map((r: any) => r.id);
      await db('ciclo_attachments').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('base_instalada_ciclos').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('filiais').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('ativos').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('modelos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('tipos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('tecnologias').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('fabricantes').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('business_units').whereIn('id', ids).del().catch(() => {});
    }
  }

  [buId] = await db('business_units').insert({ name: 'CF BU 1', code: 'CFBU1' });
  [fabricanteId] = await db('fabricantes').insert({ business_unit_id: buId, nome: 'Fab CF', status: 'ATIVO' });
  [tecnologiaId] = await db('tecnologias').insert({ business_unit_id: buId, nome: 'Tec CF', status: 'ATIVO' });
  [tipoId] = await db('tipos_ativo').insert({ business_unit_id: buId, nome: 'Tipo CF', status: 'ATIVO' });
  [modeloId] = await db('modelos_ativo').insert({
    business_unit_id: buId, fabricante_id: fabricanteId, tecnologia_id: tecnologiaId,
    tipo_ativo_id: tipoId, nome: 'Modelo CF', status: 'ATIVO',
  });
  [ativoId] = await db('ativos').insert({
    business_unit_id: buId, descricao: 'Ativo CF', numero_serie: 'SN-CF-001',
    fabricante_id: fabricanteId, tecnologia_id: tecnologiaId, modelo_id: modeloId,
    tipo_ativo_id: tipoId, status: 'ATIVO',
  });
  const filial = await FiliaisService.create(buId, actorId, { codigo: 'CF01', nome: 'Filial CF', status: 'ATIVO' });
  filialId = filial.id;
});

afterAll(async () => {
  await db('ciclo_attachments').where({ business_unit_id: buId }).del().catch(() => {});
  await db('base_instalada_ciclos').where({ business_unit_id: buId }).del().catch(() => {});
  await db('filiais').where({ business_unit_id: buId }).del().catch(() => {});
  await db('ativos').where({ business_unit_id: buId }).del().catch(() => {});
  await db('modelos_ativo').where({ business_unit_id: buId }).del().catch(() => {});
  await db('tipos_ativo').where({ business_unit_id: buId }).del().catch(() => {});
  await db('tecnologias').where({ business_unit_id: buId }).del().catch(() => {});
  await db('fabricantes').where({ business_unit_id: buId }).del().catch(() => {});
  await db('business_units').where({ id: buId }).del().catch(() => {});
  await db.destroy();
});

// ─── Campos fiscais em createCiclo ────────────────────────────────────────────

describe('createCiclo — fiscal fields', () => {
  afterEach(() => db('base_instalada_ciclos').where({ business_unit_id: buId }).del().catch(() => {}));

  test('cria ciclo com campos fiscais preenchidos', async () => {
    const chave = '44444444444444444444444444444444444444444444'; // 44 digits
    const result = await BaseInstaladaService.createCiclo(buId, {
      ativo_id: ativoId, monitoramento: 'SIM',
      nf_saida: 'NF-001', nf_saida_serie: '1',
      filial_saida_id: filialId,
      data_nf_saida: '2025-01-15',
      chave_acesso_nf_saida: chave,
      observacao_fiscal: 'Obs fiscal teste',
    }, makeScope(buId), actorId);

    const row = await db('base_instalada_ciclos').where({ id: result.id }).first();
    expect(row.nf_saida).toBe('NF-001');
    expect(row.nf_saida_serie).toBe('1');
    expect(row.filial_saida_id).toBe(filialId);
    expect(row.chave_acesso_nf_saida).toBe(chave);
    expect(row.observacao_fiscal).toBe('Obs fiscal teste');
  });

  test('cria ciclo sem campos fiscais (campos devem ser null)', async () => {
    const result = await BaseInstaladaService.createCiclo(buId, {
      ativo_id: ativoId, monitoramento: 'SIM',
    }, makeScope(buId), actorId);

    const row = await db('base_instalada_ciclos').where({ id: result.id }).first();
    expect(row.nf_saida_serie).toBeNull();
    expect(row.filial_saida_id).toBeNull();
    expect(row.chave_acesso_nf_saida).toBeNull();
    expect(row.observacao_fiscal).toBeNull();
  });

  test('rejeita chave_acesso com menos de 44 dígitos', async () => {
    await expect(BaseInstaladaService.createCiclo(buId, {
      ativo_id: ativoId, monitoramento: 'SIM',
      chave_acesso_nf_saida: '12345678',
    }, makeScope(buId), actorId))
      .rejects.toMatchObject({ status: 400, message: expect.stringContaining('44') });
  });

  test('rejeita chave_acesso com mais de 44 dígitos', async () => {
    await expect(BaseInstaladaService.createCiclo(buId, {
      ativo_id: ativoId, monitoramento: 'SIM',
      chave_acesso_nf_saida: '4'.repeat(45),
    }, makeScope(buId), actorId))
      .rejects.toMatchObject({ status: 400 });
  });

  test('rejeita filial_saida_id inexistente', async () => {
    await expect(BaseInstaladaService.createCiclo(buId, {
      ativo_id: ativoId, monitoramento: 'SIM',
      filial_saida_id: 999999,
    }, makeScope(buId), actorId))
      .rejects.toMatchObject({ status: 400 });
  });
});

// ─── Campos fiscais em updateCiclo ────────────────────────────────────────────

describe('updateCiclo — fiscal fields', () => {
  let cicloId: number;

  beforeEach(async () => {
    const ciclo = await BaseInstaladaService.createCiclo(buId, {
      ativo_id: ativoId, monitoramento: 'SIM',
    }, makeScope(buId), actorId);
    cicloId = ciclo.id;
  });

  afterEach(() => db('base_instalada_ciclos').where({ business_unit_id: buId }).del().catch(() => {}));

  test('atualiza campos fiscais', async () => {
    const chave = '55555555555555555555555555555555555555555555'; // 44 digits
    await BaseInstaladaService.updateCiclo(cicloId, buId, {
      nf_saida: 'NF-UPDATE', nf_saida_serie: '2',
      filial_saida_id: filialId,
      chave_acesso_nf_saida: chave,
      observacao_fiscal: 'Atualizado',
    }, makeScope(buId), actorId);

    const row = await db('base_instalada_ciclos').where({ id: cicloId }).first();
    expect(row.nf_saida).toBe('NF-UPDATE');
    expect(row.nf_saida_serie).toBe('2');
    expect(row.filial_saida_id).toBe(filialId);
    expect(row.chave_acesso_nf_saida).toBe(chave);
    expect(row.observacao_fiscal).toBe('Atualizado');
  });

  test('limpa filial com null', async () => {
    await BaseInstaladaService.updateCiclo(cicloId, buId, { filial_saida_id: filialId }, makeScope(buId), actorId);
    await BaseInstaladaService.updateCiclo(cicloId, buId, { filial_saida_id: null }, makeScope(buId), actorId);
    const row = await db('base_instalada_ciclos').where({ id: cicloId }).first();
    expect(row.filial_saida_id).toBeNull();
  });

  test('rejeita chave_acesso com dígitos errados na atualização', async () => {
    await expect(BaseInstaladaService.updateCiclo(cicloId, buId, {
      chave_acesso_nf_saida: '123',
    }, makeScope(buId), actorId))
      .rejects.toMatchObject({ status: 400 });
  });

  test('rejeita filial de outra BU', async () => {
    const [otherBuId] = await db('business_units').insert({ name: 'CF Other BU', code: 'CFBU2X' });
    const otherFilial = await FiliaisService.create(otherBuId, actorId, { codigo: 'OT01', nome: 'Other' });
    await expect(BaseInstaladaService.updateCiclo(cicloId, buId, {
      filial_saida_id: otherFilial.id,
    }, makeScope(buId), actorId))
      .rejects.toMatchObject({ status: 400 });
    await db('filiais').where({ business_unit_id: otherBuId }).del().catch(() => {});
    await db('business_units').where({ id: otherBuId }).del().catch(() => {});
  });
});

// ─── Domain event: ciclo.dados_fiscais_alterados ──────────────────────────────

describe('updateCiclo — domain event fiscal', () => {
  let cicloId: number;

  beforeEach(async () => {
    const ciclo = await BaseInstaladaService.createCiclo(buId, {
      ativo_id: ativoId, monitoramento: 'SIM',
    }, makeScope(buId), actorId);
    cicloId = ciclo.id;
    // Clear any events created during ciclo creation
    await db('domain_events').where({ aggregate_type: 'ciclo', aggregate_id: cicloId }).del().catch(() => {});
  });

  afterEach(() => db('base_instalada_ciclos').where({ business_unit_id: buId }).del().catch(() => {}));

  test('emite evento ciclo.dados_fiscais_alterados quando campo fiscal muda', async () => {
    await BaseInstaladaService.updateCiclo(cicloId, buId, {
      nf_saida: 'NF-EVT',
    }, makeScope(buId), actorId);

    const evento = await db('domain_events')
      .where({ event_type: 'ciclo.dados_fiscais_alterados', aggregate_id: cicloId })
      .first();
    expect(evento).toBeTruthy();
  });

  test('não emite evento quando apenas campos não-fiscais mudam', async () => {
    await BaseInstaladaService.updateCiclo(cicloId, buId, {
      observacao: 'Obs não fiscal',
    }, makeScope(buId), actorId);

    const evento = await db('domain_events')
      .where({ event_type: 'ciclo.dados_fiscais_alterados', aggregate_id: cicloId })
      .first();
    expect(evento).toBeFalsy();
  });
});
