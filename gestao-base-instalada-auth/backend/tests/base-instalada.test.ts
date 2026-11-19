import { BaseInstaladaService } from '../src/services/BaseInstaladaService';
import { ClientesService } from '../src/services/ClientesService';
import db from '../src/config/db';
import type { OperationalScope } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

const actorId = 1;

// ─── Helpers ─────────────────────────────────────────────────────────────────

function makeScope(buId: number, overrides: Partial<OperationalScope> = {}): OperationalScope {
  return {
    userId: actorId,
    businessUnitId: buId,
    roleId: 10,
    isGlobalBuAccess: true,
    allowedProjectIds: [],
    permissions: [],
    accessMode: 'GLOBAL_BU',
    ...overrides
  };
}

// ─── Shared fixture ───────────────────────────────────────────────────────────

interface Fixture {
  buId: number;
  otherBuId: number;
  ativoId: number;
  ativo2Id: number;
  clienteId: number;
  projetoId: number;
  contratoId: number;
  fabricanteId: number;
  tecnologiaId: number;
  tipoAtivoId: number;
  modeloId: number;
}

async function buildFixture(prefix: string): Promise<Fixture> {
  const stale = await db('business_units').whereIn('code', [`BIBU${prefix.slice(0,4).toUpperCase()}`, `BIOTH${prefix.slice(0,3).toUpperCase()}`]).select('id');
  if (stale.length > 0) {
    const ids = stale.map((r: any) => r.id);
    await db('audit_logs').where('entity', 'base_instalada_ciclos').whereIn('record_id',
      db('base_instalada_ciclos').whereIn('business_unit_id', ids).select('id')
    ).del().catch(() => {});
    await db('ciclo_status_history').whereIn('ciclo_id',
      db('base_instalada_ciclos').whereIn('business_unit_id', ids).select('id')
    ).del().catch(() => {});
    await db('base_instalada_ciclos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('cliente_contratos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('cliente_projetos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('contratos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('clientes').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('projetos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('ativos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('modelos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('tipos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('tecnologias').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('fabricantes').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('business_units').whereIn('id', ids).del().catch(() => {});
  }

  const [buId] = await db('business_units').insert({ name: `BU BI ${prefix}`, code: `BIBU${prefix.slice(0, 4).toUpperCase()}` });
  const [otherBuId] = await db('business_units').insert({ name: `BU BI OTHER ${prefix}`, code: `BIOTH${prefix.slice(0, 3).toUpperCase()}` });

  const [fabricanteId] = await db('fabricantes').insert({ business_unit_id: buId, nome: `Fab ${prefix}`, status: 'ATIVO' });
  const [tecnologiaId] = await db('tecnologias').insert({ business_unit_id: buId, nome: `Tec ${prefix}`, status: 'ATIVO' });
  const [tipoAtivoId] = await db('tipos_ativo').insert({ business_unit_id: buId, nome: `Tipo ${prefix}`, status: 'ATIVO' });
  const [modeloId] = await db('modelos_ativo').insert({
    business_unit_id: buId,
    fabricante_id: fabricanteId,
    tecnologia_id: tecnologiaId,
    tipo_ativo_id: tipoAtivoId,
    nome: `Modelo ${prefix}`,
    status: 'ATIVO'
  });

  const [ativoId] = await db('ativos').insert({
    business_unit_id: buId,
    descricao: `Ativo ${prefix}`,
    numero_serie: `SN-${prefix}-001`,
    fabricante_id: fabricanteId,
    tecnologia_id: tecnologiaId,
    modelo_id: modeloId,
    tipo_ativo_id: tipoAtivoId,
    status: 'ATIVO'
  });

  const [ativo2Id] = await db('ativos').insert({
    business_unit_id: buId,
    descricao: `Ativo2 ${prefix}`,
    numero_serie: `SN-${prefix}-002`,
    fabricante_id: fabricanteId,
    tecnologia_id: tecnologiaId,
    modelo_id: modeloId,
    tipo_ativo_id: tipoAtivoId,
    status: 'ATIVO'
  });

  const [projetoId] = await db('projetos').insert({
    business_unit_id: buId,
    codigo_projeto: `PJ-BI-${prefix}`,
    nome_projeto: `Projeto ${prefix}`,
    status: 'ATIVO'
  });

  const [clienteId] = await db('clientes').insert({
    business_unit_id: buId,
    razao_social: `Cliente ${prefix} SA`,
    cnpj: `${prefix.padStart(14, '0').slice(0, 14)}`,
    endereco: `Rua ${prefix}, 100`,
    status: 'ATIVO'
  });

  const [contratoId] = await db('contratos').insert({
    business_unit_id: buId,
    projeto_id: projetoId,
    numero_contrato: `CTR-BI-${prefix}`,
    tipo: 'CONTRATO',
    status: 'ATIVO'
  });

  await db('cliente_projetos').insert({
    business_unit_id: buId,
    cliente_id: clienteId,
    projeto_id: projetoId,
    ativo: true
  });

  await db('cliente_contratos').insert({
    business_unit_id: buId,
    cliente_id: clienteId,
    contrato_id: contratoId,
    ativo: true
  });

  return { buId, otherBuId, ativoId, ativo2Id, clienteId, projetoId, contratoId, fabricanteId, tecnologiaId, tipoAtivoId, modeloId };
}

async function destroyFixture(f: Fixture): Promise<void> {
  await db('audit_logs').where('entity', 'base_instalada_ciclos').whereIn('record_id', function() {
    this.select('id').from('base_instalada_ciclos').whereIn('business_unit_id', [f.buId, f.otherBuId]);
  }).del().catch(() => {});
  await db('ciclo_status_history').whereIn('ciclo_id', function() {
    this.select('id').from('base_instalada_ciclos').whereIn('business_unit_id', [f.buId, f.otherBuId]);
  }).del().catch(() => {});
  await db('base_instalada_ciclos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('cliente_contratos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('cliente_projetos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('contratos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('clientes').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('projetos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('ativos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('modelos_ativo').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('tipos_ativo').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('tecnologias').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('fabricantes').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('business_units').whereIn('id', [f.buId, f.otherBuId]).del();
}

afterAll(async () => {
  await db.destroy();
});

// ─── Criação ──────────────────────────────────────────────────────────────────

describe('BaseInstalada - Criação', () => {
  let f: Fixture;

  beforeAll(async () => { f = await buildFixture('CRT'); });
  afterAll(async () => { await destroyFixture(f); });

  const scope = () => makeScope(f.buId);

  test('cria ciclo com sucesso', async () => {
    const result = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: f.ativoId,
      cliente_id: f.clienteId,
      projeto_id: f.projetoId,
      contrato_id: f.contratoId,
      monitoramento: 'SIM',
      status: 'PENDENTE',
    }, scope(), actorId);

    expect(result).toHaveProperty('id');
    expect(result).toHaveProperty('ciclo_codigo');
    expect(result.id).toBeGreaterThan(0);
  });

  test('gera ciclo_codigo automaticamente no formato BI-YYYY-NNNNNN', async () => {
    const result = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: f.ativo2Id,
      monitoramento: 'SIM',
      status: 'PENDENTE',
    }, scope(), actorId);

    expect(result.ciclo_codigo).toMatch(/^BI-\d{4}-\d{6}$/);
  });

  test('falha se ativo não existe', async () => {
    await expect(
      BaseInstaladaService.createCiclo(f.buId, {
        ativo_id: 999999,
        monitoramento: 'SIM',
      }, scope(), actorId)
    ).rejects.toMatchObject({ message: 'Ativo não encontrado ou não pertence à Business Unit ativa.' });
  });

  test('falha se monitoramento=NAO sem motivo', async () => {
    const [aId] = await db('ativos').insert({
      business_unit_id: f.buId,
      descricao: 'Ativo Monit',
      fabricante_id: f.fabricanteId,
      tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId,
      tipo_ativo_id: f.tipoAtivoId,
      status: 'ATIVO'
    });
    await expect(
      BaseInstaladaService.createCiclo(f.buId, {
        ativo_id: aId,
        monitoramento: 'NAO',
      }, scope(), actorId)
    ).rejects.toMatchObject({ message: 'Motivo de monitoramento é obrigatório quando monitoramento = NAO.' });
    await db('ativos').where({ id: aId }).del();
  });

  test('falha se ativo pertence a outra BU', async () => {
    const [aOther] = await db('ativos').insert({
      business_unit_id: f.otherBuId,
      descricao: 'Ativo Outra BU',
      status: 'ATIVO'
    });
    await expect(
      BaseInstaladaService.createCiclo(f.buId, {
        ativo_id: aOther,
        monitoramento: 'SIM',
      }, scope(), actorId)
    ).rejects.toMatchObject({ message: 'Ativo não encontrado ou não pertence à Business Unit ativa.' });
    await db('ativos').where({ id: aOther }).del();
  });

  test('falha se cliente pertence a outra BU', async () => {
    const [cliOther] = await db('clientes').insert({
      business_unit_id: f.otherBuId,
      razao_social: 'Cliente Outra SA',
      cnpj: '99999999999990',
      endereco: 'Rua Outra, 1',
      status: 'ATIVO'
    });
    const [aNew] = await db('ativos').insert({
      business_unit_id: f.buId,
      descricao: 'Ativo para CLI test',
      fabricante_id: f.fabricanteId,
      tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId,
      tipo_ativo_id: f.tipoAtivoId,
      status: 'ATIVO'
    });
    await expect(
      BaseInstaladaService.createCiclo(f.buId, {
        ativo_id: aNew,
        cliente_id: cliOther,
        projeto_id: f.projetoId,
        contrato_id: f.contratoId,
        monitoramento: 'SIM',
      }, scope(), actorId)
    ).rejects.toMatchObject({ message: 'Cliente não encontrado ou não pertence à Business Unit ativa.' });
    await db('ativos').where({ id: aNew }).del();
    await db('clientes').where({ id: cliOther }).del();
  });

  test('falha se projeto pertence a outra BU', async () => {
    const [pjOther] = await db('projetos').insert({
      business_unit_id: f.otherBuId,
      codigo_projeto: 'PJ-OTHER',
      nome_projeto: 'Proj Outra BU',
      status: 'ATIVO'
    });
    const [aNew] = await db('ativos').insert({
      business_unit_id: f.buId,
      descricao: 'Ativo para PJ test',
      fabricante_id: f.fabricanteId,
      tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId,
      tipo_ativo_id: f.tipoAtivoId,
      status: 'ATIVO'
    });
    await expect(
      BaseInstaladaService.createCiclo(f.buId, {
        ativo_id: aNew,
        projeto_id: pjOther,
        monitoramento: 'SIM',
      }, scope(), actorId)
    ).rejects.toMatchObject({ message: 'Projeto não encontrado ou não pertence à Business Unit ativa.' });
    await db('ativos').where({ id: aNew }).del();
    await db('projetos').where({ id: pjOther }).del();
  });

  test('falha se contrato não pertence ao projeto', async () => {
    const [pj2] = await db('projetos').insert({
      business_unit_id: f.buId, codigo_projeto: 'PJ-XCTL', nome_projeto: 'Proj X', status: 'ATIVO'
    });
    const [ctr2] = await db('contratos').insert({
      business_unit_id: f.buId, projeto_id: pj2,
      numero_contrato: 'CTR-XCTL', tipo: 'CONTRATO', status: 'ATIVO'
    });
    const [aNew] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo CTR test',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    await expect(
      BaseInstaladaService.createCiclo(f.buId, {
        ativo_id: aNew,
        cliente_id: f.clienteId,
        projeto_id: f.projetoId,
        contrato_id: ctr2,
        monitoramento: 'SIM',
      }, scope(), actorId)
    ).rejects.toMatchObject({ message: 'O contrato informado não pertence ao projeto selecionado.' });
    await db('ativos').where({ id: aNew }).del();
    await db('contratos').where({ id: ctr2 }).del();
    await db('projetos').where({ id: pj2 }).del();
  });

  test('falha se cliente não está vinculado ao projeto', async () => {
    const [aNew] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo CLIPj test',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    const [cli2] = await db('clientes').insert({
      business_unit_id: f.buId,
      razao_social: 'Cliente Sem Vínculo SA',
      cnpj: '11111111111110',
      endereco: 'Rua Nova, 1',
      status: 'ATIVO'
    });
    await expect(
      BaseInstaladaService.createCiclo(f.buId, {
        ativo_id: aNew,
        cliente_id: cli2,
        projeto_id: f.projetoId,
        contrato_id: f.contratoId,
        monitoramento: 'SIM',
      }, scope(), actorId)
    ).rejects.toMatchObject({ message: 'O cliente não está vinculado ao projeto selecionado.' });
    await db('ativos').where({ id: aNew }).del();
    await db('clientes').where({ id: cli2 }).del();
  });

  test('impede ciclo ativo duplicado para o mesmo ativo', async () => {
    const [aNew] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo Dup',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });

    await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: aNew, monitoramento: 'SIM', status: 'PENDENTE',
    }, scope(), actorId);

    await expect(
      BaseInstaladaService.createCiclo(f.buId, {
        ativo_id: aNew, monitoramento: 'SIM', status: 'PENDENTE',
      }, scope(), actorId)
    ).rejects.toMatchObject({ message: expect.stringContaining('ciclo ativo') });

    await db('base_instalada_ciclos').where({ ativo_id: aNew }).del();
    await db('ativos').where({ id: aNew }).del();
  });

  test('falha ao criar ciclo com ativo inativo', async () => {
    const [aInat] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo Inativo',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'INATIVO'
    });
    await expect(
      BaseInstaladaService.createCiclo(f.buId, {
        ativo_id: aInat, monitoramento: 'SIM',
      }, scope(), actorId)
    ).rejects.toMatchObject({ message: 'O ativo informado não está ativo.' });
    await db('ativos').where({ id: aInat }).del();
  });

  test('falha ao criar ciclo sem BU ativa', async () => {
    await expect(
      BaseInstaladaService.createCiclo(0, {
        ativo_id: f.ativoId, monitoramento: 'SIM',
      }, scope(), actorId)
    ).rejects.toMatchObject({ message: 'Business Unit ativa é obrigatória.' });
  });

  test('respeita escopo PROJECT_RESTRICTED', async () => {
    const [aNew] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo Restr',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    const restrictedScope = makeScope(f.buId, {
      accessMode: 'PROJECT_RESTRICTED',
      isGlobalBuAccess: false,
      allowedProjectIds: [999999],
    });
    await expect(
      BaseInstaladaService.createCiclo(f.buId, {
        ativo_id: aNew,
        projeto_id: f.projetoId,
        monitoramento: 'SIM',
      }, restrictedScope, actorId)
    ).rejects.toMatchObject({ message: 'Acesso não autorizado ao projeto informado.' });
    await db('ativos').where({ id: aNew }).del();
  });
});

