/**
 * 00_system_seed.ts — SEED IDEMPOTENTE DO SISTEMA
 *
 * SEGURO para rodar em qualquer ambiente (dev, homologação, produção).
 * NUNCA apaga dados existentes. Usa find-or-create em tudo.
 *
 * Execute com:
 *   node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 00_system_seed.ts
 */
import type { Knex } from 'knex';
import bcrypt from 'bcrypt';

// aprovacao_usuarios: admin-only — Operador e Visualizador não recebem por padrão
const ADMIN_MODULES = ['usuarios', 'papeis_permissoes', 'business_units', 'smtp', 'auditoria', 'seguranca', 'configuracoes_ldap', 'aprovacao_usuarios', 'eventos_dominio'];
const OPERATIONAL_MODULES = [
  'fabricantes', 'tecnologias', 'tipos_ativo', 'modelos_ativo',
  'ativos', 'projetos', 'contratos', 'clientes', 'localidades',
  'filiais', 'aditivos',
  'base_instalada', 'dashboard', 'cadastros_auxiliares',
  'configuracoes', 'apis_funcionais',
];
const ALL_MODULES = [...ADMIN_MODULES, ...OPERATIONAL_MODULES];

async function findOrCreate(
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

export async function seed(knex: Knex): Promise<void> {
  console.log('[00_system_seed] Starting idempotent system seed...');

  // ── 1. Roles ───────────────────────────────────────────────────────────────
  const ROLES = [
    { name: 'Administrador', description: 'Acesso total de administração e segurança.' },
    { name: 'Operador',      description: 'Operação comum e visualização de dados.' },
    { name: 'Visualizador',  description: 'Acesso apenas de leitura.' },
  ];
  const roleIds: Record<string, number> = {};
  for (const role of ROLES) {
    roleIds[role.name] = await findOrCreate(knex, 'roles', { name: role.name }, { description: role.description });
  }
  console.log('[00_system_seed] Roles OK:', Object.keys(roleIds).join(', '));

  // ── 2. Permissions (modules) ────────────────────────────────────────────────
  const permIds: Record<string, number> = {};
  for (const mod of ALL_MODULES) {
    permIds[mod] = await findOrCreate(
      knex, 'permissions',
      { module_name: mod },
      { description: `Permissões de acesso ao módulo ${mod}` }
    );
  }
  console.log(`[00_system_seed] Permissions OK: ${ALL_MODULES.length} modules`);

  // ── 3. Role Permissions ─────────────────────────────────────────────────────
  const adminId    = roleIds['Administrador'];
  const operadorId = roleIds['Operador'];
  const viewerId   = roleIds['Visualizador'];

  type PermRow = { role_id: number; permission_id: number; can_create: boolean; can_read: boolean; can_update: boolean; can_delete: boolean };

  const desired: PermRow[] = [];

  // Admin: full CRUD on everything
  for (const mod of ALL_MODULES) {
    desired.push({ role_id: adminId, permission_id: permIds[mod], can_create: true, can_read: true, can_update: true, can_delete: true });
  }

  // Operator: limited on admin modules, full CRUD on operational
  desired.push(
    { role_id: operadorId, permission_id: permIds['usuarios'],        can_create: false, can_read: true, can_update: true,  can_delete: false },
    { role_id: operadorId, permission_id: permIds['business_units'],  can_create: false, can_read: true, can_update: false, can_delete: false },
    { role_id: operadorId, permission_id: permIds['auditoria'],       can_create: false, can_read: true, can_update: false, can_delete: false },
  );
  for (const mod of OPERATIONAL_MODULES) {
    desired.push({ role_id: operadorId, permission_id: permIds[mod], can_create: true, can_read: true, can_update: true, can_delete: false });
  }

  // Viewer: read-only on everything
  for (const mod of ALL_MODULES) {
    desired.push({ role_id: viewerId, permission_id: permIds[mod], can_create: false, can_read: true, can_update: false, can_delete: false });
  }

  // Upsert: insert if missing, update if values differ
  let inserted = 0;
  let updated = 0;
  for (const row of desired) {
    const existing = await knex('role_permissions')
      .where({ role_id: row.role_id, permission_id: row.permission_id })
      .whereNull('deleted_at')
      .first();
    if (!existing) {
      await knex('role_permissions').insert(row);
      inserted++;
    } else if (
      Number(existing.can_create) !== (row.can_create ? 1 : 0) ||
      Number(existing.can_read)   !== (row.can_read   ? 1 : 0) ||
      Number(existing.can_update) !== (row.can_update ? 1 : 0) ||
      Number(existing.can_delete) !== (row.can_delete ? 1 : 0)
    ) {
      await knex('role_permissions').where({ id: existing.id }).update({
        can_create: row.can_create,
        can_read:   row.can_read,
        can_update: row.can_update,
        can_delete: row.can_delete,
      });
      updated++;
    }
  }
  console.log(`[00_system_seed] Role permissions: ${inserted} inserted, ${updated} updated`);

  // ── 3b. Admin catch-all: garante CRUD em TODO módulo presente no banco ───────
  // Cobre módulos adicionados depois do seed (ex: aditivos, futuras features).
  const allDbPerms = await knex('permissions').select('id', 'module_name');
  let catchAllInserted = 0;
  for (const perm of allDbPerms) {
    const exists = await knex('role_permissions')
      .where({ role_id: adminId, permission_id: perm.id })
      .whereNull('deleted_at')
      .first();
    if (!exists) {
      await knex('role_permissions').insert({
        role_id: adminId, permission_id: perm.id,
        can_create: true, can_read: true, can_update: true, can_delete: true,
      });
      catchAllInserted++;
      console.log(`[00_system_seed] Admin catch-all: +${perm.module_name}`);
    }
  }
  if (catchAllInserted > 0) {
    console.log(`[00_system_seed] Admin catch-all: ${catchAllInserted} módulo(s) adicionado(s)`);
  }

  // ── 4. Default Business Unit ────────────────────────────────────────────────
  const buId = await findOrCreate(
    knex, 'business_units',
    { code: 'TH_MATRIZ' },
    { name: 'Techub Unidade Matriz' }
  );
  console.log(`[00_system_seed] Default BU OK (id=${buId})`);

  // ── 5. Default Admin User ───────────────────────────────────────────────────
  const existingAdmin = await knex('users').where({ login: 'admin' }).first();
  if (!existingAdmin) {
    const salt = await bcrypt.genSalt(12);
    const passwordHash = await bcrypt.hash('admin_password_123', salt);
    const [userId] = await knex('users').insert({
      name: 'Administrador Techub',
      email: 'admin@tecnoset.com.br',
      login: 'admin',
      password_hash: passwordHash,
      auth_type: 'local',
      status: 'ATIVO',
      position: 'Diretor de TI',
      department: 'Tecnologia',
    });
    // Link to default BU
    const adminRoleId = roleIds['Administrador'];
    const existingLink = await knex('user_business_units')
      .where({ user_id: userId, business_unit_id: buId }).first();
    if (!existingLink) {
      await knex('user_business_units').insert({ user_id: userId, business_unit_id: buId, role_id: adminRoleId });
    }
    console.log(`[00_system_seed] Admin user created (id=${userId})`);
  } else {
    console.log('[00_system_seed] Admin user already exists — skipped');
  }

  // ── 6. SMTP defaults (only if none exist) ───────────────────────────────────
  const smtpCount = await knex('system_configs').where('config_key', 'like', 'SMTP_%').count('id as cnt').first();
  if (Number(smtpCount?.cnt ?? 0) === 0) {
    await knex('system_configs').insert([
      { config_key: 'SMTP_HOST',       config_value: 'smtp.mailtrap.io' },
      { config_key: 'SMTP_PORT',       config_value: '2525' },
      { config_key: 'SMTP_USER',       config_value: 'smtp_mock_user' },
      { config_key: 'SMTP_PASSWORD',   config_value: 'smtp_mock_password' },
      { config_key: 'SMTP_FROM_EMAIL', config_value: 'no-reply@tecnoset.com.br' },
      { config_key: 'SMTP_FROM_NAME',  config_value: 'Techub Gestão' },
    ]);
    console.log('[00_system_seed] SMTP defaults inserted');
  } else {
    console.log('[00_system_seed] SMTP config already exists — skipped');
  }

  console.log('[00_system_seed] Done ✓');
}
