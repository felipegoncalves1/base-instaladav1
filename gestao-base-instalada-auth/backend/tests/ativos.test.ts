import { AtivosService } from '../src/services/AtivosService';
import db from '../src/config/db';

jest.setTimeout(30000);

// ─── shared state ─────────────────────────────────────────────────────────────

let buId: number;
let otherBuId: number;
let fabricanteId: number;
let tecnologiaId: number;
let tipoAtivoId: number;
let modeloId: number;
let actorId = 1;

afterAll(async () => {
  await db.destroy();
});

// ─── helpers ──────────────────────────────────────────────────────────────────

async function seedBase(): Promise<void> {
  const stale = await db('business_units').whereIn('code', ['AVTST1', 'AVTST2']).select('id');
  if (stale.length > 0) {
    const ids = stale.map((r: any) => r.id);
    await db('ativos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('modelos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('tipos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('tecnologias').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('fabricantes').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('business_units').whereIn('id', ids).del().catch(() => {});
  }

  const [b1] = await db('business_units').insert({ name: 'BU Ativos Teste', code: 'AVTST1' });
  const [b2] = await db('business_units').insert({ name: 'BU Ativos Outra', code: 'AVTST2' });
  buId = b1;
  otherBuId = b2;

  const [fId] = await db('fabricantes').insert({ business_unit_id: buId, nome: 'FabAtivos', status: 'ATIVO' });
  fabricanteId = fId;

  const [tId] = await db('tecnologias').insert({ business_unit_id: buId, nome: 'TecAtivos', status: 'ATIVO' });
  tecnologiaId = tId;

  const [taId] = await db('tipos_ativo').insert({ business_unit_id: buId, nome: 'TipoAtivos', status: 'ATIVO' });
  tipoAtivoId = taId;

  const [mId] = await db('modelos_ativo').insert({
    business_unit_id: buId,
    fabricante_id: fabricanteId,
    tecnologia_id: tecnologiaId,
    tipo_ativo_id: tipoAtivoId,
    nome: 'ModeloAtivos',
    status: 'ATIVO'
  });
  modeloId = mId;
}

async function cleanBase(): Promise<void> {
  await db('ativos').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('modelos_ativo').where('business_unit_id', buId).del();
  await db('fabricantes').where('business_unit_id', buId).del();
  await db('tecnologias').where('business_unit_id', buId).del();
  await db('tipos_ativo').where('business_unit_id', buId).del();
  await db('business_units').whereIn('id', [buId, otherBuId]).del();
}

function basePayload(overrides: Record<string, any> = {}) {
  return {
    descricao: 'Ativo Teste',
    fabricante_id: fabricanteId,
    tecnologia_id: tecnologiaId,
    modelo_id: modeloId,
    tipo_ativo_id: tipoAtivoId,
    ...overrides
  };
}

// ─── CRIAÇÃO ──────────────────────────────────────────────────────────────────

describe('Ativos - Criação', () => {
  beforeAll(async () => { await seedBase(); });
  afterAll(async () => { await cleanBase(); });

  test('cria ativo com sucesso', async () => {
    const result = await AtivosService.createAtivo(buId, basePayload(), actorId);
    expect(result).toHaveProperty('id');
    expect(result.id).toBeGreaterThan(0);
  });

  test('cria ativo com campos opcionais', async () => {
    const result = await AtivosService.createAtivo(buId, basePayload({
      descricao: 'Ativo Completo',
      numero_serie: 'SN-UNIQUE-001',
      patrimonio: 'PAT-001',
      codigo_terceiros: 'COD-001'
    }), actorId);
    expect(result.id).toBeGreaterThan(0);
  });

  test('falha se descricao não informada', async () => {
    await expect(
      AtivosService.createAtivo(buId, basePayload({ descricao: '' }), actorId)
    ).rejects.toMatchObject({ message: 'Descrição é obrigatória.' });
  });

  test('falha se modelo não informado', async () => {
    await expect(
      AtivosService.createAtivo(buId, basePayload({ modelo_id: 0 }), actorId)
    ).rejects.toMatchObject({ message: 'Modelo é obrigatório.' });
  });

  test('falha se modelo de outra BU', async () => {
    const [fOth] = await db('fabricantes').insert({ business_unit_id: otherBuId, nome: 'FabOth2', status: 'ATIVO' });
    const [tOth] = await db('tecnologias').insert({ business_unit_id: otherBuId, nome: 'TecOth2', status: 'ATIVO' });
    const [taOth] = await db('tipos_ativo').insert({ business_unit_id: otherBuId, nome: 'TipoOth2', status: 'ATIVO' });
    const [mOth] = await db('modelos_ativo').insert({ business_unit_id: otherBuId, fabricante_id: fOth, tecnologia_id: tOth, tipo_ativo_id: taOth, nome: 'ModOth2', status: 'ATIVO' });

    await expect(
      AtivosService.createAtivo(buId, basePayload({ modelo_id: mOth }), actorId)
    ).rejects.toMatchObject({ message: expect.stringContaining('Modelo não encontrado') });

    await db('modelos_ativo').where('id', mOth).del();
    await db('fabricantes').where('id', fOth).del();
    await db('tecnologias').where('id', tOth).del();
    await db('tipos_ativo').where('id', taOth).del();
  });

  test('falha se numero_serie duplicado na mesma BU', async () => {
    await AtivosService.createAtivo(buId, basePayload({ descricao: 'A1', numero_serie: 'SN-DUP-001' }), actorId);
    await expect(
      AtivosService.createAtivo(buId, basePayload({ descricao: 'A2', numero_serie: 'SN-DUP-001' }), actorId)
    ).rejects.toMatchObject({ message: 'Número de série já cadastrado nesta Business Unit.' });
  });

  test('permite mesmo numero_serie em BU diferente', async () => {
    // Setup outra BU with its own chain
    const [fOth] = await db('fabricantes').insert({ business_unit_id: otherBuId, nome: 'FabOthNS', status: 'ATIVO' });
    const [tOth] = await db('tecnologias').insert({ business_unit_id: otherBuId, nome: 'TecOthNS', status: 'ATIVO' });
    const [taOth] = await db('tipos_ativo').insert({ business_unit_id: otherBuId, nome: 'TipoOthNS', status: 'ATIVO' });
    const [mOth] = await db('modelos_ativo').insert({ business_unit_id: otherBuId, fabricante_id: fOth, tecnologia_id: tOth, tipo_ativo_id: taOth, nome: 'ModOthNS', status: 'ATIVO' });

    await AtivosService.createAtivo(buId, basePayload({ descricao: 'ANS1', numero_serie: 'SN-CROSS-001' }), actorId);
    const result = await AtivosService.createAtivo(otherBuId, {
      descricao: 'ANS2',
      fabricante_id: fOth,
      tecnologia_id: tOth,
      modelo_id: mOth,
      tipo_ativo_id: taOth,
      numero_serie: 'SN-CROSS-001'
    }, actorId);
    expect(result.id).toBeGreaterThan(0);

    await db('ativos').where('business_unit_id', otherBuId).del();
    await db('modelos_ativo').where('id', mOth).del();
    await db('fabricantes').where('id', fOth).del();
    await db('tecnologias').where('id', tOth).del();
    await db('tipos_ativo').where('id', taOth).del();
  });

  test('falha se patrimonio duplicado na mesma BU', async () => {
    await AtivosService.createAtivo(buId, basePayload({ descricao: 'AP1', patrimonio: 'PAT-DUP-001' }), actorId);
    await expect(
      AtivosService.createAtivo(buId, basePayload({ descricao: 'AP2', patrimonio: 'PAT-DUP-001' }), actorId)
    ).rejects.toMatchObject({ message: 'Patrimônio já cadastrado nesta Business Unit.' });
  });

  // "falha se modelo incoerente com fabricante/tecnologia/tipo" removed: fabricante_id/
  // tecnologia_id/tipo_ativo_id on the payload are deprecated and ignored by createAtivo
  // (derived from modelo_id instead), so there's no "incoerência" left to reject —
  // any modelo_id valid for this BU is accepted regardless of those fields.
});

// ─── LISTAGEM ─────────────────────────────────────────────────────────────────

describe('Ativos - Listagem', () => {
  let localBuId: number;
  let lFabId: number;
  let lTecId: number;
  let lTaId: number;
  let lModId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Ativos List', code: 'AVLST1' });
    localBuId = b;
    const [f] = await db('fabricantes').insert({ business_unit_id: localBuId, nome: 'FabList', status: 'ATIVO' });
    lFabId = f;
    const [t] = await db('tecnologias').insert({ business_unit_id: localBuId, nome: 'TecList', status: 'ATIVO' });
    lTecId = t;
    const [ta] = await db('tipos_ativo').insert({ business_unit_id: localBuId, nome: 'TipoList', status: 'ATIVO' });
    lTaId = ta;
    const [m] = await db('modelos_ativo').insert({ business_unit_id: localBuId, fabricante_id: lFabId, tecnologia_id: lTecId, tipo_ativo_id: lTaId, nome: 'ModList', status: 'ATIVO' });
    lModId = m;

    await db('ativos').insert([
      { business_unit_id: localBuId, descricao: 'Ativo Alpha', fabricante_id: lFabId, tecnologia_id: lTecId, modelo_id: lModId, tipo_ativo_id: lTaId, status: 'ATIVO' },
      { business_unit_id: localBuId, descricao: 'Ativo Beta', fabricante_id: lFabId, tecnologia_id: lTecId, modelo_id: lModId, tipo_ativo_id: lTaId, status: 'INATIVO', numero_serie: 'SN-BETA' },
      { business_unit_id: localBuId, descricao: 'Ativo Gamma', fabricante_id: lFabId, tecnologia_id: lTecId, modelo_id: lModId, tipo_ativo_id: lTaId, status: 'ATIVO', patrimonio: 'PAT-GAMMA' }
    ]);
  });

  afterAll(async () => {
    await db('ativos').where('business_unit_id', localBuId).del();
    await db('modelos_ativo').where('business_unit_id', localBuId).del();
    await db('fabricantes').where('business_unit_id', localBuId).del();
    await db('tecnologias').where('business_unit_id', localBuId).del();
    await db('tipos_ativo').where('business_unit_id', localBuId).del();
    await db('business_units').where('id', localBuId).del();
  });

  test('lista ativos apenas da BU ativa', async () => {
    const [otherB] = await db('business_units').insert({ name: 'BU Other List', code: 'AVLST9' });
    const resultSelf = await AtivosService.listAtivos(localBuId, {});
    const resultOther = await AtivosService.listAtivos(otherB, {});
    expect(resultSelf.total).toBeGreaterThanOrEqual(3);
    expect(resultOther.total).toBe(0);
    await db('business_units').where('id', otherB).del();
  });

  test('filtra por status', async () => {
    const result = await AtivosService.listAtivos(localBuId, { status: 'INATIVO' });
    expect(result.data.every((r: any) => r.status === 'INATIVO')).toBe(true);
  });

  test('filtra por fabricante_id', async () => {
    const result = await AtivosService.listAtivos(localBuId, { fabricante_id: lFabId });
    expect(result.data.every((r: any) => r.fabricante_id === lFabId)).toBe(true);
  });

  test('filtra por modelo_id', async () => {
    const result = await AtivosService.listAtivos(localBuId, { modelo_id: lModId });
    expect(result.data.every((r: any) => r.modelo_id === lModId)).toBe(true);
  });

  test('busca por descricao', async () => {
    const result = await AtivosService.listAtivos(localBuId, { search: 'Alpha' });
    expect(result.data.length).toBeGreaterThan(0);
    expect(result.data.some((r: any) => r.descricao === 'Ativo Alpha')).toBe(true);
  });

  test('busca por numero_serie', async () => {
    const result = await AtivosService.listAtivos(localBuId, { search: 'SN-BETA' });
    expect(result.data.some((r: any) => r.numero_serie === 'SN-BETA')).toBe(true);
  });

  test('busca por patrimonio', async () => {
    const result = await AtivosService.listAtivos(localBuId, { search: 'PAT-GAMMA' });
    expect(result.data.some((r: any) => r.patrimonio === 'PAT-GAMMA')).toBe(true);
  });

  test('retorna nomes dos relacionamentos', async () => {
    const result = await AtivosService.listAtivos(localBuId, {});
    const first = result.data[0];
    expect(first).toHaveProperty('fabricante_nome');
    expect(first).toHaveProperty('tecnologia_nome');
    expect(first).toHaveProperty('modelo_nome');
    expect(first).toHaveProperty('tipo_ativo_nome');
  });
});

