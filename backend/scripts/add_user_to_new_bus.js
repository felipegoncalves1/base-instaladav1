'use strict';
const mysql = require('mysql2/promise');

const DB = {
  host: '10.10.10.166', port: 3306, user: 'admin',
  password: '3Us0u4l3nd4@', database: 'base_instalada_auth', charset: 'utf8mb4',
};
const NEW_BU_IDS = [7234, 7235, 7236]; // ALMAQ, COPYLINK, TECNOSET
const USER_EMAIL = 'felipe.carvalho@techub.com.br';

async function main() {
  const conn = await mysql.createConnection(DB);
  try {
    // 1. Encontrar usuário
    const [users] = await conn.execute(
      'SELECT id, name, email FROM users WHERE email = ? AND deleted_at IS NULL', [USER_EMAIL]
    );
    if (!users.length) { console.log('Usuário não encontrado:', USER_EMAIL); return; }
    const user = users[0];
    console.log(`Usuário: [${user.id}] ${user.name} (${user.email})`);

    // 2. Pegar role Admin (maior permissão)
    const [roles] = await conn.execute(
      "SELECT id, name FROM roles WHERE deleted_at IS NULL ORDER BY id LIMIT 10"
    );
    console.log('Roles disponíveis:', roles.map(r => `[${r.id}] ${r.name}`).join(', '));

    // Usar o maior role_id encontrado (normalmente Admin)
    const adminRole = roles.find(r => r.name.toLowerCase().includes('admin') || r.name.toLowerCase().includes('administrador')) || roles[0];
    console.log(`Role escolhida: [${adminRole.id}] ${adminRole.name}`);

    // 3. Verificar BUs novas
    const [bus] = await conn.execute(
      'SELECT id, name FROM business_units WHERE id IN (7234,7235,7236) AND deleted_at IS NULL'
    );
    console.log(`\nBUs novas: ${bus.map(b => `[${b.id}] ${b.name}`).join(', ')}`);

    // 4. Verificar links existentes
    const [existing] = await conn.execute(
      'SELECT business_unit_id FROM user_business_units WHERE user_id = ? AND deleted_at IS NULL',
      [user.id]
    );
    const existingBuIds = new Set(existing.map(e => e.business_unit_id));
    console.log(`BUs já vinculadas: [${[...existingBuIds].join(', ')}]`);

    // 5. Adicionar usuário às novas BUs
    let criados = 0;
    for (const buId of NEW_BU_IDS) {
      const buName = bus.find(b => b.id === buId)?.name || buId;
      if (existingBuIds.has(buId)) {
        console.log(`  [${buId}] ${buName} → já vinculado, pulando`);
        continue;
      }
      await conn.execute(
        'INSERT INTO user_business_units (user_id, business_unit_id, role_id) VALUES (?, ?, ?)',
        [user.id, buId, adminRole.id]
      );
      console.log(`  [${buId}] ${buName} → vinculado com role ${adminRole.name} ✓`);
      criados++;
    }

    console.log(`\nPronto! ${criados} BUs vinculadas. Faça logout e login novamente no frontend.`);
  } finally {
    await conn.end();
  }
}

main().catch(e => { console.error('ERRO:', e.message); process.exit(1); });
