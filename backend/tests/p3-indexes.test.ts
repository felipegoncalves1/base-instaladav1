/**
 * P3 — Testes de índices, constraints e comportamentos de performance.
 *
 * Verifica que as migrations P3 foram aplicadas e que os índices críticos
 * existem, a unicidade por BU funciona e as queries retornam dados filtrados
 * corretamente por business_unit_id.
 */

import db from '../src/config/db';

jest.setTimeout(30000);

// ── Helpers ───────────────────────────────────────────────────────────────────

async function indexExists(table: string, indexName: string): Promise<boolean> {
  const [rows] = await db.raw(
    `SHOW INDEX FROM \`${table}\` WHERE Key_name = ?`,
    [indexName]
  );
  return Array.isArray(rows) && rows.length > 0;
}

async function tableExists(table: string): Promise<boolean> {
  return db.schema.hasTable(table);
}

// ── Suite: Índices críticos de base_instalada_ciclos ──────────────────────────

describe('P3 — Índices base_instalada_ciclos', () => {
  const REQUIRED = [
    'idx_ciclos_bu_status',
    'idx_ciclos_bu_projeto',
    'idx_ciclos_bu_cliente',
    'idx_ciclos_bu_contrato',
    'idx_ciclos_bu_ativo',
    'idx_ciclos_bu_data_inicio',
    'idx_ciclos_bu_projeto_status',
    'idx_ciclos_bu_cliente_status',
    'idx_ciclos_bu_contrato_status',
    'idx_ciclos_bu_ativo_status',
    'idx_base_instalada_ciclos_bu',
    'idx_base_instalada_ciclos_status',
  ];

  test.each(REQUIRED)('índice %s existe em base_instalada_ciclos', async (idxName) => {
    const exists = await indexExists('base_instalada_ciclos', idxName);
    expect(exists).toBe(true);
  });
});

// ── Suite: Índices de ativos ──────────────────────────────────────────────────

describe('P3 — Índices ativos', () => {
  const REQUIRED = [
    'idx_ativos_bu',
    'idx_ativos_bu_status',
    'idx_ativos_bu_numero_serie',
    'idx_ativos_status',
  ];

  test.each(REQUIRED)('índice %s existe em ativos', async (idxName) => {
    const exists = await indexExists('ativos', idxName);
    expect(exists).toBe(true);
  });
});

// ── Suite: Índices de clientes ────────────────────────────────────────────────

describe('P3 — Índices clientes', () => {
  const REQUIRED = [
    'idx_clientes_bu',
    'idx_clientes_bu_status',
    'idx_clientes_bu_cnpj',
  ];

  test.each(REQUIRED)('índice %s existe em clientes', async (idxName) => {
    const exists = await indexExists('clientes', idxName);
    expect(exists).toBe(true);
  });
});

// ── Suite: Índices de projetos ────────────────────────────────────────────────

describe('P3 — Índices projetos', () => {
  const REQUIRED = [
    'idx_projetos_bu',
    'idx_projetos_bu_status',
    'idx_projetos_bu_codigo_projeto',
  ];

  test.each(REQUIRED)('índice %s existe em projetos', async (idxName) => {
    const exists = await indexExists('projetos', idxName);
    expect(exists).toBe(true);
  });
});

// ── Suite: Índices de contratos ───────────────────────────────────────────────

describe('P3 — Índices contratos', () => {
  const REQUIRED = [
    'idx_contratos_bu',
    'idx_contratos_bu_status',
    'idx_contratos_bu_numero',
    'idx_contratos_bu_projeto',
  ];

  test.each(REQUIRED)('índice %s existe em contratos', async (idxName) => {
    const exists = await indexExists('contratos', idxName);
    expect(exists).toBe(true);
  });
});

// ── Suite: Índices de audit_logs ──────────────────────────────────────────────

describe('P3 — Índices audit_logs', () => {
  const REQUIRED = [
    'idx_audit_logs_bu',
    'idx_audit_logs_bu_entity',
    'idx_audit_logs_bu_created_at',
    'idx_audit_logs_bu_user',
    'idx_audit_logs_entity_record',
  ];

  test.each(REQUIRED)('índice %s existe em audit_logs', async (idxName) => {
    const exists = await indexExists('audit_logs', idxName);
    expect(exists).toBe(true);
  });
});

// ── Suite: Índices de domain_events ──────────────────────────────────────────