// ─── EDIÇÃO ───────────────────────────────────────────────────────────────────

describe('Ativos - Edição', () => {
  let localBuId: number;
  let lFabId: number;
  let lTecId: number;
  let lTaId: number;
  let lModId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Ativos Edit', code: 'AVEDT1' });
    localBuId = b;
    const [f] = await db('fabricantes').insert({ business_unit_id: localBuId, nome: 'FabEdit', status: 'ATIVO' });
    lFabId = f;
    const [t] = await db('tecnologias').insert({ business_unit_id: localBuId, nome: 'TecEdit', status: 'ATIVO' });
    lTecId = t;
    const [ta] = await db('tipos_ativo').insert({ business_unit_id: localBuId, nome: 'TipoEdit', status: 'ATIVO' });
    lTaId = ta;
    const [m] = await db('modelos_ativo').insert({ business_unit_id: localBuId, fabricante_id: lFabId, tecnologia_id: lTecId, tipo_ativo_id: lTaId, nome: 'ModEdit', status: 'ATIVO' });
    lModId = m;
  });

  afterAll(async () => {
    await db('ativos').where('business_unit_id', localBuId).del();
    await db('modelos_ativo').where('business_unit_id', localBuId).del();
    await db('fabricantes').where('business_unit_id', localBuId).del();
    await db('tecnologias').where('business_unit_id', localBuId).del();
    await db('tipos_ativo').where('business_unit_id', localBuId).del();
    await db('business_units').where('id', localBuId).del();
  });

  test('edita ativo com sucesso', async () => {
    const { id } = await db('ativos').insert({ business_unit_id: localBuId, descricao: 'Before', fabricante_id: lFabId, tecnologia_id: lTecId, modelo_id: lModId, tipo_ativo_id: lTaId, status: 'ATIVO' }).then(async ([rowId]) => ({ id: rowId }));
    await AtivosService.updateAtivo(id, localBuId, { descricao: 'After' }, actorId);
    const updated = await AtivosService.getAtivoById(id, localBuId);
    expect(updated.descricao).toBe('After');
  });

  test('impede editar ativo de outra BU', async () => {
    const [otherB] = await db('business_units').insert({ name: 'BU Other Edit', code: 'AVEDT9' });
    const [rowId] = await db('ativos').insert({ business_unit_id: localBuId, descricao: 'OwnAtivo', fabricante_id: lFabId, tecnologia_id: lTecId, modelo_id: lModId, tipo_ativo_id: lTaId, status: 'ATIVO' });
    await expect(
      AtivosService.updateAtivo(rowId, otherB, { descricao: 'Hack' }, actorId)
    ).rejects.toMatchObject({ message: 'Ativo não encontrado.' });
    await db('business_units').where('id', otherB).del();
  });
});

