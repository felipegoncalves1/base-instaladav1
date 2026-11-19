/**
 * Script de limpeza dos dados de teste.
 * Remove dados operacionais em ordem FK-safe.
 * Mantém: usuários, business_units, roles, permissões, configurações AD/LDAP.
 *
 * Uso: npx ts-node backend/scripts/cleanup-test-data.ts
 */
import db from '../src/config/db';

async function cleanup() {
  console.log('Iniciando limpeza dos dados de teste...');

  await db.raw('SET FOREIGN_KEY_CHECKS = 0');

  const tables = [
    'domain_events',
    'audit_logs',
    'integration_logs',
    'base_instalada_ciclos',
    'ativos',
    'escopo_contratado_itens',
    'integration_imports',
    'cliente_projetos',
    'contratos',
    'localidades',
    'projetos',
    'clientes',
    'modelos_ativo',
    'fabricantes',
    'tipos_ativo',
    'tecnologias',
  ];

  for (const table of tables) {
    const count = await db(table).count('* as c').first();
    await db(table).delete();
    console.log(`  ${table}: ${(count as any)?.c ?? 0} registros removidos`);
  }

  await db.raw('SET FOREIGN_KEY_CHECKS = 1');

  console.log('\nLimpeza concluída. Usuários, BUs, roles e configurações AD mantidos.');
  await db.destroy();
}

cleanup().catch((err) => {
  console.error('Erro durante a limpeza:', err.message);
  process.exit(1);
});