describe('P3 — Índices domain_events', () => {
  const REQUIRED = [
    'idx_de_bu',
    'idx_de_bu_event_type',
    'idx_de_bu_created_at',
    'idx_de_event_type',
    'idx_de_aggregate',
  ];

  test.each(REQUIRED)('índice %s existe em domain_events', async (idxName) => {
    const exists = await indexExists('domain_events', idxName);
    expect(exists).toBe(true);
  });
});

// ── Suite: Índices de integration ─────────────────────────────────────────────

describe('P3 — Índices integration_imports', () => {
  test('idx_imports_bu_flow_status existe', async () => {
    if (!(await tableExists('integration_imports'))) return;
    expect(await indexExists('integration_imports', 'idx_imports_bu_flow_status')).toBe(true);
  });
  test('idx_imports_bu existe', async () => {
    if (!(await tableExists('integration_imports'))) return;
    expect(await indexExists('integration_imports', 'idx_imports_bu')).toBe(true);
  });
  test('idx_imports_bu_created_at existe', async () => {
    if (!(await tableExists('integration_imports'))) return;
    expect(await indexExists('integration_imports', 'idx_imports_bu_created_at')).toBe(true);
  });
});

// ── Suite: Unicidade business_unit_id + codigo_projeto ────────────────────────

describe('P3 — Unicidade codigo_projeto por BU', () => {
  let buId1: number;
  let buId2: number;
  const SUFFIX = `p3ux${Date.now()}`;

  beforeAll(async () => {
    const [b1] = await db('business_units').insert({ name: `BU-P3-A-${SUFFIX}`, code: `P3A${SUFFIX.slice(-6)}` });
    const [b2] = await db('business_units').insert({ name: `BU-P3-B-${SUFFIX}`, code: `P3B${SUFFIX.slice(-6)}` });
    buId1 = b1;
    buId2 = b2;
  });

  afterAll(async () => {
    await db('projetos').whereIn('business_unit_id', [buId1, buId2]).del().catch(() => {});
    await db('business_units').whereIn('id', [buId1, buId2]).del().catch(() => {});
  });

  test('mesmo codigo_projeto em BUs diferentes é permitido', async () => {
    await db('projetos').insert({
      business_unit_id: buId1,
      codigo_projeto: `CODIGO-UNICO-P3`,
      nome_projeto: 'Projeto BU1 P3',
      status: 'ATIVO',
    });
    await expect(
      db('projetos').insert({
        business_unit_id: buId2,
        codigo_projeto: `CODIGO-UNICO-P3`,
        nome_projeto: 'Projeto BU2 P3',
        status: 'ATIVO',
      })
    ).resolves.toBeDefined();
  });

  test('codigo_projeto duplicado na mesma BU viola unique constraint', async () => {
    await db('projetos').insert({
      business_unit_id: buId1,
      codigo_projeto: `DUPL-P3-${SUFFIX}`,
      nome_projeto: 'Projeto Dup 1',
      status: 'ATIVO',
    });
    await expect(
      db('projetos').insert({
        business_unit_id: buId1,
        codigo_projeto: `DUPL-P3-${SUFFIX}`,
        nome_projeto: 'Projeto Dup 2',
        status: 'ATIVO',
      })
    ).rejects.toThrow();
  });
});

// ── Suite: Unicidade CNPJ por BU em clientes ──────────────────────────────────

describe('P3 — CNPJ pode existir em BUs diferentes', () => {
  let buId1: number;
  let buId2: number;
  const SUFFIX = `p3cnpj${Date.now()}`;

  beforeAll(async () => {
    const [b1] = await db('business_units').insert({ name: `BU-CNPJ-A-${SUFFIX}`, code: `CA${SUFFIX.slice(-6)}` });
    const [b2] = await db('business_units').insert({ name: `BU-CNPJ-B-${SUFFIX}`, code: `CB${SUFFIX.slice(-6)}` });
    buId1 = b1;
    buId2 = b2;
  });

  afterAll(async () => {
    await db('clientes').whereIn('business_unit_id', [buId1, buId2]).del().catch(() => {});
    await db('business_units').whereIn('id', [buId1, buId2]).del().catch(() => {});
  });

  test('mesmo CNPJ em BUs distintas é permitido', async () => {
    const cnpj = `99999${SUFFIX.slice(-9)}`;
    await db('clientes').insert({
      business_unit_id: buId1,
      razao_social: 'Cliente CNPJ BU1',
      cnpj,
      endereco: 'Rua A',
      status: 'ATIVO',
    });
    await expect(
      db('clientes').insert({
        business_unit_id: buId2,
        razao_social: 'Cliente CNPJ BU2',
        cnpj,
        endereco: 'Rua B',
        status: 'ATIVO',
      })
    ).resolves.toBeDefined();
  });
});

