#!/usr/bin/env node
/**
 * Sobe o backend .NET (Api ou Worker) em desenvolvimento. Desde a B15 parte 2 (ADR-043) não depende mais do backend Node (backend/).
 *
 *   node scripts/dev-backend-dotnet.js            → Api (porta APP_PORT, padrão 3000 — onde o front chama: http://<host>:3000/api)
 *   node scripts/dev-backend-dotnet.js --worker   → Worker (despachante de webhooks e rotina do estado diário), só se WEBHOOK_WORKER_ENABLED=true
 *   --skip-build                                   → não compila (o dev:all compila antes, uma vez só: dois builds simultâneos do .NET
 *                                                    disputam as pastas bin/obj)
 *   --check                                        → só confere a configuração da Api e do Worker (nomes, sem valores) e sai
 *
 * Configuração (nenhum valor é impresso):
 *   - O .NET em Development lê os user-secrets de cada projeto (UserSecretsId no .csproj); as variáveis de ambiente prevalecem. A cópia do
 *     antigo backend/.env é feita uma vez por `npm run config:migrar` (scripts/migrar-config-para-dotnet.js).
 *   - Aqui só se confere que o essencial existe (JWT_* na Api; WEBHOOK_ENCRYPTION_KEY no Worker ligado) e se resolvem a porta e a pasta de
 *     anexos: UPLOAD_DIR relativo é resolvido a partir de backend-dotnet/ (padrão: backend-dotnet/uploads).
 *   - ConnectionStrings__BaseInstalada: do ambiente ou, no Windows, da variável de usuário (gravada pelo comando de credenciais; terminais
 *     abertos antes não a enxergam até reiniciar o VS Code).
 */
const { spawn, spawnSync, execFileSync } = require('child_process');
const path = require('path');
const cfg = require('./config-dotnet');

const args = process.argv.slice(2);
const isWorker = args.includes('--worker');
const skipBuild = args.includes('--skip-build');
const checkOnly = args.includes('--check');
const label = checkOnly ? '[config]' : isWorker ? '[worker]' : '[api]';
const MIGRATE_HINT = 'Rode uma vez, na raiz, ANTES de apagar backend/: npm run config:migrar (copia o backend/.env para os user-secrets do .NET, sem exibir valores).';

/** Variável de usuário do Windows (HKCU\Environment), sem imprimir o valor. */
function readWindowsUserVariable(name) {
  if (process.platform !== 'win32') return undefined;
  try {
    const output = execFileSync('reg', ['query', 'HKCU\\Environment', '/v', name], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] });
    const line = output.split(/\r?\n/).find((l) => l.includes(name));
    const match = line && /REG_(?:EXPAND_)?SZ\s+(.*)$/.exec(line);
    return match ? match[1].trim() : undefined;
  } catch {
    return undefined;
  }
}

/** Valor efetivo de uma chave como o .NET verá: ambiente do processo primeiro, depois os user-secrets do projeto. */
function effective(env, secrets, key) {
  const value = env[key] !== undefined ? env[key] : secrets[key];
  return value === undefined || value === null || String(value).trim() === '' ? undefined : String(value);
}

function inspect(project) {
  const id = cfg.readUserSecretsId(cfg.PROJECTS[project]);
  return { id, secrets: cfg.readUserSecrets(id) };
}

function checkConfiguration() {
  const env = process.env;
  let ok = true;
  for (const project of ['api', 'worker']) {
    const { id, secrets } = inspect(project);
    const keys = project === 'api' ? cfg.API_KEYS : cfg.WORKER_KEYS;
    const defined = keys.filter((key) => effective(env, secrets, key) !== undefined);
    const required = project === 'api' ? cfg.API_REQUIRED : [];
    const missing = required.filter((key) => effective(env, secrets, key) === undefined);
    console.log(`${label} ${project === 'api' ? 'Api' : 'Worker'} (user-secrets ${id}): ${defined.length} de ${keys.length} chave(s) definida(s)`
      + `${defined.length ? `: ${defined.join(', ')}` : ''}`);
    if (missing.length) {
      ok = false;
      console.log(`${label}   obrigatórias ausentes: ${missing.join(', ')}`);
    }
    if (effective(env, secrets, 'WEBHOOK_ENCRYPTION_KEY') === undefined) {
      console.log(`${label}   WEBHOOK_ENCRYPTION_KEY ausente (webhooks e integração com o OE não leem os segredos gravados).`);
    }
  }
  const hasConnection = Boolean(env.ConnectionStrings__BaseInstalada || readWindowsUserVariable('ConnectionStrings__BaseInstalada'));
  console.log(`${label} ConnectionStrings__BaseInstalada: ${hasConnection ? 'definida' : 'AUSENTE (rode o comando de credenciais do SQL Server)'}`);
  if (!ok) console.log(`${label} ${MIGRATE_HINT}`);
  return ok && hasConnection ? 0 : 2;
}