// ─── Listagem ─────────────────────────────────────────────────────────────────

describe('BaseInstalada - Listagem', () => {
  let f: Fixture;
  let ciclo1Id: number;
  let ciclo2Id: number;

  beforeAll(async () => {
    f = await buildFixture('LST');

    const [a1] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo Lst 1',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    const [a2] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo Lst 2',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });

    const r1 = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: a1,
      cliente_id: f.clienteId, projeto_id: f.projetoId, contrato_id: f.contratoId,
      monitoramento: 'SIM', status: 'ATIVO',
    }, makeScope(f.buId), actorId);
    ciclo1Id = r1.id;

    const r2 = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: a2, monitoramento: 'NAO', motivo_monitoramento: 'REDE', status: 'PENDENTE',
    }, makeScope(f.buId), actorId);
    ciclo2Id = r2.id;
  });

  afterAll(async () => { await destroyFixture(f); });

  test('lista apenas ciclos da BU ativa', async () => {
    const result = await BaseInstaladaService.listCiclos(f.buId, makeScope(f.buId), {});
    expect(result.total).toBeGreaterThanOrEqual(2);
    result.data.forEach((c: any) => expect(Number(c.business_unit_id)).toBe(f.buId));
  });

  test('filtra por status', async () => {
    const result = await BaseInstaladaService.listCiclos(f.buId, makeScope(f.buId), { status: 'PENDENTE' });
    expect(result.data.every((c: any) => c.status === 'PENDENTE')).toBe(true);
  });

  test('filtra por cliente_id', async () => {
    const result = await BaseInstaladaService.listCiclos(f.buId, makeScope(f.buId), { cliente_id: f.clienteId });
    expect(result.data.every((c: any) => Number(c.cliente_id) === f.clienteId)).toBe(true);
  });

  test('filtra por projeto_id', async () => {
    const result = await BaseInstaladaService.listCiclos(f.buId, makeScope(f.buId), { projeto_id: f.projetoId });
    expect(result.data.every((c: any) => Number(c.projeto_id) === f.projetoId)).toBe(true);
  });

  test('filtra por contrato_id', async () => {
    const result = await BaseInstaladaService.listCiclos(f.buId, makeScope(f.buId), { contrato_id: f.contratoId });
    expect(result.data.every((c: any) => Number(c.contrato_id) === f.contratoId)).toBe(true);
  });

  test('retorna monitoramento como SIM/NAO', async () => {
    const result = await BaseInstaladaService.listCiclos(f.buId, makeScope(f.buId), {});
    result.data.forEach((c: any) => {
      expect(['SIM', 'NAO']).toContain(c.monitoramento);
    });
  });

  test('PROJECT_RESTRICTED retorna vazio se sem projetos', async () => {
    const restrictedScope = makeScope(f.buId, {
      accessMode: 'PROJECT_RESTRICTED',
      isGlobalBuAccess: false,
      allowedProjectIds: [],
    });
    const result = await BaseInstaladaService.listCiclos(f.buId, restrictedScope, {});
    expect(result.data).toHaveLength(0);
    expect(result.total).toBe(0);
  });
});

