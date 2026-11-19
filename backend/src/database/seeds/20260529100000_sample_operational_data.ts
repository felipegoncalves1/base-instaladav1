import type { Knex } from 'knex';

// Seed idempotente — pode ser executado múltiplas vezes com segurança.
// Cria dados de exemplo para o Dashboard e garante permissão de leitura do dashboard para todos os papéis.

async function upsertPermission(knex: Knex, moduleName: string): Promise<number> {
  const existing = await knex('permissions').where({ module_name: moduleName }).first();
  if (existing) return existing.id;
  const [id] = await knex('permissions').insert({
    module_name: moduleName,
    description: `Permissões de acesso ao módulo ${moduleName}`,
  });
  return id;
}

async function ensureRolePerm(
  knex: Knex,
  roleId: number,
  permId: number,
  canCreate: boolean,
  canRead: boolean,
  canUpdate: boolean,
  canDelete: boolean,
) {
  const existing = await knex('role_permissions')
    .where({ role_id: roleId, permission_id: permId })
    .first();
  if (!existing) {
    await knex('role_permissions').insert({
      role_id: roleId,
      permission_id: permId,
      can_create: canCreate,
      can_read: canRead,
      can_update: canUpdate,
      can_delete: canDelete,
    });
  } else {
    await knex('role_permissions')
      .where({ id: existing.id })
      .update({ can_read: canRead });
  }
}

async function findOrCreate(
  knex: Knex,
  table: string,
  where: Record<string, unknown>,
  data: Record<string, unknown> = {},
): Promise<number> {
  const existing = await knex(table).where(where).first();
  if (existing) return existing.id;
  const [id] = await knex(table).insert({ ...where, ...data });
  return id;
}

