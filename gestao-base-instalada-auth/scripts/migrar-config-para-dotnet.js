#!/usr/bin/env node
/**
 * Cópia ÚNICA da configuração de desenvolvimento do antigo backend Node (backend/.env) para os user-secrets do .NET (B15 parte 2, ADR-043).
 * Rode ANTES de apagar backend/:
 *
 *   npm run config:migrar                      (= node scripts/migrar-config-para-dotnet.js)
 *   node scripts/migrar-config-para-dotnet.js --dry-run         só mostra o que seria gravado (nomes), sem gravar
 *   node scripts/migrar-config-para-dotnet.js --env <arquivo>   outro .env (ex.: uma cópia de segurança)
 *   --api-id <id> / --worker-id <id>                            outro UserSecretsId (testes do script; padrão: o dos .csproj)
 *
 * - Grava com `dotnet user-secrets set --id <UserSecretsId>` (JSON pela entrada padrão, uma chamada por projeto), na Api e no Worker,
 *   só as chaves que cada um lê. Idempotente: rodar de novo regrava os mesmos valores; chaves que não estão no .env não são apagadas.
 * - NUNCA exibe valores: só os nomes das chaves gravadas, das ignoradas e das que faltaram. A saída do dotnet (que repete os valores) é
 *   descartada.
 * - UPLOAD_DIR: relativo (o Node resolvia a partir de backend/) ou dentro de backend/ → convertido para backend-dotnet/; ausente →
 *   backend-dotnet/uploads; absoluto fora de backend/ → mantido.
 * - A conexão do SQL Server (ConnectionStrings__BaseInstalada) não está no .env: continua na variável de usuário do Windows.
 *
 * Saída: 0 gravado (ou dry-run), 1 falha ao gravar, 2 .env ausente/ilegível ou obrigatória ausente, 3 uso inválido.
 */
const { spawnSync } = require('child_process');
const fs = require('fs');
const path = require('path');
const cfg = require('./config-dotnet');

function parseArgs(argv) {
  const options = { envPath: path.join(cfg.ROOT, 'backend', '.env'), dryRun: false, apiId: null, workerId: null };
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    const next = () => {
      if (i + 1 >= argv.length || argv[i + 1].startsWith('--')) throw new Error(`${arg} exige um valor.`);
      return argv[++i];
    };
    if (arg === '--dry-run') options.dryRun = true;
    else if (arg === '--env') options.envPath = path.resolve(next());
    else if (arg === '--api-id') options.apiId = next();
    else if (arg === '--worker-id') options.workerId = next();
    else if (arg === '--help' || arg === '-h') options.help = true;
    else throw new Error(`Opção desconhecida: ${arg}`);
  }
  return options;
}

function list(names) {
  return names.length ? names.join(', ') : '(nenhuma)';
}

/** Grava as chaves no user-secrets do id, sem mostrar a saída do dotnet (ela repete valores). */
function writeSecrets(id, values) {
  const result = spawnSync('dotnet', ['user-secrets', 'set', '--id', id], {
    input: JSON.stringify(values),
    encoding: 'utf8',
    stdio: ['pipe', 'pipe', 'pipe'],
    env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1', DOTNET_NOLOGO: '1' },
  });
  return result.status === 0 && !result.error;
}

