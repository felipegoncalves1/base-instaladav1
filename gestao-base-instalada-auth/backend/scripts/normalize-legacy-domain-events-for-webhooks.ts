// Normalization script for legacy domain_events that cannot be dispatched as webhooks.
// Run in dry-run (default) or apply mode:
//   npx ts-node scripts/normalize-legacy-domain-events-for-webhooks.ts
//   npx ts-node scripts/normalize-legacy-domain-events-for-webhooks.ts --apply
import db from '../src/config/db';

const APPLY = process.argv.includes('--apply');
const BATCH = 500;

interface EventRow {
  id: number;
  event_id: string;
  event_type: string;
  business_unit_id: number | null;
  payload_json: string;
  status: string;
}

type IgnoreReason =
  | 'Ignored by WebhookDispatcher: missing business_unit_id'
  | 'Ignored by WebhookDispatcher: invalid payload_json'
  | 'Ignored by WebhookDispatcher: legacy payload without canonical envelope (missing eventId)';

interface ClassifiedEvent {
  id: number;
  event_id: string;
  reason: IgnoreReason;
}

async function main() {
  console.log('\n========================================================');
  console.log(' normalize-legacy-domain-events-for-webhooks');
  console.log(`  Mode: ${APPLY ? 'APPLY (will update database)' : 'DRY-RUN (read-only, no changes)'}`);
  console.log('========================================================\n');

  // Load all RECORDED events with processed_at NULL in batches
  let offset = 0;
  let totalAnalyzed = 0;

  const toIgnore: ClassifiedEvent[] = [];
  const validIds: number[] = [];

  while (true) {
    const batch: EventRow[] = await db('domain_events')
      .where({ status: 'RECORDED' })
      .whereNull('processed_at')
      .orderBy('id', 'asc')
      .limit(BATCH)
      .offset(offset)
      .select('id', 'event_id', 'event_type', 'business_unit_id', 'payload_json', 'status');

    if (batch.length === 0) break;
    offset += batch.length;
    totalAnalyzed += batch.length;

    for (const ev of batch) {
      // 1. Missing business_unit_id
      if (ev.business_unit_id === null || ev.business_unit_id === undefined) {
        toIgnore.push({ id: ev.id, event_id: ev.event_id, reason: 'Ignored by WebhookDispatcher: missing business_unit_id' });
        continue;
      }

      // 2. Invalid JSON
      let envelope: any;
      try {
        envelope = JSON.parse(ev.payload_json);
      } catch {
        toIgnore.push({ id: ev.id, event_id: ev.event_id, reason: 'Ignored by WebhookDispatcher: invalid payload_json' });
        continue;
      }

      // 3. Legacy payload without canonical eventId
      if (!envelope || typeof envelope.eventId !== 'string') {
        toIgnore.push({ id: ev.id, event_id: ev.event_id, reason: 'Ignored by WebhookDispatcher: legacy payload without canonical envelope (missing eventId)' });
        continue;
      }

      // 4. Valid canonical event
      validIds.push(ev.id);
    }

    if (batch.length < BATCH) break;
  }

  // ── Breakdown by reason ────────────────────────────────────────────────────

  const nullBu     = toIgnore.filter(e => e.reason.includes('missing business_unit_id'));
  const invalidJson = toIgnore.filter(e => e.reason.includes('invalid payload_json'));
  const legacyEnv  = toIgnore.filter(e => e.reason.includes('missing eventId'));

  console.log('── Analysis ────────────────────────────────────────────');
  console.log(` Total RECORDED (processed_at IS NULL): ${totalAnalyzed}`);
  console.log(` Will be IGNORED: ${toIgnore.length}`);
  console.log(`   ├─ Missing business_unit_id : ${nullBu.length}`);
  console.log(`   ├─ Invalid payload_json     : ${invalidJson.length}`);
  console.log(`   └─ Legacy (no eventId)      : ${legacyEnv.length}`);
  console.log(` Valid (kept RECORDED)         : ${validIds.length}`);
  console.log('');

  if (toIgnore.length > 0) {
    console.log('── First 10 events to be IGNORED ───────────────────────');
    toIgnore.slice(0, 10).forEach(e =>
      console.log(`  id=${e.id} event_id=${e.event_id}`),
    );
    if (toIgnore.length > 10) console.log(`  ... and ${toIgnore.length - 10} more`);
    console.log('');
  }

  if (validIds.length > 0) {
    console.log('── First 10 valid events (kept as RECORDED) ────────────');
    validIds.slice(0, 10).forEach(id => console.log(`  id=${id}`));
    if (validIds.length > 10) console.log(`  ... and ${validIds.length - 10} more`);
    console.log('');
  }

  // ── Apply ─────────────────────────────────────────────────────────────────

  if (!APPLY) {
    console.log('DRY-RUN: no changes made.');
    console.log('Run with --apply to persist the changes above.');
    console.log('');
    await db.destroy();
    return;
  }

  if (toIgnore.length === 0) {
    console.log('Nothing to do — no legacy events found.');
    await db.destroy();
    return;
  }

  console.log('── Applying changes ────────────────────────────────────');

  // Apply in sub-batches to avoid huge IN clauses
  const SUB_BATCH = 100;
  let updated = 0;
  const now = new Date();

  // Group by reason for efficient bulk updates
  const groups: { reason: IgnoreReason; ids: number[] }[] = [
    { reason: 'Ignored by WebhookDispatcher: missing business_unit_id',                              ids: nullBu.map(e => e.id) },
    { reason: 'Ignored by WebhookDispatcher: invalid payload_json',                                  ids: invalidJson.map(e => e.id) },
    { reason: 'Ignored by WebhookDispatcher: legacy payload without canonical envelope (missing eventId)', ids: legacyEnv.map(e => e.id) },
  ];

  for (const group of groups) {
    if (group.ids.length === 0) continue;

    for (let i = 0; i < group.ids.length; i += SUB_BATCH) {
      const chunk = group.ids.slice(i, i + SUB_BATCH);
      const count = await db('domain_events')
        .whereIn('id', chunk)
        .update({ status: 'IGNORED', processed_at: now, error_message: group.reason });
      updated += count;
    }

    console.log(` Updated ${group.ids.length} event(s): "${group.reason}"`);
  }

  console.log('');
  console.log(`── Done: ${updated} event(s) marked as IGNORED ─────────`);
  console.log('');

  await db.destroy();
}

main().catch((err: any) => {
  console.error('Script error:', err?.message ?? err);
  process.exit(1);
});