export async function seed(knex: Knex): Promise<void> {
  // ─── 1. Garantir permissão dashboard para todos os papéis ─────────────────
  const roles = await knex('roles').whereNull('deleted_at').select('id', 'name');
  const dashPermId = await upsertPermission(knex, 'dashboard');
  const baseInstPermId = await upsertPermission(knex, 'base_instalada');

  for (const role of roles) {
    const isAdmin = role.name === 'Administrador';
    await ensureRolePerm(knex, role.id, dashPermId, isAdmin, true, isAdmin, isAdmin);
    await ensureRolePerm(knex, role.id, baseInstPermId, isAdmin, true, isAdmin, isAdmin);
  }

  // ─── 2. Obter BU principal ────────────────────────────────────────────────
  const bu = await knex('business_units').whereNull('deleted_at').first();
  if (!bu) {
    console.log('Nenhuma Business Unit encontrada. Execute o seed inicial primeiro.');
    return;
  }
  const buId: number = bu.id;

  // ─── 3. Cadastros auxiliares ──────────────────────────────────────────────

  // Fabricantes
  const fabNokiaId = await findOrCreate(knex, 'fabricantes',
    { business_unit_id: buId, nome: 'Nokia' },
    { status: 'ATIVO' });
  const fabEricssonId = await findOrCreate(knex, 'fabricantes',
    { business_unit_id: buId, nome: 'Ericsson' },
    { status: 'ATIVO' });
  const fabHuaweiId = await findOrCreate(knex, 'fabricantes',
    { business_unit_id: buId, nome: 'Huawei' },
    { status: 'ATIVO' });

  // Tecnologias
  const tec4gId = await findOrCreate(knex, 'tecnologias',
    { business_unit_id: buId, nome: '4G/LTE' },
    { status: 'ATIVO' });
  const tec5gId = await findOrCreate(knex, 'tecnologias',
    { business_unit_id: buId, nome: '5G NR' },
    { status: 'ATIVO' });
  const tecFibraId = await findOrCreate(knex, 'tecnologias',
    { business_unit_id: buId, nome: 'Fibra Óptica' },
    { status: 'ATIVO' });

  // Tipos de Ativo
  const tipoRoteadorId = await findOrCreate(knex, 'tipos_ativo',
    { business_unit_id: buId, nome: 'Roteador' },
    { status: 'ATIVO' });
  const tipoSwitchId = await findOrCreate(knex, 'tipos_ativo',
    { business_unit_id: buId, nome: 'Switch' },
    { status: 'ATIVO' });
  const tipoONTId = await findOrCreate(knex, 'tipos_ativo',
    { business_unit_id: buId, nome: 'ONT/CPE' },
    { status: 'ATIVO' });

  // Modelos
  const modeloNokia4gId = await findOrCreate(knex, 'modelos_ativo',
    { business_unit_id: buId, fabricante_id: fabNokiaId, nome: 'Nokia 7750 SR' },
    { tecnologia_id: tec4gId, tipo_ativo_id: tipoRoteadorId, status: 'ATIVO' });
  const modeloNokia5gId = await findOrCreate(knex, 'modelos_ativo',
    { business_unit_id: buId, fabricante_id: fabNokiaId, nome: 'Nokia AirScale' },
    { tecnologia_id: tec5gId, tipo_ativo_id: tipoSwitchId, status: 'ATIVO' });
  const modeloEricssonId = await findOrCreate(knex, 'modelos_ativo',
    { business_unit_id: buId, fabricante_id: fabEricssonId, nome: 'Ericsson AIR 6449' },
    { tecnologia_id: tec5gId, tipo_ativo_id: tipoSwitchId, status: 'ATIVO' });
  const modeloHuaweiId = await findOrCreate(knex, 'modelos_ativo',
    { business_unit_id: buId, fabricante_id: fabHuaweiId, nome: 'Huawei EG8145V5' },
    { tecnologia_id: tecFibraId, tipo_ativo_id: tipoONTId, status: 'ATIVO' });

  // ─── 4. Ativos ────────────────────────────────────────────────────────────
  const ativos = [
    { num: 'SN-SAMPLE-001', descricao: 'Roteador Nokia SP-01', fabricante_id: fabNokiaId, modelo_id: modeloNokia4gId, tipo_ativo_id: tipoRoteadorId, tec: tec4gId, status: 'ATIVO' },
    { num: 'SN-SAMPLE-002', descricao: 'Switch Nokia SP-02', fabricante_id: fabNokiaId, modelo_id: modeloNokia5gId, tipo_ativo_id: tipoSwitchId, tec: tec5gId, status: 'ATIVO' },
    { num: 'SN-SAMPLE-003', descricao: 'Switch Nokia SP-03', fabricante_id: fabNokiaId, modelo_id: modeloNokia5gId, tipo_ativo_id: tipoSwitchId, tec: tec5gId, status: 'ATIVO' },
    { num: 'SN-SAMPLE-004', descricao: 'Antena Ericsson SP-04', fabricante_id: fabEricssonId, modelo_id: modeloEricssonId, tipo_ativo_id: tipoSwitchId, tec: tec5gId, status: 'ATIVO' },
    { num: 'SN-SAMPLE-005', descricao: 'Antena Ericsson SP-05', fabricante_id: fabEricssonId, modelo_id: modeloEricssonId, tipo_ativo_id: tipoSwitchId, tec: tec5gId, status: 'ATIVO' },
    { num: 'SN-SAMPLE-006', descricao: 'ONT Huawei SP-06', fabricante_id: fabHuaweiId, modelo_id: modeloHuaweiId, tipo_ativo_id: tipoONTId, tec: tecFibraId, status: 'ATIVO' },
    { num: 'SN-SAMPLE-007', descricao: 'ONT Huawei SP-07', fabricante_id: fabHuaweiId, modelo_id: modeloHuaweiId, tipo_ativo_id: tipoONTId, tec: tecFibraId, status: 'ATIVO' },
    { num: 'SN-SAMPLE-008', descricao: 'Roteador Nokia SP-08', fabricante_id: fabNokiaId, modelo_id: modeloNokia4gId, tipo_ativo_id: tipoRoteadorId, tec: tec4gId, status: 'INATIVO' },
    { num: 'SN-SAMPLE-009', descricao: 'Switch Ericsson SP-09', fabricante_id: fabEricssonId, modelo_id: modeloEricssonId, tipo_ativo_id: tipoSwitchId, tec: tec5gId, status: 'ATIVO' },
    { num: 'SN-SAMPLE-010', descricao: 'ONT Huawei SP-10', fabricante_id: fabHuaweiId, modelo_id: modeloHuaweiId, tipo_ativo_id: tipoONTId, tec: tecFibraId, status: 'EM_MANUTENCAO' },
  ];

  const ativoIds: number[] = [];
  for (const a of ativos) {
    const id = await findOrCreate(knex, 'ativos',
      { business_unit_id: buId, numero_serie: a.num },
      {
        descricao: a.descricao,
        fabricante_id: a.fabricante_id,
        tecnologia_id: a.tec,
        modelo_id: a.modelo_id,
        tipo_ativo_id: a.tipo_ativo_id,
        status: a.status,
      });
    ativoIds.push(id);
  }

  // ─── 5. Projetos ──────────────────────────────────────────────────────────
  const proj1Id = await findOrCreate(knex, 'projetos',
    { business_unit_id: buId, codigo_projeto: 'PJ-SAMPLE-001' },
    { nome_projeto: 'Implantação Rede 5G São Paulo', status: 'ATIVO', data_inicio: '2025-01-01' });
  const proj2Id = await findOrCreate(knex, 'projetos',
    { business_unit_id: buId, codigo_projeto: 'PJ-SAMPLE-002' },
    { nome_projeto: 'Expansão Fibra Interior SP', status: 'ATIVO', data_inicio: '2025-03-01' });
  const proj3Id = await findOrCreate(knex, 'projetos',
    { business_unit_id: buId, codigo_projeto: 'PJ-SAMPLE-003' },
    { nome_projeto: 'Manutenção Rede 4G Legacy', status: 'ATIVO', data_inicio: '2024-06-01' });

  // ─── 6. Clientes ──────────────────────────────────────────────────────────
  const cli1Id = await findOrCreate(knex, 'clientes',
    { business_unit_id: buId, cnpj: '11111111000101' },
    { razao_social: 'Telecom Brasil S.A.', nome_fantasia: 'TeleBR', endereco: 'Av. Paulista, 1000, São Paulo - SP', status: 'ATIVO' });
  const cli2Id = await findOrCreate(knex, 'clientes',
    { business_unit_id: buId, cnpj: '22222222000102' },
    { razao_social: 'Conecta Fibra Ltda.', nome_fantasia: 'Conecta', endereco: 'Rua da Consolação, 500, São Paulo - SP', status: 'ATIVO' });
  const cli3Id = await findOrCreate(knex, 'clientes',
    { business_unit_id: buId, cnpj: '33333333000103' },
    { razao_social: 'NetMob Operadora S.A.', nome_fantasia: 'NetMob', endereco: 'Av. Brigadeiro Faria Lima, 3000, São Paulo - SP', status: 'ATIVO' });

  // ─── 7. Contratos ─────────────────────────────────────────────────────────
  const ctr1Id = await findOrCreate(knex, 'contratos',
    { business_unit_id: buId, numero_contrato: 'CTR-SAMPLE-001' },
    { projeto_id: proj1Id, tipo: 'CONTRATO', descricao: 'Fornecimento equipamentos 5G SP', data_inicio: '2025-01-01', status: 'ATIVO' });
  const ctr2Id = await findOrCreate(knex, 'contratos',
    { business_unit_id: buId, numero_contrato: 'CTR-SAMPLE-002' },
    { projeto_id: proj2Id, tipo: 'CONTRATO', descricao: 'Locação ONTs Fibra Interior', data_inicio: '2025-03-01', status: 'ATIVO' });
  const ctr3Id = await findOrCreate(knex, 'contratos',
    { business_unit_id: buId, numero_contrato: 'CTR-SAMPLE-003' },
    { projeto_id: proj3Id, tipo: 'CONTRATO', descricao: 'Suporte equipamentos 4G', data_inicio: '2024-06-01', status: 'ATIVO' });
  const ctr4Id = await findOrCreate(knex, 'contratos',
    { business_unit_id: buId, numero_contrato: 'CTR-SAMPLE-004' },
    { projeto_id: proj1Id, tipo: 'ADITIVO', descricao: 'Aditivo ampliação 5G', data_inicio: '2025-06-01', status: 'ATIVO' });

  // ─── 8. Vínculos cliente x projeto / contrato ────────────────────────────
  async function linkCliProjeto(clienteId: number, projetoId: number) {
    const ex = await knex('cliente_projetos').where({ business_unit_id: buId, cliente_id: clienteId, projeto_id: projetoId }).first();
    if (!ex) await knex('cliente_projetos').insert({ business_unit_id: buId, cliente_id: clienteId, projeto_id: projetoId, ativo: true });
  }
  async function linkCliContrato(clienteId: number, contratoId: number) {
    const ex = await knex('cliente_contratos').where({ business_unit_id: buId, cliente_id: clienteId, contrato_id: contratoId }).first();
    if (!ex) await knex('cliente_contratos').insert({ business_unit_id: buId, cliente_id: clienteId, contrato_id: contratoId, ativo: true });
  }

  await linkCliProjeto(cli1Id, proj1Id);
  await linkCliProjeto(cli2Id, proj2Id);
  await linkCliProjeto(cli3Id, proj3Id);
  await linkCliContrato(cli1Id, ctr1Id);
  await linkCliContrato(cli1Id, ctr4Id);
  await linkCliContrato(cli2Id, ctr2Id);
  await linkCliContrato(cli3Id, ctr3Id);

  // ─── 9. Ciclos ────────────────────────────────────────────────────────────
  // helper: verifica se já existe ciclo por código
  async function ensureCiclo(codigo: string, dados: Record<string, unknown>) {
    const ex = await knex('base_instalada_ciclos').where({ ciclo_codigo: codigo, business_unit_id: buId }).first();
    if (ex) return;
    await knex('base_instalada_ciclos').insert({ ciclo_codigo: codigo, business_unit_id: buId, ...dados });
  }

  const today = new Date().toISOString().slice(0, 10);

  // Ciclos ATIVOS — com todos os vínculos
  await ensureCiclo('BI-SAMPLE-001', {
    ativo_id: ativoIds[0], cliente_id: cli1Id, projeto_id: proj1Id, contrato_id: ctr1Id,
    situacao: 'ATIVO', status: 'ATIVO', monitoramento: false, troca_tecnica: false,
    data_inicio: '2025-01-15', valor_amortizacao: 8500.00, saldo_residual: 6200.00,
  });
  await ensureCiclo('BI-SAMPLE-002', {
    ativo_id: ativoIds[1], cliente_id: cli1Id, projeto_id: proj1Id, contrato_id: ctr1Id,
    situacao: 'ATIVO', status: 'ATIVO', monitoramento: true, troca_tecnica: false,
    data_inicio: '2025-01-15', motivo_monitoramento: 'Instabilidade de sinal detectada',
    valor_amortizacao: 12000.00, saldo_residual: 9000.00,
  });
  await ensureCiclo('BI-SAMPLE-003', {
    ativo_id: ativoIds[2], cliente_id: cli2Id, projeto_id: proj2Id, contrato_id: ctr2Id,
    situacao: 'ATIVO', status: 'EM_IMPLANTACAO', monitoramento: false, troca_tecnica: false,
    data_inicio: '2025-03-10', valor_amortizacao: 3200.00, saldo_residual: 2800.00,
  });
  await ensureCiclo('BI-SAMPLE-004', {
    ativo_id: ativoIds[3], cliente_id: cli1Id, projeto_id: proj1Id, contrato_id: ctr4Id,
    situacao: 'ATIVO', status: 'ATIVO', monitoramento: false, troca_tecnica: false,
    data_inicio: today, valor_amortizacao: 15000.00, saldo_residual: 14000.00,
  });
  await ensureCiclo('BI-SAMPLE-005', {
    ativo_id: ativoIds[4], cliente_id: cli3Id, projeto_id: proj3Id, contrato_id: ctr3Id,
    situacao: 'ATIVO', status: 'ATIVO', monitoramento: false, troca_tecnica: false,
    data_inicio: '2024-07-01', valor_amortizacao: 9800.00, saldo_residual: 7200.00,
  });
  await ensureCiclo('BI-SAMPLE-006', {
    ativo_id: ativoIds[5], cliente_id: cli2Id, projeto_id: proj2Id, contrato_id: ctr2Id,
    situacao: 'ATIVO', status: 'ATIVO', monitoramento: false, troca_tecnica: false,
    data_inicio: '2025-04-01', valor_amortizacao: 1800.00, saldo_residual: 1600.00,
  });

  // Ciclo em devolução (nf_devolucao preenchida)
  await ensureCiclo('BI-SAMPLE-007', {
    ativo_id: ativoIds[8], cliente_id: cli3Id, projeto_id: proj3Id, contrato_id: ctr3Id,
    situacao: 'ATIVO', status: 'EM_PROCESSO_DEVOLUCAO', monitoramento: false, troca_tecnica: false,
    data_inicio: '2024-06-15', nf_devolucao: 'NF-2025-00145',
    valor_amortizacao: 7500.00, saldo_residual: 1200.00,
  });

  // Ciclo sem vínculo completo (sem contrato)
  await ensureCiclo('BI-SAMPLE-008', {
    ativo_id: ativoIds[6], cliente_id: cli2Id, projeto_id: null, contrato_id: null,
    situacao: 'ATIVO', status: 'PENDENTE', monitoramento: false, troca_tecnica: false,
    data_inicio: today,
  });

  // Ciclos ENCERRADOS — usam ativos que já tiveram ciclo ativo (ok: situacao ENCERRADO não trava unique)
  await ensureCiclo('BI-SAMPLE-009', {
    ativo_id: ativoIds[7], cliente_id: cli3Id, projeto_id: proj3Id, contrato_id: ctr3Id,
    situacao: 'ENCERRADO', status: 'DEVOLVIDO', monitoramento: false, troca_tecnica: false,
    data_inicio: '2023-01-01', data_fim: '2024-05-31',
    valor_amortizacao: 5000.00, saldo_residual: 0,
  });
  await ensureCiclo('BI-SAMPLE-010', {
    ativo_id: ativoIds[9], cliente_id: cli1Id, projeto_id: proj1Id, contrato_id: ctr1Id,
    situacao: 'ENCERRADO', status: 'DEVOLVIDO', monitoramento: false, troca_tecnica: false,
    data_inicio: '2024-01-01', data_fim: '2025-01-31',
    valor_amortizacao: 4200.00, saldo_residual: 0,
  });

  console.log(`[sample-data] Seed executado na BU "${bu.name}" (id=${buId})`);
  console.log('[sample-data] dashboard permission: garantida para todos os papéis');
  console.log('[sample-data] ativos criados/verificados:', ativoIds.length);
  console.log('[sample-data] ciclos criados/verificados: 10');
}