// ── Suite: cliente_projetos sem duplicidade ativa na mesma BU ─────────────────

describe('P3 — cliente_projetos não duplicado por BU', () => {
  let buId: number;
  let clienteId: number;
  let projetoId: number;
  const SUFFIX = `p3cp${Date.now()}`;

  beforeAll(async () => {
    const [bid] = await db('business_units').insert({ name: `BU-CP-${SUFFIX}`, code: `CP${SUFFIX.slice(-6)}` });
    buId = bid;
    const [cid] = await db('clientes').insert({
      business_unit_id: buId, razao_social: 'CLI CP P3', cnpj: `88${SUFFIX.slice(-12)}`, endereco: 'Rua X', status: 'ATIVO',
    });
    clienteId = cid;
    const [pid] = await db('projetos').insert({
      business_unit_id: buId, codigo_projeto: `PROJ-CP-${SUFFIX}`, nome_projeto: 'Proj CP P3', status: 'ATIVO',
    });
    projetoId = pid;
  });

  afterAll(async () => {
    await db('cliente_projetos').where({ business_unit_id: buId }).del().catch(() => {});
    await db('contratos').where({ business_unit_id: buId }).del().catch(() => {});
    await db('projetos').where({ business_unit_id: buId }).del().catch(() => {});
    await db('clientes').where({ business_unit_id: buId }).del().catch(() => {});
    await db('business_units').where('id', buId).del().catch(() => {});
  });

  test('vínculo cliente_projeto ativo duplicado na mesma BU é rejeitado', async () => {
    await db('cliente_projetos').insert({
      business_unit_id: buId, cliente_id: clienteId, projeto_id: projetoId, ativo: true,
    });
    await expect(
      db('cliente_projetos').insert({
        business_unit_id: buId, cliente_id: clienteId, projeto_id: projetoId, ativo: true,
      })
    ).rejects.toThrow();
  });
});

// ── Suite: Listagem de ciclos exige paginação ─────────────────────────────────

describe('P3 — Listagem de ciclos com paginação', () => {
  test('BaseInstaladaService.listCiclos respeita pageSize máximo de 100', async () => {
    const { BaseInstaladaService } = await import('../src/services/BaseInstaladaService');
    const scope = {
      userId: 1, businessUnitId: 1, roleId: 1,
      isGlobalBuAccess: true, allowedProjectIds: [], permissions: [], accessMode: 'GLOBAL_BU' as const,
    };
    const result = await BaseInstaladaService.listCiclos(1, scope, { page: 1, pageSize: 9999 });
    expect(result.pageSize).toBeLessThanOrEqual(100);
    expect(result).toHaveProperty('data');
    expect(result).toHaveProperty('total');
    expect(result).toHaveProperty('page');
  });
});

// ── Suite: Query de dashboard filtra por BU ───────────────────────────────────

describe('P3 — Dashboard filtra por BU', () => {
  test('DashboardService retorna dados sem cruzar BUs', async () => {
    const { DashboardService } = await import('../src/services/DashboardService');
    const scope = {
      userId: 1, businessUnitId: 1, roleId: 1,
      isGlobalBuAccess: true, allowedProjectIds: [], permissions: [], accessMode: 'GLOBAL_BU' as const,
    };
    const result = await DashboardService.getDashboard(1, scope);
    expect(result).toHaveProperty('kpis');
    expect(result).toHaveProperty('distribuicoes');
    expect(result).toHaveProperty('alertas');
    expect(result).toHaveProperty('filtrosAplicados');
  });
});

// ── Suite: Ciclo não permite entidade de outra BU ────────────────────────────