if (checkOnly) {
  process.exit(checkConfiguration());
}

const project = path.dirname(cfg.PROJECTS[isWorker ? 'worker' : 'api']);
const { secrets } = inspect(isWorker ? 'worker' : 'api');
const env = { ...process.env };

if (!env.ConnectionStrings__BaseInstalada) {
  const fromUser = readWindowsUserVariable('ConnectionStrings__BaseInstalada');
  if (fromUser) env.ConnectionStrings__BaseInstalada = fromUser;
}
if (!env.ConnectionStrings__BaseInstalada) {
  console.error(`${label} ConnectionStrings__BaseInstalada não definida (rode o comando de credenciais do SQL Server).`);
  process.exit(2);
}

if (isWorker) {
  if (String(effective(env, secrets, 'WEBHOOK_WORKER_ENABLED') || '').trim().toLowerCase() !== 'true') {
    console.log(`${label} WEBHOOK_WORKER_ENABLED != true — despachante de webhooks (e a rotina do estado diário) desligado.`);
    process.exit(0);
  }
  if (effective(env, secrets, 'WEBHOOK_ENCRYPTION_KEY') === undefined) {
    // Sem a chave, o despachante põe as entregas em DEAD_LETTER na hora (segredo ilegível): melhor não subir.
    console.error(`${label} Configuração ausente: WEBHOOK_ENCRYPTION_KEY (nem no ambiente nem nos user-secrets do Worker).`);
    console.error(`${label} ${MIGRATE_HINT}`);
    process.exit(2);
  }
} else {
  const missing = cfg.API_REQUIRED.filter((key) => effective(env, secrets, key) === undefined);
  if (missing.length) {
    console.error(`${label} Configuração ausente: ${missing.join(', ')} (nem no ambiente nem nos user-secrets da Api).`);
    console.error(`${label} ${MIGRATE_HINT}`);
    process.exit(2);
  }
  // Porta: ambiente > user-secrets > 3000 (o front chama :3000). Anexos: relativo → a partir de backend-dotnet/.
  if (!env.ASPNETCORE_URLS) env.APP_PORT = effective(env, secrets, 'APP_PORT') || '3000';
  const uploadDir = effective(env, secrets, 'UPLOAD_DIR');
  env.UPLOAD_DIR = uploadDir ? path.resolve(cfg.DOTNET_DIR, uploadDir) : cfg.DEFAULT_UPLOAD_DIR;
}

env.ASPNETCORE_ENVIRONMENT = env.ASPNETCORE_ENVIRONMENT || 'Development';
env.DOTNET_ENVIRONMENT = env.DOTNET_ENVIRONMENT || 'Development';
env.DOTNET_CLI_TELEMETRY_OPTOUT = '1';
env.DOTNET_NOLOGO = '1';

if (!skipBuild) {
  // Sem shell: dotnet é um .exe e o caminho do projeto tem espaços ("Projeto Base instalada").
  const build = spawnSync('dotnet', ['build', project, '-nologo', '-v', 'q'], { stdio: 'inherit', env });
  if (build.status !== 0) process.exit(build.status ?? 1);
}

console.log(`${label} subindo ${path.basename(project)}${isWorker ? '' : ` em http://localhost:${env.APP_PORT || '(ASPNETCORE_URLS)'}/api`} …`);
const child = spawn('dotnet', ['run', '--no-build', '--no-launch-profile', '--project', project], { stdio: 'inherit', env });

const stop = (signal) => { if (!child.killed) child.kill(signal); };
process.on('SIGINT', () => stop('SIGINT'));
process.on('SIGTERM', () => stop('SIGTERM'));
child.on('exit', (code, signal) => process.exit(code ?? (signal ? 1 : 0)));