function main() {
  let options;
  try {
    options = parseArgs(process.argv.slice(2));
  } catch (error) {
    console.error(error.message);
    return 3;
  }
  if (options.help) {
    console.log('Uso: node scripts/migrar-config-para-dotnet.js [--dry-run] [--env <arquivo .env>] [--api-id <id>] [--worker-id <id>]');
    return 0;
  }

  const relativeEnv = path.relative(cfg.ROOT, options.envPath);
  const shownEnv = relativeEnv && !relativeEnv.startsWith('..') && !path.isAbsolute(relativeEnv) ? relativeEnv : options.envPath;
  if (!fs.existsSync(options.envPath)) {
    console.error(`Arquivo não encontrado: ${shownEnv}. Informe outro com --env <arquivo> (ex.: a sua cópia de segurança do backend/.env).`);
    return 2;
  }
  let fromFile;
  try {
    fromFile = cfg.parseDotEnv(fs.readFileSync(options.envPath, 'utf8'));
  } catch {
    console.error(`Não foi possível ler ${shownEnv}.`);
    return 2;
  }

  const ids = {
    api: options.apiId || cfg.readUserSecretsId(cfg.PROJECTS.api),
    worker: options.workerId || cfg.readUserSecretsId(cfg.PROJECTS.worker),
  };
  const present = (key) => fromFile[key] !== undefined && String(fromFile[key]).trim() !== '';

  const upload = cfg.convertUploadDir(fromFile.UPLOAD_DIR);
  const uploadNote = {
    padrao: `UPLOAD_DIR: ausente no .env — gravado o padrão do backend novo (${path.relative(cfg.ROOT, upload.value)}).`,
    relativo: `UPLOAD_DIR: relativo (o Node resolvia a partir de backend/) — convertido para ${path.relative(cfg.ROOT, upload.value)}.`,
    'dentro-de-backend': `UPLOAD_DIR: apontava para dentro de backend/ — convertido para ${path.relative(cfg.ROOT, upload.value)}.`,
    mantido: 'UPLOAD_DIR: absoluto, fora de backend/ — mantido como está.',
  }[upload.kind];

  const plan = {};
  for (const [project, keys] of [['api', cfg.API_KEYS], ['worker', cfg.WORKER_KEYS]]) {
    const values = {};
    for (const key of keys) {
      if (key === 'UPLOAD_DIR') values.UPLOAD_DIR = upload.value;
      else if (present(key)) values[key] = String(fromFile[key]);
    }
    plan[project] = values;
  }

  const known = new Set([...cfg.API_KEYS, ...cfg.WORKER_KEYS]);
  const ignored = Object.keys(fromFile).filter((key) => !known.has(key)).sort();
  const missingRequired = cfg.API_REQUIRED.filter((key) => !present(key));
  const missingOptional = cfg.API_KEYS.filter((key) => key !== 'UPLOAD_DIR' && !cfg.API_REQUIRED.includes(key) && !present(key));

  console.log(`Origem: ${shownEnv} (${Object.keys(fromFile).length} chave(s) lida(s); nenhum valor é exibido)`);
  console.log(`Destino: user-secrets da Api (${ids.api}) e do Worker (${ids.worker})${options.dryRun ? ' — DRY-RUN, nada será gravado' : ''}`);
  console.log('');
  console.log(`Api    — ${Object.keys(plan.api).length} chave(s): ${list(Object.keys(plan.api))}`);
  console.log(`Worker — ${Object.keys(plan.worker).length} chave(s): ${list(Object.keys(plan.worker))}`);
  console.log(uploadNote);
  console.log(`Ignoradas (não usadas pelo .NET, ex.: o MySQL do Node): ${list(ignored)}`);
  console.log(`Não definidas no .env (o .NET usa o padrão): ${list(missingOptional)}`);

  const warnings = [];
  for (const key of ['JWT_SECRET', 'REFRESH_TOKEN_SECRET']) {
    if (present(key) && Buffer.byteLength(String(fromFile[key]), 'utf8') < 32) {
      warnings.push(`${key} tem menos de 32 bytes: o .NET exige ao menos 32 (HS256) e a Api não sobe. Troque por um valor longo.`);
    }
  }
  if (!present('WEBHOOK_ENCRYPTION_KEY')) {
    warnings.push('WEBHOOK_ENCRYPTION_KEY ausente: sem ela os segredos das assinaturas de webhook e da integração com o OE não são lidos.');
  }
  for (const warning of warnings) console.log(`Aviso: ${warning}`);

  if (missingRequired.length) {
    console.error('');
    console.error(`Obrigatórias ausentes no .env: ${list(missingRequired)}. Nada foi gravado.`);
    console.error('Defina-as no .env e rode de novo, ou grave à mão: dotnet user-secrets set <CHAVE> <valor> --project backend-dotnet/src/Techub.BaseInstalada.Api');
    return 2;
  }
  if (options.dryRun) {
    console.log('');
    console.log('Dry-run: nada foi gravado. Rode sem --dry-run para gravar.');
    return 0;
  }

  for (const project of ['api', 'worker']) {
    if (!writeSecrets(ids[project], plan[project])) {
      console.error(`Falha ao gravar os user-secrets do ${project === 'api' ? 'Api' : 'Worker'} (dotnet user-secrets saiu com erro; a saída não é mostrada porque repete valores).`);
      return 1;
    }
  }
  console.log('');
  console.log('Gravado. Confira (só nomes, sem valores): npm run config:conferir');
  console.log('Depois: npm run dev:all. Quando tudo estiver funcionando, o backend/ pode ser apagado.');
  return 0;
}

process.exitCode = main();