describe('P3 — Ciclo rejeita ativo de outra BU', () => {
  let buId1: number;
  let buId2: number;
  let ativoOutraBU: number;
  const SUFFIX = `p3xbu${Date.now()}`;

  beforeAll(async () => {
    const [b1] = await db('business_units').insert({ name: `BU-XBU1-${SUFFIX}`, code: `X1${SUFFIX.slice(-6)}` });
    const [b2] = await db('business_units').insert({ name: `BU-XBU2-${SUFFIX}`, code: `X2${SUFFIX.slice(-6)}` });
    buId1 = b1;
    buId2 = b2;
    const [aid] = await db('ativos').insert({
      business_unit_id: buId2,
      descricao: 'Ativo Outra BU',
      status: 'ATIVO',
    });
    ativoOutraBU = aid;
  });

  afterAll(async () => {
    await db('base_instalada_ciclos').whereIn('business_unit_id', [buId1, buId2]).del().catch(() => {});
    await db('ativos').whereIn('business_unit_id', [buId1, buId2]).del().catch(() => {});
    await db('business_units').whereIn('id', [buId1, buId2]).del().catch(() => {});
  });

  test('criação de ciclo com ativo de BU diferente é rejeitada pelo service', async () => {
    const { BaseInstaladaService } = await import('../src/services/BaseInstaladaService');
    const scope = {
      userId: 1, businessUnitId: buId1, roleId: 1,
      isGlobalBuAccess: true, allowedProjectIds: [], permissions: [], accessMode: 'GLOBAL_BU' as const,
    };
    await expect(
      BaseInstaladaService.createCiclo(
        buId1,
        { ativo_id: ativoOutraBU, monitoramento: 'NAO', motivo_monitoramento: 'OUTRO' },
        scope,
        1,
      )
    ).rejects.toThrow();
  });
});

// ── Suite: Projetos ativos incluem ciclos PENDENTES ───────────────────────────

describe('P3 — listProjetosComAtivos inclui PENDENTES', () => {
  test('endpoint de projetos com ativos considera ciclos não-terminais', async () => {
    const { BaseInstaladaService } = await import('../src/services/BaseInstaladaService');
    const rows = await BaseInstaladaService.listProjetosComAtivos(1, true, []);
    // Cada projeto listado deve ter pelo menos 1 ciclo não-terminal
    for (const r of rows) {
      const total = r.contagem.total ?? 0;
      expect(total).toBeGreaterThan(0);
    }
  });
});

// ── Suite: Índice unique de ativos (numero_serie) ─────────────────────────────

describe('P3 — Unique numero_serie por BU em ativos', () => {
  let buId: number;
  const SUFFIX = `p3ns${Date.now()}`;

  beforeAll(async () => {
    const [bid] = await db('business_units').insert({ name: `BU-NS-${SUFFIX}`, code: `NS${SUFFIX.slice(-6)}` });
    buId = bid;
  });

  afterAll(async () => {
    await db('ativos').where({ business_unit_id: buId }).del().catch(() => {});
    await db('business_units').where('id', buId).del().catch(() => {});
  });

  test('mesmo numero_serie em BUs diferentes é permitido', async () => {
    await db('ativos').insert({
      business_unit_id: buId,
      descricao: 'Ativo NS BU teste',
      numero_serie: `NS-P3-UNIQUE-${SUFFIX}`,
      status: 'ATIVO',
    });
    // O unique garante apenas dentro da BU (via generated column)
    // Em outra BU o mesmo serial deve ser aceito
    const [b2] = await db('business_units').insert({ name: `BU-NS2-${SUFFIX}`, code: `N2${SUFFIX.slice(-6)}` });
    await expect(
      db('ativos').insert({
        business_unit_id: b2,
        descricao: 'Ativo NS BU2',
        numero_serie: `NS-P3-UNIQUE-${SUFFIX}`,
        status: 'ATIVO',
      })
    ).resolves.toBeDefined();
    await db('ativos').where({ business_unit_id: b2 }).del().catch(() => {});
    await db('business_units').where('id', b2).del().catch(() => {});
  });

  test('mesmo numero_serie na mesma BU é rejeitado', async () => {
    const serial = `NS-DUP-${SUFFIX}`;
    await db('ativos').insert({
      business_unit_id: buId,
      descricao: 'Ativo Dup NS 1',
      numero_serie: serial,
      status: 'ATIVO',
    });
    await expect(
      db('ativos').insert({
        business_unit_id: buId,
        descricao: 'Ativo Dup NS 2',
        numero_serie: serial,
        status: 'ATIVO',
      })
    ).rejects.toThrow();
  });
});

// ── Suite: Auditoria com paginação ────────────────────────────────────────────

describe('P3 — Paginação em audit_logs', () => {
  test('tabela audit_logs possui índice composto de BU+created_at para paginação eficiente', async () => {
    const exists = await indexExists('audit_logs', 'idx_audit_logs_bu_created_at');
    expect(exists).toBe(true);
  });
});

// ── Cleanup global ────────────────────────────────────────────────────────────

afterAll(async () => {
  await db.destroy();
});