// ─── Edição ───────────────────────────────────────────────────────────────────

describe('BaseInstalada - Edição', () => {
  let f: Fixture;
  let cicloId: number;
  let encerradoCicloId: number;

  beforeAll(async () => {
    f = await buildFixture('EDT');
    const [aA] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo Edit A',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    const [aB] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo Edit B',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });

    const r1 = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: aA, monitoramento: 'SIM', status: 'PENDENTE',
    }, makeScope(f.buId), actorId);
    cicloId = r1.id;

    const r2 = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: aB, monitoramento: 'SIM', status: 'PENDENTE',
    }, makeScope(f.buId), actorId);
    encerradoCicloId = r2.id;
    await db('base_instalada_ciclos').where({ id: encerradoCicloId }).update({ situacao: 'ENCERRADO', status: 'CANCELADO' });
  });

  afterAll(async () => { await destroyFixture(f); });

  test('edita ciclo ativo com sucesso', async () => {
    await BaseInstaladaService.updateCiclo(cicloId, f.buId, {
      observacao: 'Obs atualizada',
      localizacao: 'Sala 10',
    }, makeScope(f.buId), actorId);

    const row = await db('base_instalada_ciclos').where({ id: cicloId }).first();
    expect(row.observacao).toBe('Obs atualizada');
    expect(row.localizacao).toBe('Sala 10');
  });

  test('impede editar ciclo encerrado', async () => {
    await expect(
      BaseInstaladaService.updateCiclo(encerradoCicloId, f.buId, {
        observacao: 'tentativa',
      }, makeScope(f.buId), actorId)
    ).rejects.toMatchObject({ message: 'Ciclo encerrado não pode ser alterado.' });
  });

  test('bloqueia qualquer alteração direta de status (C4: use /transicionar-status)', async () => {
    // Após C4, updateCiclo rejeita QUALQUER mudança de status — válida ou não.
    await expect(
      BaseInstaladaService.updateCiclo(cicloId, f.buId, {
        status: 'DEVOLVIDO',
      }, makeScope(f.buId), actorId)
    ).rejects.toMatchObject({ message: expect.stringContaining('transicionar-status') });
  });

  test('bloqueia transição via updateCiclo mesmo quando destino seria válido na state machine', async () => {
    // PENDENTE → EM_IMPLANTACAO é válido, mas deve ser feito via /transicionar-status
    await expect(
      BaseInstaladaService.updateCiclo(cicloId, f.buId, {
        status: 'EM_IMPLANTACAO',
      }, makeScope(f.buId), actorId)
    ).rejects.toMatchObject({ message: expect.stringContaining('transicionar-status') });
    // Status não deve ter mudado
    const row = await db('base_instalada_ciclos').where({ id: cicloId }).first();
    expect(row.status).toBe('PENDENTE');
  });

  test('monitoramento NAO sem motivo deve falhar', async () => {
    const row = await db('base_instalada_ciclos').where({ id: cicloId }).first();
    const currentMonitoramento = row.monitoramento;
    await expect(
      BaseInstaladaService.updateCiclo(cicloId, f.buId, {
        monitoramento: 'NAO',
        motivo_monitoramento: null as any,
      }, makeScope(f.buId), actorId)
    ).rejects.toMatchObject({ message: 'Motivo de monitoramento é obrigatório quando monitoramento = NAO.' });
    // reset
    void currentMonitoramento;
  });
});

