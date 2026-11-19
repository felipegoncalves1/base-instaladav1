/**
 * 01_homologacao_seed.ts — Massa de dados para homologação por perfil
 *
 * SEGURO para rodar em qualquer ambiente: find-or-create em tudo.
 * NÃO apaga dados existentes.
 *
 * Execute com:
 *   node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 01_homologacao_seed.ts
 */
import type { Knex } from 'knex';
import bcrypt from 'bcrypt';

async function upsert(
  knex: Knex,
  table: string,
  where: Record<string, any>,
  insert: Record<string, any>
): Promise<number> {
  const existing = await knex(table).where(where).first();
  if (existing) return existing.id;
  const [id] = await knex(table).insert({ ...where, ...insert });
  return id;
}

const hash = async (pw: string) => {
  const salt = await bcrypt.genSalt(12);
  return bcrypt.hash(pw, salt);
};

export async function seed(knex: Knex): Promise<void> {
  console.log('[01_homologacao_seed] Starting...');

  // ── Roles ───────────────────────────────────────────────────────────────────
  const adminRoleId = (await knex('roles').where({ name: 'Administrador' }).first())?.id;
  const operRoleId  = (await knex('roles').where({ name: 'Operador' }).first())?.id;
  const viewRoleId  = (await knex('roles').where({ name: 'Visualizador' }).first())?.id;

  if (!adminRoleId || !operRoleId || !viewRoleId) {
    throw new Error('[01_homologacao_seed] Roles not found — run 00_system_seed.ts first');
  }

  // ── BUs ─────────────────────────────────────────────────────────────────────
  const buMainId = await upsert(knex, 'business_units', { code: 'HLG_MAIN' }, { name: 'HLG Principal' });
  const buSecId  = await upsert(knex, 'business_units', { code: 'HLG_SEC'  }, { name: 'HLG Secundária' });
  console.log(`[01_homologacao_seed] BUs: main=${buMainId}, sec=${buSecId}`);

  // ── Users ────────────────────────────────────────────────────────────────────
  const users = [
    { login: 'hlg_admin',    name: 'HLG Administrador', email: 'hlg_admin@hlg.test',    pw: 'Hlg@Admin123', role: adminRoleId, bu: buMainId },
    { login: 'hlg_operador', name: 'HLG Operador',      email: 'hlg_operador@hlg.test', pw: 'Hlg@Oper123',  role: operRoleId,  bu: buMainId },
    { login: 'hlg_viewer',   name: 'HLG Visualizador',  email: 'hlg_viewer@hlg.test',   pw: 'Hlg@View123',  role: viewRoleId,  bu: buMainId },
    { login: 'hlg_multibu',  name: 'HLG Multi-BU',      email: 'hlg_multibu@hlg.test',  pw: 'Hlg@Multi123', role: adminRoleId, bu: buMainId },
    { login: 'hlg_restricted',name:'HLG Restricted',    email:'hlg_restricted@hlg.test',pw: 'Hlg@Rest123',  role: operRoleId,  bu: buMainId },
  ];

  const userIds: Record<string, number> = {};
  for (const u of users) {
    let uid = (await knex('users').where({ login: u.login }).first())?.id;
    if (!uid) {
      const pwHash = await hash(u.pw);
      [uid] = await knex('users').insert({
        name: u.name, email: u.email, login: u.login,
        password_hash: pwHash, auth_type: 'local', status: 'ATIVO',
      });
    }
    userIds[u.login] = uid;

    // Link to main BU with role
    await upsert(knex, 'user_business_units',
      { user_id: uid, business_unit_id: u.bu },
      { role_id: u.role }
    );
  }

  // Multi-BU user also gets secondary BU
  await upsert(knex, 'user_business_units',
    { user_id: userIds['hlg_multibu'], business_unit_id: buSecId },
    { role_id: adminRoleId }
  );

  console.log(`[01_homologacao_seed] Users: ${Object.keys(userIds).join(', ')}`);

  // ── Cadastros auxiliares ─────────────────────────────────────────────────────
  const fabId   = await upsert(knex, 'fabricantes',  { business_unit_id: buMainId, nome: 'HLG Fabricante' }, { status: 'ATIVO' });
  const tecId   = await upsert(knex, 'tecnologias',  { business_unit_id: buMainId, nome: 'HLG Tecnologia' }, { status: 'ATIVO' });
  const tipoId  = await upsert(knex, 'tipos_ativo',  { business_unit_id: buMainId, nome: 'HLG Tipo' },       { status: 'ATIVO' });
  const modId   = await upsert(knex, 'modelos_ativo',{ business_unit_id: buMainId, nome: 'HLG Modelo' },
    { fabricante_id: fabId, tecnologia_id: tecId, tipo_ativo_id: tipoId, status: 'ATIVO' });

  // Cadastros on secondary BU for multi-BU tests
  const fabSecId  = await upsert(knex, 'fabricantes', { business_unit_id: buSecId, nome: 'HLG FAB SEC' }, { status: 'ATIVO' });
  const tecSecId  = await upsert(knex, 'tecnologias', { business_unit_id: buSecId, nome: 'HLG TEC SEC' }, { status: 'ATIVO' });
  const tipoSecId = await upsert(knex, 'tipos_ativo', { business_unit_id: buSecId, nome: 'HLG TIPO SEC' }, { status: 'ATIVO' });
  const modSecId  = await upsert(knex, 'modelos_ativo',{ business_unit_id: buSecId, nome: 'HLG MOD SEC' },
    { fabricante_id: fabSecId, tecnologia_id: tecSecId, tipo_ativo_id: tipoSecId, status: 'ATIVO' });

  // ── Ativos ───────────────────────────────────────────────────────────────────
  const baseAtivo = {
    fabricante_id: fabId, tecnologia_id: tecId, modelo_id: modId, tipo_ativo_id: tipoId, status: 'ATIVO',
  };
  const ativo1Id = await upsert(knex, 'ativos', { business_unit_id: buMainId, numero_serie: 'HLG-SN-001' },
    { ...baseAtivo, descricao: 'HLG Ativo 001' });
  const ativo2Id = await upsert(knex, 'ativos', { business_unit_id: buMainId, numero_serie: 'HLG-SN-002' },
    { ...baseAtivo, descricao: 'HLG Ativo 002' });
  const ativo3Id = await upsert(knex, 'ativos', { business_unit_id: buMainId, numero_serie: 'HLG-SN-003' },
    { ...baseAtivo, descricao: 'HLG Ativo 003' });
  // Ativo on secondary BU for multi-BU tests
  const ativoSecId = await upsert(knex, 'ativos', { business_unit_id: buSecId, numero_serie: 'HLG-SEC-001' },
    { fabricante_id: fabSecId, tecnologia_id: tecSecId, modelo_id: modSecId, tipo_ativo_id: tipoSecId,
      status: 'ATIVO', descricao: 'HLG Ativo SEC 001' });

  // ── Projetos ─────────────────────────────────────────────────────────────────
  const proj1Id = await upsert(knex, 'projetos', { business_unit_id: buMainId, codigo_projeto: 'PJ-HLG-001' },
    { nome_projeto: 'Projeto HLG 001', status: 'ATIVO' });
  const proj2Id = await upsert(knex, 'projetos', { business_unit_id: buMainId, codigo_projeto: 'PJ-HLG-002' },
    { nome_projeto: 'Projeto HLG 002', status: 'ATIVO' });
  const projRstId = await upsert(knex, 'projetos', { business_unit_id: buMainId, codigo_projeto: 'PJ-HLG-RST' },
    { nome_projeto: 'Projeto HLG Restrito', status: 'ATIVO' });

  // ── Contratos ────────────────────────────────────────────────────────────────
  const ctr1Id = await upsert(knex, 'contratos', { business_unit_id: buMainId, numero_contrato: 'CTR-HLG-001' },
    { projeto_id: proj1Id, tipo: 'CONTRATO', status: 'ATIVO' });
  const ctr2Id = await upsert(knex, 'contratos', { business_unit_id: buMainId, numero_contrato: 'CTR-HLG-002' },
    { projeto_id: proj2Id, tipo: 'CONTRATO', status: 'ATIVO' });

  // ── Clientes ─────────────────────────────────────────────────────────────────
  const cli1Id = await upsert(knex, 'clientes', { business_unit_id: buMainId, cnpj: '00000000000001' },
    { razao_social: 'HLG Cliente 001', endereco: 'Rua HLG 1', status: 'ATIVO' });

  await upsert(knex, 'cliente_projetos', { business_unit_id: buMainId, cliente_id: cli1Id, projeto_id: proj1Id }, { ativo: true });
  await upsert(knex, 'cliente_contratos', { business_unit_id: buMainId, cliente_id: cli1Id, contrato_id: ctr1Id }, { ativo: true });

  // ── PROJECT_RESTRICTED setup ─────────────────────────────────────────────────
  // hlg_restricted has access only to proj1Id
  const projAccessExists = await knex('user_project_access')
    .where({
      user_id: userIds['hlg_restricted'],
      business_unit_id: buMainId,
      projeto_id: proj1Id,
    }).first();
  if (!projAccessExists) {
    await knex('user_project_access').insert({
      user_id: userIds['hlg_restricted'],
      business_unit_id: buMainId,
      projeto_id: proj1Id,
      access_type: 'READ',
    }).catch(() => {}); // ignore if table structure differs
  }

  console.log(`[01_homologacao_seed] Projects: ${proj1Id}, ${proj2Id}, ${projRstId}`);

  console.log('[01_homologacao_seed] Done ✓');
  console.log('');
  console.log('Credentials:');
  console.log('  hlg_admin      / Hlg@Admin123  — Administrador, HLG Principal');
  console.log('  hlg_operador   / Hlg@Oper123   — Operador, HLG Principal');
  console.log('  hlg_viewer     / Hlg@View123   — Visualizador, HLG Principal');
  console.log('  hlg_multibu    / Hlg@Multi123  — Admin, HLG Principal + Secundária');
  console.log('  hlg_restricted / Hlg@Rest123   — Operador, PROJECT_RESTRICTED para PJ-HLG-001');
}
