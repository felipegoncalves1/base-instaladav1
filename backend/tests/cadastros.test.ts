import { CadastrosAuxService } from '../src/services/CadastrosAuxService';
import db from '../src/config/db';

jest.setTimeout(30000);

// ─── helpers ─────────────────────────────────────────────────────────────────

let bu1Id: number;
let bu2Id: number;
let actorId = 1;

afterAll(async () => {
  await db.destroy();
});

async function seedBUs(): Promise<void> {
  const stale = await db('business_units').whereIn('code', ['TST1', 'TST2']).select('id');
  if (stale.length > 0) {
    const ids = stale.map((r: any) => r.id);
    await db('modelos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('fabricantes').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('tecnologias').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('tipos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('business_units').whereIn('id', ids).del().catch(() => {});
  }
  const [id1] = await db('business_units').insert({ name: 'BU Teste 1', code: 'TST1' });
  const [id2] = await db('business_units').insert({ name: 'BU Teste 2', code: 'TST2' });
  bu1Id = id1;
  bu2Id = id2;
}

async function cleanTables(): Promise<void> {
  await db('modelos_ativo').whereIn('business_unit_id', [bu1Id, bu2Id]).del();
  await db('fabricantes').whereIn('business_unit_id', [bu1Id, bu2Id]).del();
  await db('tecnologias').whereIn('business_unit_id', [bu1Id, bu2Id]).del();
  await db('tipos_ativo').whereIn('business_unit_id', [bu1Id, bu2Id]).del();
  await db('business_units').whereIn('id', [bu1Id, bu2Id]).del();
}

// ─── FABRICANTES ─────────────────────────────────────────────────────────────

describe('Fabricantes', () => {
  beforeAll(async () => {
    await seedBUs();
  });

  afterAll(async () => {
    await cleanTables();
  });

  test('cria fabricante com sucesso', async () => {
    const result = await CadastrosAuxService.createFabricante(bu1Id, 'Nokia', undefined, actorId);
    expect(result).toHaveProperty('id');
    expect(result.id).toBeGreaterThan(0);
  });

  test('impede fabricante duplicado na mesma BU', async () => {
    await CadastrosAuxService.createFabricante(bu1Id, 'Ericsson', undefined, actorId);
    await expect(
      CadastrosAuxService.createFabricante(bu1Id, 'Ericsson', undefined, actorId)
    ).rejects.toMatchObject({ message: expect.stringContaining('Já existe um registro') });
  });

  test('permite mesmo nome em BUs diferentes', async () => {
    await CadastrosAuxService.createFabricante(bu1Id, 'Cisco BU1', undefined, actorId);
    const result = await CadastrosAuxService.createFabricante(bu2Id, 'Cisco BU1', undefined, actorId);
    expect(result.id).toBeGreaterThan(0);
  });

  test('lista apenas registros da BU ativa', async () => {
    await CadastrosAuxService.createFabricante(bu1Id, 'Huawei', undefined, actorId);
    await CadastrosAuxService.createFabricante(bu2Id, 'ZTE', undefined, actorId);

    const resultBU1 = await CadastrosAuxService.listFabricantes(bu1Id, {});
    const resultBU2 = await CadastrosAuxService.listFabricantes(bu2Id, {});

    const namesBU1 = resultBU1.data.map((r: any) => r.nome);
    const namesBU2 = resultBU2.data.map((r: any) => r.nome);

    expect(namesBU1).not.toContain('ZTE');
    expect(namesBU2).not.toContain('Huawei');
  });

  test('edita fabricante', async () => {
    const { id } = await CadastrosAuxService.createFabricante(bu1Id, 'OldName', undefined, actorId);
    await CadastrosAuxService.updateFabricante(id, bu1Id, { nome: 'NewName' }, actorId);
    const updated = await CadastrosAuxService.getFabricanteById(id, bu1Id);
    expect(updated.nome).toBe('NewName');
  });

  test('inativa fabricante (soft delete)', async () => {
    const { id } = await CadastrosAuxService.createFabricante(bu1Id, 'ToDelete', undefined, actorId);
    await CadastrosAuxService.deleteFabricante(id, bu1Id, actorId);

    await expect(
      CadastrosAuxService.getFabricanteById(id, bu1Id)
    ).rejects.toMatchObject({ message: 'Registro não encontrado.' });
  });

  test('não permite acessar fabricante de outra BU', async () => {
    const { id } = await CadastrosAuxService.createFabricante(bu1Id, 'Exclusivo BU1', undefined, actorId);
    await expect(
      CadastrosAuxService.getFabricanteById(id, bu2Id)
    ).rejects.toMatchObject({ message: 'Registro não encontrado.' });
  });
});

// ─── TECNOLOGIAS ─────────────────────────────────────────────────────────────

describe('Tecnologias', () => {
  let localBu1Id: number;

  beforeAll(async () => {
    const stale = await db('business_units').where('code', 'TEC1').first();
    if (stale) {
      await db('tecnologias').where('business_unit_id', stale.id).del().catch(() => {});
      await db('business_units').where('id', stale.id).del().catch(() => {});
    }
    const [id] = await db('business_units').insert({ name: 'BU Tec 1', code: 'TEC1' });
    localBu1Id = id;
  });

  afterAll(async () => {
    await db('tecnologias').where('business_unit_id', localBu1Id).del();
    await db('business_units').where('id', localBu1Id).del();
  });

  test('cria tecnologia', async () => {
    const result = await CadastrosAuxService.createTecnologia(localBu1Id, '5G', undefined, actorId);
    expect(result.id).toBeGreaterThan(0);
  });

  test('impede tecnologia duplicada na mesma BU', async () => {
    await CadastrosAuxService.createTecnologia(localBu1Id, 'LTE', undefined, actorId);
    await expect(
      CadastrosAuxService.createTecnologia(localBu1Id, 'LTE', undefined, actorId)
    ).rejects.toMatchObject({ message: expect.stringContaining('Já existe um registro') });
  });

  test('lista tecnologias com filtro de status', async () => {
    await CadastrosAuxService.createTecnologia(localBu1Id, 'Wi-Fi', undefined, actorId);
    const result = await CadastrosAuxService.listTecnologias(localBu1Id, { status: 'ATIVO' });
    expect(result.data.every((r: any) => r.status === 'ATIVO')).toBe(true);
  });
});

// ─── TIPOS DE ATIVO ──────────────────────────────────────────────────────────

describe('Tipos de Ativo', () => {
  let localBuId: number;

  beforeAll(async () => {
    const stale = await db('business_units').where('code', 'TP1').first();
    if (stale) {
      await db('tipos_ativo').where('business_unit_id', stale.id).del().catch(() => {});
      await db('business_units').where('id', stale.id).del().catch(() => {});
    }
    const [id] = await db('business_units').insert({ name: 'BU Tipo 1', code: 'TP1' });
    localBuId = id;
  });

  afterAll(async () => {
    await db('tipos_ativo').where('business_unit_id', localBuId).del();
    await db('business_units').where('id', localBuId).del();
  });

  test('cria tipo de ativo', async () => {
    const result = await CadastrosAuxService.createTipoAtivo(localBuId, 'Switch', undefined, actorId);
    expect(result.id).toBeGreaterThan(0);
  });

  test('impede tipo duplicado na mesma BU', async () => {
    await CadastrosAuxService.createTipoAtivo(localBuId, 'Roteador', undefined, actorId);
    await expect(
      CadastrosAuxService.createTipoAtivo(localBuId, 'Roteador', undefined, actorId)
    ).rejects.toMatchObject({ message: expect.stringContaining('Já existe um registro') });
  });
});

// ─── MODELOS DE ATIVO ─────────────────────────────────────────────────────────

describe('Modelos de Ativo', () => {
  let localBuId: number;
  let otherBuId: number;
  let fabricanteId: number;
  let tecnologiaId: number;
  let tipoAtivoId: number;
  let fabricanteOutraBuId: number;

  beforeAll(async () => {
    const stale = await db('business_units').whereIn('code', ['MOD1', 'MOD2']).select('id');
    if (stale.length > 0) {
      const ids = stale.map((r: any) => r.id);
      await db('modelos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('fabricantes').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('tecnologias').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('tipos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('business_units').whereIn('id', ids).del().catch(() => {});
    }

    const [b1] = await db('business_units').insert({ name: 'BU Modelos', code: 'MOD1' });
    const [b2] = await db('business_units').insert({ name: 'BU Outra Modelos', code: 'MOD2' });
    localBuId = b1;
    otherBuId = b2;

    const [fId] = await db('fabricantes').insert({ business_unit_id: localBuId, nome: 'FabricanteModelo', status: 'ATIVO' });
    fabricanteId = fId;

    const [tId] = await db('tecnologias').insert({ business_unit_id: localBuId, nome: 'TecModelo', status: 'ATIVO' });
    tecnologiaId = tId;

    const [taId] = await db('tipos_ativo').insert({ business_unit_id: localBuId, nome: 'TipoModelo', status: 'ATIVO' });
    tipoAtivoId = taId;

    const [fOtherId] = await db('fabricantes').insert({ business_unit_id: otherBuId, nome: 'FabOuBU', status: 'ATIVO' });
    fabricanteOutraBuId = fOtherId;
  });

  afterAll(async () => {
    await db('modelos_ativo').whereIn('business_unit_id', [localBuId, otherBuId]).del();
    await db('fabricantes').whereIn('business_unit_id', [localBuId, otherBuId]).del();
    await db('tecnologias').where('business_unit_id', localBuId).del();
    await db('tipos_ativo').where('business_unit_id', localBuId).del();
    await db('business_units').whereIn('id', [localBuId, otherBuId]).del();
  });

  test('cria modelo com vínculos válidos', async () => {
    const result = await CadastrosAuxService.createModeloAtivo(
      localBuId,
      { fabricante_id: fabricanteId, tecnologia_id: tecnologiaId, tipo_ativo_id: tipoAtivoId, nome: 'ModeloX' },
      actorId
    );
    expect(result.id).toBeGreaterThan(0);
  });

  test('impede modelo com fabricante de outra BU', async () => {
    await expect(
      CadastrosAuxService.createModeloAtivo(
        localBuId,
        { fabricante_id: fabricanteOutraBuId, tecnologia_id: tecnologiaId, tipo_ativo_id: tipoAtivoId, nome: 'ModeloInvalido' },
        actorId
      )
    ).rejects.toMatchObject({ message: expect.stringContaining('Fabricante não encontrado') });
  });

  test('impede modelo duplicado por BU + fabricante + nome', async () => {
    await CadastrosAuxService.createModeloAtivo(
      localBuId,
      { fabricante_id: fabricanteId, tecnologia_id: tecnologiaId, tipo_ativo_id: tipoAtivoId, nome: 'ModeloDup' },
      actorId
    );
    await expect(
      CadastrosAuxService.createModeloAtivo(
        localBuId,
        { fabricante_id: fabricanteId, tecnologia_id: tecnologiaId, tipo_ativo_id: tipoAtivoId, nome: 'ModeloDup' },
        actorId
      )
    ).rejects.toMatchObject({ message: expect.stringContaining('Já existe um modelo') });
  });

  test('lista modelos com filtro de fabricante_id', async () => {
    await CadastrosAuxService.createModeloAtivo(
      localBuId,
      { fabricante_id: fabricanteId, tecnologia_id: tecnologiaId, tipo_ativo_id: tipoAtivoId, nome: 'ModeloFiltro' },
      actorId
    );

    const result = await CadastrosAuxService.listModelosAtivo(localBuId, { fabricante_id: fabricanteId });
    expect(result.data.length).toBeGreaterThan(0);
    expect(result.data.every((r: any) => r.fabricante_id === fabricanteId)).toBe(true);
  });

  test('lista modelos não retorna registros de outra BU', async () => {
    const result = await CadastrosAuxService.listModelosAtivo(otherBuId, {});
    expect(result.data.length).toBe(0);
  });

  test('inativa modelo de ativo', async () => {
    const { id } = await CadastrosAuxService.createModeloAtivo(
      localBuId,
      { fabricante_id: fabricanteId, tecnologia_id: tecnologiaId, tipo_ativo_id: tipoAtivoId, nome: 'ModeloParaDeletar' },
      actorId
    );
    await CadastrosAuxService.deleteModeloAtivo(id, localBuId, actorId);
    await expect(
      CadastrosAuxService.getModeloAtivoById(id, localBuId)
    ).rejects.toMatchObject({ message: 'Modelo de ativo não encontrado.' });
  });
});