// ─── INATIVAÇÃO ───────────────────────────────────────────────────────────────

describe('Ativos - Inativação', () => {
  let localBuId: number;
  let lFabId: number;
  let lTecId: number;
  let lTaId: number;
  let lModId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Ativos Del', code: 'AVDLT1' });
    localBuId = b;
    const [f] = await db('fabricantes').insert({ business_unit_id: localBuId, nome: 'FabDel', status: 'ATIVO' });
    lFabId = f;
    const [t] = await db('tecnologias').insert({ business_unit_id: localBuId, nome: 'TecDel', status: 'ATIVO' });
    lTecId = t;
    const [ta] = await db('tipos_ativo').insert({ business_unit_id: localBuId, nome: 'TipoDel', status: 'ATIVO' });
    lTaId = ta;
    const [m] = await db('modelos_ativo').insert({ business_unit_id: localBuId, fabricante_id: lFabId, tecnologia_id: lTecId, tipo_ativo_id: lTaId, nome: 'ModDel', status: 'ATIVO' });
    lModId = m;
  });

  afterAll(async () => {
    await db('ativos').where('business_unit_id', localBuId).del();
    await db('modelos_ativo').where('business_unit_id', localBuId).del();
    await db('fabricantes').where('business_unit_id', localBuId).del();
    await db('tecnologias').where('business_unit_id', localBuId).del();
    await db('tipos_ativo').where('business_unit_id', localBuId).del();
    await db('business_units').where('id', localBuId).del();
  });

  test('inativa ativo (soft delete)', async () => {
    const [rowId] = await db('ativos').insert({ business_unit_id: localBuId, descricao: 'ToDelete', fabricante_id: lFabId, tecnologia_id: lTecId, modelo_id: lModId, tipo_ativo_id: lTaId, status: 'ATIVO' });
    await AtivosService.deleteAtivo(rowId, localBuId, actorId);
    await expect(
      AtivosService.getAtivoById(rowId, localBuId)
    ).rejects.toMatchObject({ message: 'Ativo não encontrado.' });
  });

  test('registro permanece no banco após soft delete (deleted_at preenchido)', async () => {
    const [rowId] = await db('ativos').insert({ business_unit_id: localBuId, descricao: 'SoftCheck', fabricante_id: lFabId, tecnologia_id: lTecId, modelo_id: lModId, tipo_ativo_id: lTaId, status: 'ATIVO' });
    await AtivosService.deleteAtivo(rowId, localBuId, actorId);
    const raw = await db('ativos').where('id', rowId).first();
    expect(raw.deleted_at).not.toBeNull();
    expect(raw.status).toBe('BAIXADO');
  });

  test('bloqueia inativação se ativo tem ciclo ativo', async () => {
    const [rowId] = await db('ativos').insert({ business_unit_id: localBuId, descricao: 'WithCycle', fabricante_id: lFabId, tecnologia_id: lTecId, modelo_id: lModId, tipo_ativo_id: lTaId, status: 'ATIVO' });

    // Insert a fake active cycle
    const [cycleId] = await db('base_instalada_ciclos').insert({
      business_unit_id: localBuId,
      ciclo_codigo: `CYCLE-TEST-${rowId}`,
      ativo_id: rowId,
      situacao: 'ATIVO',
      data_inicio: '2026-01-01'
    });

    await expect(
      AtivosService.deleteAtivo(rowId, localBuId, actorId)
    ).rejects.toMatchObject({ message: expect.stringContaining('ciclo ativo') });

    await db('base_instalada_ciclos').where('id', cycleId).del();
  });
});
