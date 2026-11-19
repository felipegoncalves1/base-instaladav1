import { createApp } from './app';
import { validateEnv, env } from './config/env';
import { WebhookDispatcherWorker } from './services/WebhookDispatcherWorker';

validateEnv();

const app = createApp();
const PORT = env.app.port;

function printStartupSummary(): void {
  const retentionEnabled = (process.env.RETENTION_ENABLED ?? 'false').toLowerCase() === 'true';
  const smtpConfigured   = Boolean(env.smtp.host);
  const ldapConfigured   = Boolean(env.ldap.url);
  const corsCount        = env.http.corsOrigins.length;
  const storageDir       = process.env.UPLOAD_DIR || './uploads';

  const corsInfo = env.app.isProduction
    ? `${corsCount} origin(s) configurada(s)`
    : `dev/test — localhost aceito`;

  console.log('');
  console.log('╔══════════════════════════════════════════════════════════╗');
  console.log('║   Gestão de Base Instalada — Backend                     ║');
  console.log('╠══════════════════════════════════════════════════════════╣');
  console.log(`║  NODE_ENV:     ${String(env.app.env).padEnd(39)}║`);
  console.log(`║  Porta:        ${String(PORT).padEnd(39)}║`);
  console.log(`║  DB Host:      ${`${env.db.host}:${env.db.port}/${env.db.database}`.padEnd(39)}║`);
  console.log(`║  CORS:         ${corsInfo.padEnd(39)}║`);
  console.log(`║  Rate Limit:   ${(env.http.rateLimitEnabled ? `${env.http.rateLimitMax} req/${Math.round(env.http.rateLimitWindowMs / 60000)}min` : 'desabilitado').padEnd(39)}║`);
  console.log(`║  Payload Max:  ${`${env.http.maxJsonPayloadMb} MB`.padEnd(39)}║`);
  console.log(`║  SMTP:         ${(smtpConfigured ? env.smtp.host : 'desabilitado').padEnd(39)}║`);
  console.log(`║  LDAP/AD:      ${(ldapConfigured ? env.ldap.url : 'desabilitado').padEnd(39)}║`);
  console.log(`║  Storage:      ${storageDir.padEnd(39)}║`);
  console.log(`║  Webhook Wkr:  ${(env.webhook.workerEnabled ? 'habilitado' : 'desabilitado').padEnd(39)}║`);
  console.log(`║  Retenção:     ${(retentionEnabled ? 'HABILITADA' : 'desabilitada').padEnd(39)}║`);
  console.log('╚══════════════════════════════════════════════════════════╝');
  console.log('');
}

const server = app.listen(PORT, () => {
  printStartupSummary();
  WebhookDispatcherWorker.start();
});

server.on('error', (err: NodeJS.ErrnoException) => {
  if (err.code === 'ECONNRESET') return;
  console.error('[Server Error]', err);
});

process.on('uncaughtException', (err: NodeJS.ErrnoException) => {
  if (err.code === 'ECONNRESET') return;
  console.error('[Uncaught Exception]', err);
  process.exit(1);
});