// ─── Encerramento ─────────────────────────────────────────────────────────────

describe('BaseInstalada - Encerramento', () => {
  let f: Fixture;

  beforeAll(async () => { f = await buildFixture('ENC'); });
  afterAll(async () => { await destroyFixture(f); });

  async function createAtivoAndCiclo(descricao: string): Promise<{ ativoId: number; cicloId: number }> {
    const [aId] = await db('ativos').insert({
      business_unit_id: f.buId,
      descricao,
      fabricante_id: f.fabricanteId,
      tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId,
      tipo_ativo_id: f.tipoAtivoId,
      status: 'ATIVO'
    });
    const r = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: aId, monitoramento: 'SIM', status: 'PENDENTE',
    }, makeScope(f.buId), actorId);
    return { ativoId: aId, cicloId: r.id };
  }

  test('encerra ciclo como DEVOLVIDO', async () => {
    const { cicloId } = await createAtivoAndCiclo('Ativo Dev');
    await BaseInstaladaService.encerrarCiclo(cicloId, f.buId, {
      statusFinal: 'DEVOLVIDO',
      motivoEncerramento: 'Equipamento devolvido ao cliente',
      nf_devolucao: 'NF-001',
    }, makeScope(f.buId), actorId);

    const row = await db('base_instalada_ciclos').where({ id: cicloId }).first();
    expect(row.status).toBe('DEVOLVIDO');
    expect(row.situacao).toBe('ENCERRADO');
    expect(row.data_fim).not.toBeNull();
  });

  test('encerramento preenche data_fim e situacao ENCERRADO', async () => {
    const { cicloId } = await createAtivoAndCiclo('Ativo InSit');
    await BaseInstaladaService.encerrarCiclo(cicloId, f.buId, {
      statusFinal: 'INATIVO',
      motivoEncerramento: 'Contrato expirado',
    }, makeScope(f.buId), actorId);

    const row = await db('base_instalada_ciclos').where({ id: cicloId }).first();
    expect(row.situacao).toBe('ENCERRADO');
    expect(row.data_fim).toBeTruthy();
    // MySQL may return DATE as a Date object or string — normalize before comparing
    const dataFimStr = row.data_fim instanceof Date
      ? row.data_fim.toISOString().substring(0, 10)
      : String(row.data_fim).substring(0, 10);
    const today = new Date().toISOString().substring(0, 10);
    expect(dataFimStr).toBe(today);
  });

  test('permite novo ciclo para ativo após encerramento', async () => {
    const { ativoId, cicloId } = await createAtivoAndCiclo('Ativo Renew');
    await BaseInstaladaService.encerrarCiclo(cicloId, f.buId, {
      statusFinal: 'CANCELADO',
      motivoEncerramento: 'Teste de renovação',
    }, makeScope(f.buId), actorId);

    const newCiclo = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: ativoId, monitoramento: 'SIM', status: 'PENDENTE',
    }, makeScope(f.buId), actorId);
    expect(newCiclo.id).toBeGreaterThan(0);
    expect(newCiclo.ciclo_codigo).toMatch(/^BI-\d{4}-\d{6}$/);
  });

  test('impede encerrar ciclo já encerrado', async () => {
    const { cicloId } = await createAtivoAndCiclo('Ativo Dup Enc');
    await BaseInstaladaService.encerrarCiclo(cicloId, f.buId, {
      statusFinal: 'CANCELADO', motivoEncerramento: 'Primeiro encerramento',
    }, makeScope(f.buId), actorId);

    await expect(
      BaseInstaladaService.encerrarCiclo(cicloId, f.buId, {
        statusFinal: 'CANCELADO', motivoEncerramento: 'Segundo encerramento',
      }, makeScope(f.buId), actorId)
    ).rejects.toMatchObject({ message: 'Ciclo já está encerrado.' });
  });

  test('DEVOLVIDO sem nf_devolucao e sem observacao deve falhar', async () => {
    const { cicloId } = await createAtivoAndCiclo('Ativo DevSemNF');
    await expect(
      BaseInstaladaService.encerrarCiclo(cicloId, f.buId, {
        statusFinal: 'DEVOLVIDO',
        motivoEncerramento: 'Devolvido',
      }, makeScope(f.buId), actorId)
    ).rejects.toMatchObject({ message: expect.stringContaining('NF de devolução') });
  });

  test('motivo de encerramento é obrigatório', async () => {
    const { cicloId } = await createAtivoAndCiclo('Ativo SemMotivo');
    await expect(
      BaseInstaladaService.encerrarCiclo(cicloId, f.buId, {
        statusFinal: 'CANCELADO',
        motivoEncerramento: '',
      }, makeScope(f.buId), actorId)
    ).rejects.toMatchObject({ message: 'Motivo de encerramento é obrigatório.' });
  });
});

