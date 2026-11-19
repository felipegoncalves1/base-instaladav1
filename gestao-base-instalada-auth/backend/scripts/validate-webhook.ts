// DEV/TEST ONLY — Webhook Dispatcher validation script
// Run: npx ts-node scripts/validate-webhook.ts
import db from '../src/config/db';

async function main() {
  console.log('\n=== Webhook Dispatcher Validation ===\n');

  // 1. Tables
  const t1 = await db.schema.hasTable('webhook_subscriptions');
  const t2 = await db.schema.hasTable('webhook_deliveries');
  const t3 = await db.schema.hasTable('webhook_delivery_attempts');
  console.log('[TABLES]');
  console.log(' webhook_subscriptions:       ', t1 ? 'OK' : 'FAIL');
  console.log(' webhook_deliveries:          ', t2 ? 'OK' : 'FAIL');
  console.log(' webhook_delivery_attempts:   ', t3 ? 'OK' : 'FAIL');

  // 2. Permission
  const perm = await db('permissions').where({ module_name: 'webhook_events' }).first();
  console.log('\n[PERMISSION]');
  console.log(' webhook_events module:       ', perm ? `OK (id=${perm.id})` : 'FAIL — seed not run');

  if (perm) {
    const rp = await db('role_permissions as rp')
      .join('roles as r', 'r.id', 'rp.role_id')
      .where('rp.permission_id', perm.id)
      .whereNull('r.deleted_at')
      .select('r.name', 'rp.can_create', 'rp.can_read', 'rp.can_update', 'rp.can_delete');
    rp.forEach((r: any) =>
      console.log(` role ${r.name}: create=${r.can_create} read=${r.can_read} update=${r.can_update} delete=${r.can_delete}`)
    );
  }

  // 3. ENV vars
  console.log('\n[ENV VARS]');
  const encKey = process.env.WEBHOOK_ENCRYPTION_KEY || '';
  const encValid = /^[0-9a-fA-F]{64}$/.test(encKey);
  console.log(' WEBHOOK_ENCRYPTION_KEY:      ', encKey ? (encValid ? 'OK (valid 64-hex)' : `SET but invalid length ${encKey.length} — needs 64 hex chars`) : 'FAIL — not set');
  console.log(' WEBHOOK_WORKER_ENABLED:      ', process.env.WEBHOOK_WORKER_ENABLED || 'false (default)');
  console.log(' WEBHOOK_WORKER_INTERVAL_MS:  ', process.env.WEBHOOK_WORKER_INTERVAL_MS || '5000 (default)');
  console.log(' WEBHOOK_WORKER_BATCH_SIZE:   ', process.env.WEBHOOK_WORKER_BATCH_SIZE || '20 (default)');

  // 4. Business units
  const bus = await db('business_units').whereNull('deleted_at').select('id', 'name', 'code').limit(5);
  console.log('\n[BUSINESS UNITS]');
  bus.forEach((b: any) => console.log(` id=${b.id} code=${b.code} name=${b.name}`));

  // 5. RECORDED domain_events with canonical envelope
  console.log('\n[DOMAIN EVENTS — RECORDED, processed_at IS NULL]');
  const events = await db('domain_events')
    .where({ status: 'RECORDED' })
    .whereNull('processed_at')
    .orderBy('id', 'desc')
    .limit(10)
    .select('id', 'event_id', 'event_type', 'business_unit_id', 'schema_version', 'payload_json');

  const canonical = events.filter((e: any) => {
    try { return !!JSON.parse(e.payload_json)?.eventId; } catch { return false; }
  });
  console.log(` Total RECORDED: ${events.length}, Canonical (have eventId): ${canonical.length}`);
  canonical.slice(0, 5).forEach((e: any) =>
    console.log(`  id=${e.id} type=${e.event_type} bu=${e.business_unit_id} v=${e.schema_version}`)
  );

  // 6. Existing subscriptions
  const subs = await db('webhook_subscriptions').whereNull('deleted_at').orderBy('id', 'desc').limit(5)
    .select('id', 'name', 'event_type', 'target_url', 'is_active', 'business_unit_id');
  console.log('\n[SUBSCRIPTIONS]');
  console.log(` Count: ${subs.length}`);
  subs.forEach((s: any) =>
    console.log(`  id=${s.id} type=${s.event_type} active=${s.is_active} bu=${s.business_unit_id} url=${s.target_url}`)
  );

  // 7. Deliveries
  const delivs = await db('webhook_deliveries').orderBy('id', 'desc').limit(5)
    .select('id', 'status', 'attempts_count', 'event_type', 'dispatched_at', 'last_error');
  console.log('\n[DELIVERIES]');
  delivs.forEach((d: any) =>
    console.log(`  id=${d.id} status=${d.status} attempts=${d.attempts_count} type=${d.event_type} dispatched=${d.dispatched_at}`)
  );

  // 8. Attempts
  const atts = await db('webhook_delivery_attempts').orderBy('id', 'desc').limit(5)
    .select('id', 'delivery_id', 'attempt_number', 'response_status', 'duration_ms', 'error_message');
  console.log('\n[ATTEMPTS]');
  atts.forEach((a: any) =>
    console.log(`  id=${a.id} delivery=${a.delivery_id} attempt=${a.attempt_number} http=${a.response_status} ms=${a.duration_ms} err=${a.error_message}`)
  );

  await db.destroy();
  console.log('\n=== Done ===\n');
}

main().catch((e) => { console.error('Script error:', e.message); process.exit(1); });