// ─── Ciclo código único ───────────────────────────────────────────────────────

describe('BaseInstalada - Código único', () => {
  let f: Fixture;

  beforeAll(async () => { f = await buildFixture('COD'); });
  afterAll(async () => { await destroyFixture(f); });

  test('dois ciclos para ativos distintos têm ciclo_codigo único', async () => {
    const [a1] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo Cod1',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    const [a2] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo Cod2',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });

    const r1 = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: a1, monitoramento: 'SIM',
    }, makeScope(f.buId), actorId);
    const r2 = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: a2, monitoramento: 'SIM',
    }, makeScope(f.buId), actorId);

    expect(r1.ciclo_codigo).not.toBe(r2.ciclo_codigo);
    expect(r1.ciclo_codigo).toMatch(/^BI-\d{4}-\d{6}$/);
    expect(r2.ciclo_codigo).toMatch(/^BI-\d{4}-\d{6}$/);

    const seq1 = parseInt(r1.ciclo_codigo.split('-')[2]);
    const seq2 = parseInt(r2.ciclo_codigo.split('-')[2]);
    expect(seq2).toBe(seq1 + 1);
  });
});

// ─── hasActiveCycle ───────────────────────────────────────────────────────────

describe('BaseInstalada - hasActiveCycle', () => {
  let f: Fixture;

  beforeAll(async () => { f = await buildFixture('HAC'); });
  afterAll(async () => { await destroyFixture(f); });

  test('retorna true quando há ciclo ativo para ativo', async () => {
    const [aId] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo HAC',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: aId, monitoramento: 'SIM',
    }, makeScope(f.buId), actorId);

    const result = await BaseInstaladaService.hasActiveCycle('ativo_id', aId);
    expect(result).toBe(true);
  });

  test('retorna false quando não há ciclo ativo', async () => {
    const [aId] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo HAC Empty',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    const result = await BaseInstaladaService.hasActiveCycle('ativo_id', aId);
    expect(result).toBe(false);
    await db('ativos').where({ id: aId }).del();
  });
});

// ─── ClientesService - listClienteProjetos ────────────────────────────────────

describe('ClientesService - listClienteProjetos', () => {
  let f: Fixture;

  beforeAll(async () => { f = await buildFixture('CPJ'); });
  afterAll(async () => { await destroyFixture(f); });

  test('retorna apenas projetos vinculados ao cliente via cliente_projetos', async () => {
    const result = await ClientesService.listClienteProjetos(f.clienteId, f.buId, makeScope(f.buId));
    expect(Array.isArray(result)).toBe(true);
    expect(result.length).toBeGreaterThanOrEqual(1);
    const projetoIds = result.map((r: any) => Number(r.projeto_id));
    expect(projetoIds).toContain(f.projetoId);
  });

  test('não retorna projeto não vinculado ao cliente', async () => {
    const [pjSemVinculo] = await db('projetos').insert({
      business_unit_id: f.buId, codigo_projeto: 'PJ-SEMV', nome_projeto: 'Sem Vínculo', status: 'ATIVO'
    });
    const result = await ClientesService.listClienteProjetos(f.clienteId, f.buId, makeScope(f.buId));
    const projetoIds = result.map((r: any) => Number(r.projeto_id));
    expect(projetoIds).not.toContain(pjSemVinculo);
    await db('projetos').where({ id: pjSemVinculo }).del();
  });

  test('PROJECT_RESTRICTED retorna vazio se projeto fora do escopo permitido', async () => {
    const restrictedScope = makeScope(f.buId, {
      accessMode: 'PROJECT_RESTRICTED',
      isGlobalBuAccess: false,
      allowedProjectIds: [999999],
    });
    const result = await ClientesService.listClienteProjetos(f.clienteId, f.buId, restrictedScope);
    expect(result).toHaveLength(0);
  });

  test('PROJECT_RESTRICTED retorna projeto se estiver em allowedProjectIds', async () => {
    const restrictedScope = makeScope(f.buId, {
      accessMode: 'PROJECT_RESTRICTED',
      isGlobalBuAccess: false,
      allowedProjectIds: [f.projetoId],
    });
    const result = await ClientesService.listClienteProjetos(f.clienteId, f.buId, restrictedScope);
    const projetoIds = result.map((r: any) => Number(r.projeto_id));
    expect(projetoIds).toContain(f.projetoId);
  });
});

// ─── ClientesService - listClienteContratos ───────────────────────────────────

describe('ClientesService - listClienteContratos', () => {
  let f: Fixture;
  let pj2: number;
  let ctr2: number;

  beforeAll(async () => {
    f = await buildFixture('CCT');
    // Create a second project + contract (NOT linked to the cliente)
    [pj2] = await db('projetos').insert({
      business_unit_id: f.buId, codigo_projeto: 'PJ-CCT2', nome_projeto: 'Projeto 2', status: 'ATIVO'
    });
    [ctr2] = await db('contratos').insert({
      business_unit_id: f.buId, projeto_id: pj2, numero_contrato: 'CTR-CCT2', tipo: 'CONTRATO', status: 'ATIVO'
    });
  });
  afterAll(async () => {
    await db('contratos').where({ id: ctr2 }).del();
    await db('projetos').where({ id: pj2 }).del();
    await destroyFixture(f);
  });

  test('retorna contratos vinculados ao cliente via cliente_contratos', async () => {
    const result = await ClientesService.listClienteContratos(f.clienteId, f.buId, makeScope(f.buId));
    expect(Array.isArray(result)).toBe(true);
    const contratoIds = result.map((r: any) => Number(r.contrato_id));
    expect(contratoIds).toContain(f.contratoId);
  });

  test('não retorna contrato não vinculado ao cliente', async () => {
    const result = await ClientesService.listClienteContratos(f.clienteId, f.buId, makeScope(f.buId));
    const contratoIds = result.map((r: any) => Number(r.contrato_id));
    expect(contratoIds).not.toContain(ctr2);
  });

  test('filtra por projeto_id e retorna apenas contratos do projeto', async () => {
    const result = await ClientesService.listClienteContratos(f.clienteId, f.buId, makeScope(f.buId), f.projetoId);
    const contratoIds = result.map((r: any) => Number(r.contrato_id));
    expect(contratoIds).toContain(f.contratoId);
    // ctr2 belongs to pj2, not f.projetoId
    expect(contratoIds).not.toContain(ctr2);
  });

  test('filtra por projeto_id diferente e retorna vazio quando não há contratos vinculados', async () => {
    // First link ctr2 to the client, then filter by pj2 — should appear
    // but if not linked at all, filter by pj2 should return empty for this client
    const result = await ClientesService.listClienteContratos(f.clienteId, f.buId, makeScope(f.buId), pj2);
    // ctr2 is not linked to cliente via cliente_contratos, so should be empty
    expect(result).toHaveLength(0);
  });
});

// ─── BaseInstalada - Troca Técnica (validações) ───────────────────────────────

describe('BaseInstalada - Troca Técnica', () => {
  let f: Fixture;

  beforeAll(async () => { f = await buildFixture('TTK'); });
  afterAll(async () => { await destroyFixture(f); });

  test('rejeita ciclo_substituto_id igual ao próprio ciclo (updateCiclo)', async () => {
    const [aId] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo TTK',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    const r = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: aId, monitoramento: 'SIM', status: 'PENDENTE',
    }, makeScope(f.buId), actorId);

    await expect(
      BaseInstaladaService.updateCiclo(r.id, f.buId, {
        troca_tecnica: 'SIM',
        ciclo_substituto_id: r.id,
      }, makeScope(f.buId), actorId)
    ).rejects.toMatchObject({ message: 'O ciclo substituto não pode ser o próprio ciclo.' });

    await db('base_instalada_ciclos').where({ id: r.id }).del();
    await db('ativos').where({ id: aId }).del();
  });

  test('rejeita ciclo_substituto encerrado (situacao != ATIVO)', async () => {
    const [a1] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo TTK Sub',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    const [a2] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo TTK Base',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });

    const sub = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: a1, monitoramento: 'SIM', status: 'PENDENTE',
    }, makeScope(f.buId), actorId);

    // Encerra o ciclo substituto para que situacao = ENCERRADO
    await db('base_instalada_ciclos').where({ id: sub.id }).update({ situacao: 'ENCERRADO', status: 'CANCELADO' });

    const base = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: a2, monitoramento: 'SIM', status: 'PENDENTE',
    }, makeScope(f.buId), actorId);

    await expect(
      BaseInstaladaService.updateCiclo(base.id, f.buId, {
        troca_tecnica: 'SIM',
        ciclo_substituto_id: sub.id,
      }, makeScope(f.buId), actorId)
    ).rejects.toMatchObject({ message: 'O ciclo substituto informado não está ativo.' });

    await db('base_instalada_ciclos').whereIn('id', [sub.id, base.id]).del();
    await db('ativos').whereIn('id', [a1, a2]).del();
  });
});

// ─── BaseInstalada - Detalhe com Histórico ────────────────────────────────────

describe('BaseInstalada - Detalhe com Histórico', () => {
  let f: Fixture;

  beforeAll(async () => { f = await buildFixture('HST'); });
  afterAll(async () => { await destroyFixture(f); });

  test('getCicloById retorna campo historico como array', async () => {
    const [aId] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo HST',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    const r = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: aId, monitoramento: 'SIM', status: 'PENDENTE',
    }, makeScope(f.buId), actorId);

    const detail = await BaseInstaladaService.getCicloById(r.id, f.buId, makeScope(f.buId));

    expect(detail).toHaveProperty('historico');
    expect(Array.isArray(detail.historico)).toBe(true);
    expect(detail.ciclo_codigo).toMatch(/^BI-\d{4}-\d{6}$/);

    await db('base_instalada_ciclos').where({ id: r.id }).del();
    await db('ativos').where({ id: aId }).del();
  });

  test('historico contém pelo menos a entrada de criação e campos mínimos', async () => {
    const [aId] = await db('ativos').insert({
      business_unit_id: f.buId, descricao: 'Ativo HST2',
      fabricante_id: f.fabricanteId, tecnologia_id: f.tecnologiaId,
      modelo_id: f.modeloId, tipo_ativo_id: f.tipoAtivoId, status: 'ATIVO'
    });
    const r = await BaseInstaladaService.createCiclo(f.buId, {
      ativo_id: aId, monitoramento: 'SIM', status: 'PENDENTE',
    }, makeScope(f.buId), actorId);

    const detail = await BaseInstaladaService.getCicloById(r.id, f.buId, makeScope(f.buId));

    expect(detail.historico.length).toBeGreaterThan(0);
    const first = detail.historico[0];
    expect(first).toHaveProperty('action');
    expect(first).toHaveProperty('result');
    expect(first).toHaveProperty('data_hora');
    expect(first).toHaveProperty('usuario');

    await db('base_instalada_ciclos').where({ id: r.id }).del();
    await db('ativos').where({ id: aId }).del();
  });
});
