#!/usr/bin/env node
'use strict';
/**
 * scripts/capturar-telas.js
 *
 * Playwright screenshot crawler — Gestão Base Instalada
 *
 * Variáveis de ambiente (lidas de .env.docs ou shell):
 *   BASE_URL      URL do frontend  (padrão: http://localhost:5173)
 *   DOC_USER      Login para autenticação
 *   DOC_PASSWORD  Senha para autenticação
 *   MAX_PAGES     Máx. de telas    (padrão: 300)
 *   MAX_DEPTH     Profundidade BFS (padrão: 6)
 *
 * Saída:
 *   documentacao-gerada/prints/         prints numerados
 *   documentacao-gerada/mapa-telas.json índice JSON
 *   documentacao-gerada/mapa-telas.md   tabela Markdown
 */

const { chromium } = require('@playwright/test');
const fs   = require('fs');
const path = require('path');

// ─── Auto-carrega .env.docs da raiz (antes das constantes) ────────────────────
{
  const envFile = path.join(process.cwd(), '.env.docs');
  if (fs.existsSync(envFile)) {
    fs.readFileSync(envFile, 'utf-8').split(/\r?\n/).forEach(line => {
      const m = line.match(/^\s*([A-Z_][A-Z0-9_]*)\s*=\s*(.+?)\s*$/);
      if (m && !process.env[m[1]]) process.env[m[1]] = m[2].replace(/^["']|["']$/g, '');
    });
    console.log('[env] .env.docs carregado.');
  }
}

// ─── Configuração ─────────────────────────────────────────────────────────────
const BASE_URL   = (process.env.BASE_URL    || 'http://localhost:5173').replace(/\/$/, '');
const DOC_USER   = process.env.DOC_USER     || '';
const DOC_PASS   = process.env.DOC_PASSWORD || '';
const MAX_PAGES  = parseInt(process.env.MAX_PAGES || '300', 10);
const MAX_DEPTH  = parseInt(process.env.MAX_DEPTH || '6',   10);

const ROOT       = process.cwd();
const OUT_DIR    = path.join(ROOT, 'documentacao-gerada');
const PRINTS_DIR = path.join(OUT_DIR, 'prints');
const JSON_OUT   = path.join(OUT_DIR, 'mapa-telas.json');
const MD_OUT     = path.join(OUT_DIR, 'mapa-telas.md');

// ─── Exemplos fixos — tela "Solicitar Acesso" (/register) ─────────────────────
// Preenchidos e printados SEM submeter o formulário.
const EXAMPLE_REGISTER_1 = 'felipe.ferreira'; // Usuário AD de exemplo
const EXAMPLE_REGISTER_2 = 'teste.user';      // Usuário genérico (não existe no AD)

// ─── Rotas conhecidas do projeto (App.tsx) ────────────────────────────────────
const PUBLIC_ROUTES = ['/login', '/register', '/forgot-password'];

const PROTECTED_ROUTES = [
  '/', '/dashboard',
  '/base-instalada', '/base-instalada/geral',
  '/ativos', '/clientes', '/contratos', '/projetos', '/localidades',
  '/eventos-dominio',
  '/cadastros', '/cadastros/fabricantes', '/cadastros/tecnologias',
  '/cadastros/tipos-ativo', '/cadastros/modelos-ativo',
  '/settings/users', '/settings/roles', '/settings/auth', '/settings/bus',
  '/settings/smtp', '/settings/audit', '/settings/security',
  '/aprovacoes/usuarios',
];

// ─── Mapa de labels por rota (nomes dos prints) ───────────────────────────────
const ROUTE_LABEL_MAP = {
  '/':                        'home',
  '/dashboard':               'dashboard',
  '/base-instalada':          'base_instalada',
  '/base-instalada/geral':    'base_instalada_geral',
  '/ativos':                  'ativos',
  '/clientes':                'clientes',
  '/contratos':               'contratos',
  '/projetos':                'projetos',
  '/localidades':             'localidades',
  '/eventos-dominio':         'eventos_dominio',
  '/cadastros':               'cadastros',
  '/cadastros/fabricantes':   'cadastros_fabricantes',
  '/cadastros/tecnologias':   'cadastros_tecnologias',
  '/cadastros/tipos-ativo':   'cadastros_tipos_ativo',
  '/cadastros/modelos-ativo': 'cadastros_modelos_ativo',
  '/settings/users':          'config_usuarios',
  '/settings/roles':          'config_papeis_permissoes',
  '/settings/auth':           'config_autenticacao_ad',
  '/settings/bus':            'config_business_units',
  '/settings/smtp':           'config_email_smtp',
  '/settings/audit':          'config_auditoria',
  '/settings/security':       'config_seguranca',
  '/aprovacoes/usuarios':     'aprovacoes_usuarios',
  '/login':                   'login',
  '/register':                'solicitar_acesso',
  '/forgot-password':         'recuperar_senha',
};

// ─── Páginas de listagem que têm botão "Novo" ─────────────────────────────────
const LIST_PAGES_WITH_NEW = new Set([
  '/ativos',
  '/clientes',
  '/contratos',
  '/projetos',
  '/localidades',
  '/cadastros/fabricantes',
  '/cadastros/tecnologias',
  '/cadastros/tipos-ativo',
  '/cadastros/modelos-ativo',
  '/settings/users',
  '/settings/roles',
  '/settings/bus',
]);

// ─── Padrões destrutivos/transacionais — NUNCA clicar ────────────────────────
const DESTRUCTIVE_RE = /\b(excluir|deletar|remover|apagar|salvar|enviar|confirmar|aprovar|reprovar|cancelar|finalizar|submit|delete|save|confirm|approve|reject)\b/i;

// ─── Extensões estáticas a ignorar ───────────────────────────────────────────
const STATIC_RE = /\.(png|jpe?g|gif|svg|pdf|css|js|jsx|ts|tsx|woff2?|ttf|eot|ico|map|webp|avif)(\?.*)?$/i;

// ─── Seletores de detalhe/dossiê (links explícitos) ──────────────────────────
const DETAIL_LINK_SELS = [
  'a[href*="/dossie"]',
  'a[href*="/detalhe"]',
  'a[href*="/detalhes"]',
  'a[href*="/ver/"]',
  'a[href*="/projeto/"]',
];

// ─── Seletores de botões de detalhe (navigate sem href) ──────────────────────
const SAFE_DETAIL_BTNS = [
  'button[title*="Dossiê"]',
  'button[title*="Dossie"]',
  'button[title*="dossiê"]',
  'button[title="Ver dossiê do ativo"]',
  'button[aria-label*="Dossiê"]',
];

// ─── Estado global ────────────────────────────────────────────────────────────
const visited    = new Set();   // URLs já visitadas
const results    = [];          // Resultados de todas as capturas
const labelCount = {};          // Contador por label-base para unicidade
let   seq        = 0;           // Índice sequencial de prints
let   loggedIn   = false;

// ─── Utilitários ──────────────────────────────────────────────────────────────

function normalize(raw) {
  if (!raw || typeof raw !== 'string') return null;
  try {
    const u = new URL(raw, BASE_URL);
    u.hash = '';
    if (u.pathname !== '/' && u.pathname.endsWith('/'))
      u.pathname = u.pathname.slice(0, -1);
    if (u.origin !== new URL(BASE_URL).origin) return null;
    return u.href;
  } catch { return null; }
}

function isStatic(url)       { return STATIC_RE.test(url); }
function isDestructive(text) { return DESTRUCTIVE_RE.test(text || ''); }

/** Converte texto em slug com underscores (ex: "Base Instalada" → "base_instalada"). */
function slug(s) {
  return (s || 'pagina')
    .toLowerCase()
    .normalize('NFD').replace(/[̀-ͯ]/g, '')
    .replace(/[^a-z0-9]+/g, '_')
    .replace(/^_+|_+$/g, '')
    .slice(0, 60) || 'pagina';
}

/** Retorna label amigável baseado no path da URL. */
function getRouteLabel(url) {
  const pathname = (url || '').replace(BASE_URL, '').split('?')[0].replace(/\/$/, '') || '/';
  if (ROUTE_LABEL_MAP[pathname]) return ROUTE_LABEL_MAP[pathname];
  if (/^\/base-instalada\/projeto\//.test(pathname)) return 'base_instalada_projeto';
  if (/^\/ativos\/\d+\/dossie/.test(pathname))       return 'ativos_dossie';
  if (/^\/contratos\/\d+\/dossie/.test(pathname))    return 'contratos_dossie';
  return slug(pathname.replace(/\//g, '_'));
}

/** Label único: adiciona sufixo numérico se já usado (ex: ativos_dossie → ativos_dossie_2). */
function uniqueLabel(base) {
  if (!labelCount[base]) { labelCount[base] = 1; return base; }
  labelCount[base]++;
  return `${base}_${labelCount[base]}`;
}

/** Retorna path do próximo arquivo de print. */
function nextPath(label) {
  seq++;
  return path.join(PRINTS_DIR, `${String(seq).padStart(3, '0')}_${label}.png`);
}

function addResult(url, title, printPath, status, error = null) {
  results.push({
    url,
    title:  title || '',
    print:  printPath ? path.relative(OUT_DIR, printPath).replace(/\\/g, '/') : '',
    status,
    error:  error || null,
  });
}

function ensureDirs() {
  [OUT_DIR, PRINTS_DIR].forEach(d => fs.mkdirSync(d, { recursive: true }));
}

// ─── Screenshot com lazy-scroll ───────────────────────────────────────────────

async function screenshot(page, label) {
  const filePath = nextPath(label);
  await page.evaluate(async () => {
    await new Promise(resolve => {
      let y = 0;
      const id = setInterval(() => {
        window.scrollBy(0, 400);
        y += 400;
        if (y >= document.body.scrollHeight) {
          clearInterval(id);
          window.scrollTo(0, 0);
          resolve();
        }
      }, 60);
    });
  }).catch(() => {});
  await page.waitForTimeout(400);
  await page.screenshot({ path: filePath, fullPage: true }).catch(() => {});
  console.log(`  📸  ${path.relative(ROOT, filePath)}`);
  return filePath;
}

// ─── Login ────────────────────────────────────────────────────────────────────

async function login(page) {
  if (!DOC_USER) { console.log('[login] DOC_USER não definido — pulando login.'); return; }
  console.log(`[login] Autenticando como "${DOC_USER}"...`);

  await page.goto(`${BASE_URL}/login`, { waitUntil: 'domcontentloaded', timeout: 30_000 });
  await page.waitForLoadState('networkidle', { timeout: 8000 }).catch(() => {});
  await page.waitForTimeout(1000);

  // Login.tsx usa input[type="text"] sem atributo name (placeholder "Ex: teste.user")
  const userSels = [
    'input[type="email"]', 'input[name="email"]', 'input[name="usuario"]',
    'input[name="user"]', 'input[name="username"]', 'input[name="login"]',
    'input[placeholder*="user"]', 'input[placeholder*="User"]',
    'input[placeholder*="login"]', 'input[placeholder*="Login"]',
    'form input[type="text"]', 'input[type="text"]',
  ];
  let filledUser = false;
  for (const s of userSels) {
    if (await page.locator(s).count() > 0) {
      await page.fill(s, DOC_USER); filledUser = true;
      console.log(`[login]   campo usuário: ${s}`); break;
    }
  }

  const passSels = ['input[type="password"]', 'input[name="password"]', 'input[name="senha"]'];
  let filledPass = false;
  for (const s of passSels) {
    if (await page.locator(s).count() > 0) {
      await page.fill(s, DOC_PASS); filledPass = true;
      console.log(`[login]   campo senha: ${s}`); break;
    }
  }

  if (!filledUser || !filledPass) {
    throw new Error(
      `[login] Campos não encontrados em ${BASE_URL}/login. ` +
      `Usuário: ${filledUser} | Senha: ${filledPass}`,
    );
  }

  const btnSels = [
    'button[type="submit"]', 'button:has-text("Entrar")', 'button:has-text("Login")',
    'button:has-text("Acessar")', 'button:has-text("Sign in")', 'button:has-text("Log in")',
  ];
  for (const s of btnSels) {
    if (await page.locator(s).count() > 0) {
      console.log(`[login]   botão: ${s}`);
      await Promise.all([
        page.waitForNavigation({ timeout: 20_000, waitUntil: 'domcontentloaded' }).catch(() => {}),
        page.click(s),
      ]);
      break;
    }
  }

  await page.waitForTimeout(2000);
  loggedIn = !page.url().includes('/login');
  if (loggedIn) {
    console.log(`[login] ✓ Sucesso → ${page.url()}`);
  } else {
    throw new Error(
      `[login] Credenciais inválidas para "${DOC_USER}". ` +
      'Verifique DOC_USER e DOC_PASSWORD no .env.docs.',
    );
  }
}

// ─── Fase 0: Exemplos na tela "Solicitar Acesso" (/register) ──────────────────
// Para cada usuário: Print A (campo preenchido) + Print B (resultado AD).
// Para "teste.user" (não existe no AD): também Print C (formulário manual).

async function captureExampleForms(page) {
  console.log('\n── Fase 0: Screenshots de exemplo ─────────────────');

  // Register.tsx: input[type="text"] placeholder="Ex: teste.user" (sem name)
  const FIELD_SEL  = 'input[placeholder*="teste.user"], form input[type="text"], input[type="text"]';
  const BTN_AD_SEL = 'button:has-text("Consultar Dados no AD"), button:has-text("Consultar"), form button[type="submit"]';
  const BTN_MAN_SEL= 'button:has-text("Solicitar Cadastro Manual"), button:has-text("Cadastro Manual")';

  for (const exampleUser of [EXAMPLE_REGISTER_1, EXAMPLE_REGISTER_2]) {
    console.log(`\n  Usuário de exemplo: "${exampleUser}"`);

    // Navega fresh para garantir estado limpo
    await page.goto(`${BASE_URL}/register`, { waitUntil: 'domcontentloaded', timeout: 20_000 });
    await page.waitForLoadState('networkidle', { timeout: 8000 }).catch(() => {});
    await page.waitForTimeout(800);

    const field = page.locator(FIELD_SEL).first();
    if (await field.count() === 0) {
      throw new Error(`Campo de login não encontrado em ${BASE_URL}/register. Sistema rodando?`);
    }

    // Print A — campo preenchido antes de consultar
    await field.fill(exampleUser);
    await page.waitForTimeout(500);
    const lA = `solicitar_acesso_login_${slug(exampleUser)}`;
    const pA = await screenshot(page, lA);
    addResult(`${BASE_URL}/register#${slug(exampleUser)}_preenchido`, `Solicitar Acesso — Login: ${exampleUser}`, pA, 'ok');
    console.log('  ✓ Print A: campo preenchido');

    // Clica "Consultar Dados no AD"
    const btnAD = page.locator(BTN_AD_SEL).first();
    if (await btnAD.count() > 0) {
      console.log('  ↗ Clicando "Consultar Dados no AD"...');
      await btnAD.click();
      await page.waitForLoadState('networkidle', { timeout: 15_000 }).catch(() => {});
      await page.waitForTimeout(1500);
    }

    // Print B — resultado da consulta AD
    const lB = `solicitar_acesso_resultado_ad_${slug(exampleUser)}`;
    const pB = await screenshot(page, lB);
    addResult(`${BASE_URL}/register#${slug(exampleUser)}_resultado_ad`, `Solicitar Acesso — Resultado AD: ${exampleUser}`, pB, 'ok');
    console.log('  ✓ Print B: resultado AD');

    // Para "teste.user" (não existe no AD): botão "Solicitar Cadastro Manual" fica visível
    if (exampleUser === EXAMPLE_REGISTER_2) {
      const btnMan = page.locator(BTN_MAN_SEL).first();
      if (await btnMan.count() > 0) {
        console.log('  ↗ Clicando "Solicitar Cadastro Manual"...');
        await btnMan.click();
        await page.waitForLoadState('networkidle', { timeout: 10_000 }).catch(() => {});
        await page.waitForTimeout(1200);
        const lC = 'solicitar_acesso_cadastro_manual_formulario';
        const pC = await screenshot(page, lC);
        addResult(`${BASE_URL}/register#cadastro_manual`, 'Solicitar Acesso — Formulário Cadastro Manual', pC, 'ok');
        console.log('  ✓ Print C: formulário cadastro manual');
      } else {
        console.warn('  ! Botão "Solicitar Cadastro Manual" não encontrado — possivelmente usuário existe no AD.');
      }
    }
  }
}

// ─── Expandir menus colapsados (CADASTROS / CONFIGURAÇÕES na sidebar) ─────────

async function expandMenus(page) {
  const btns = await page.$$('button[aria-expanded="false"]').catch(() => []);
  for (const btn of btns) {
    const text = (await btn.textContent().catch(() => '')).trim();
    if (isDestructive(text)) continue;
    await btn.click().catch(() => {});
    await page.waitForTimeout(300);
  }
}

// ─── Capturar formulário "Novo" nas páginas de listagem ───────────────────────

async function captureNewButton(page, currentUrl) {
  const pathname = currentUrl.replace(BASE_URL, '').split('?')[0].replace(/\/$/, '') || '/';
  if (!LIST_PAGES_WITH_NEW.has(pathname)) return;

  const btnSel = [
    'button:has-text("+ Novo")',
    'button:has-text("Novo")',
    'button:has-text("Adicionar")',
    'button:has-text("New")',
    'a:has-text("+ Novo")',
    'a:has-text("Novo")',
  ].join(', ');

  const btn = page.locator(btnSel).first();
  if (await btn.count() === 0) return;

  const btnText = (await btn.textContent().catch(() => '')).trim();
  if (isDestructive(btnText)) return;

  const baseLabel = getRouteLabel(currentUrl);
  console.log(`  ➕ Abrindo formulário: "${btnText}"...`);

  await btn.click();
  await page.waitForLoadState('networkidle', { timeout: 8000 }).catch(() => {});
  await page.waitForTimeout(800);

  const label = `${baseLabel}_novo`;
  const p     = await screenshot(page, label);
  addResult(`${currentUrl}#novo`, `${baseLabel} — Novo`, p, 'ok');
  console.log(`  ✓ Formulário novo: ${label}`);

  // Fecha com Escape (não clica em "Cancelar" — está na lista destrutiva)
  await page.keyboard.press('Escape').catch(() => {});
  await page.waitForTimeout(500);
}

// ─── Capturar cada aba da página ──────────────────────────────────────────────

async function captureTabs(page, baseUrl, baseLabel) {
  const tabs = await page.$$('[role="tab"]').catch(() => []);
  if (tabs.length === 0) return;

  for (const tab of tabs) {
    if (results.length >= MAX_PAGES) break;
    const text     = (await tab.textContent().catch(() => '')).trim();
    const selected = await tab.getAttribute('aria-selected').catch(() => null);
    if (!text || selected === 'true' || isDestructive(text)) continue;

    await tab.click().catch(() => {});
    await page.waitForLoadState('networkidle', { timeout: 5000 }).catch(() => {});
    await page.waitForTimeout(500);

    const tabSlug = slug(text);
    const label   = `${baseLabel}_aba_${tabSlug}`;
    const p       = await screenshot(page, label);
    addResult(`${baseUrl}#aba_${tabSlug}`, `${baseLabel} — ${text}`, p, 'ok');
  }
}

// ─── Coletar links internos ───────────────────────────────────────────────────

async function collectLinks(page) {
  const hrefs = await page.$$eval(
    'a[href]',
    els => els.map(a => a.getAttribute('href')).filter(Boolean),
  ).catch(() => []);
  return [...new Set(hrefs.map(h => normalize(h)).filter(u => u && !isStatic(u)))];
}

// ─── Coletar URLs de detalhe (links e botões navigate()) ─────────────────────

async function collectDetailUrls(page) {
  const urls = [];

  for (const sel of DETAIL_LINK_SELS) {
    const els = await page.$$(sel).catch(() => []);
    for (const el of els.slice(0, 3)) {
      const h = normalize(await el.getAttribute('href').catch(() => ''));
      if (h && !visited.has(h)) urls.push(h);
    }
  }

  for (const sel of SAFE_DETAIL_BTNS) {
    if (results.length >= MAX_PAGES) break;
    const btns = await page.$$(sel).catch(() => []);
    for (const btn of btns.slice(0, 2)) {
      if (results.length >= MAX_PAGES) break;
      const beforeUrl = normalize(page.url());
      await btn.click().catch(() => {});
      await page.waitForTimeout(1200);
      await page.waitForLoadState('networkidle', { timeout: 6000 }).catch(() => {});
      const afterUrl = normalize(page.url());
      if (afterUrl && afterUrl !== beforeUrl && !visited.has(afterUrl) && !isStatic(afterUrl)) {
        console.log(`  ↗ Detalhe via botão: ${afterUrl}`);
        urls.push(afterUrl);
      }
      await page.goBack({ waitUntil: 'domcontentloaded', timeout: 15_000 }).catch(() => {});
      await page.waitForLoadState('networkidle', { timeout: 6000 }).catch(() => {});
      await page.waitForTimeout(600);
    }
  }

  return [...new Set(urls)];
}

// ─── Fase extra: Base Instalada — projetos, ativos e timeline de ciclos ────────
//
// Fluxo por projeto:
//   1. Print da página do projeto
//   2. Para cada ativo: clica "Ver N ciclo(s)" → print com ciclos expandidos
//   3. Para cada ciclo: clica Clock (title="Ver histórico") → print com timeline

async function captureBaseInstaladaDeep(page) {
  console.log('\n── Fase extra: Base Instalada — projetos ───────────');

  await page.goto(`${BASE_URL}/base-instalada`, { waitUntil: 'domcontentloaded', timeout: 20_000 });
  await page.waitForLoadState('networkidle', { timeout: 8000 }).catch(() => {});
  await page.waitForTimeout(1000);

  const projectHrefs = await page.$$eval(
    'a[href*="/base-instalada/projeto/"]',
    els => [...new Set(els.map(a => a.getAttribute('href')).filter(Boolean))],
  ).catch(() => []);

  if (projectHrefs.length === 0) {
    console.log('  ! Nenhum link de projeto encontrado.');
    return;
  }
  console.log(`  ${projectHrefs.length} projeto(s) encontrado(s).`);

  for (const href of projectHrefs.slice(0, 5)) {
    if (results.length >= MAX_PAGES) break;

    const projectUrl = normalize(href);
    if (!projectUrl) continue;

    await page.goto(projectUrl, { waitUntil: 'domcontentloaded', timeout: 20_000 });
    await page.waitForLoadState('networkidle', { timeout: 8000 }).catch(() => {});
    await page.waitForTimeout(1000);

    // Nome do projeto (h1/h2 ou fallback)
    const projectName = await page.$$eval(
      'h1, h2, h3',
      els => els.map(e => e.textContent?.trim()).find(t => t && t.length > 2 && t.length < 80),
    ).catch(() => null) || 'projeto';

    const projectLabel = uniqueLabel(`base_instalada_${slug(projectName)}`);

    // Print 1 — visão geral do projeto
    const p1 = await screenshot(page, projectLabel);
    addResult(projectUrl, `Base Instalada — ${projectName}`, p1, 'ok');
    if (!visited.has(projectUrl)) visited.add(projectUrl);
    console.log(`  ✓ Projeto: ${projectLabel}`);

    // Expandir ativos (botão "Ver N ciclo(s)" na coluna de ações)
    // BaseInstaladaProjeto.tsx: button text = "Ver N ciclo(s)" ou "Ocultar"
    const ativoExpandBtns = await page.$$('button').catch(() => []);
    const filteredExpand  = [];
    for (const btn of ativoExpandBtns) {
      const text = (await btn.textContent().catch(() => '')).trim();
      if (/^Ver \d+ ciclo/.test(text)) filteredExpand.push({ btn, text });
    }

    console.log(`  ${filteredExpand.length} ativo(s) com ciclos encontrado(s).`);

    for (const { btn, text } of filteredExpand.slice(0, 3)) {
      if (results.length >= MAX_PAGES) break;

      console.log(`    → Expandindo ativo: "${text}"`);
      await btn.click().catch(() => {});
      await page.waitForTimeout(800);

      // Print 2 — ativo expandido mostrando ciclos
      const ativoLabel = uniqueLabel(`${projectLabel}_ativos_expandidos`);
      const p2 = await screenshot(page, ativoLabel);
      addResult(`${projectUrl}#ativos`, `${projectName} — Ativos expandidos`, p2, 'ok');

      // Clica em "Ver histórico" (Clock button) para cada ciclo visível
      // BaseInstaladaProjeto.tsx: button[title="Ver histórico"] → toggleTimeline
      const histBtns = await page.$$('button[title="Ver histórico"]').catch(() => []);
      console.log(`    ${histBtns.length} botão(ões) "Ver histórico" encontrado(s).`);

      for (const histBtn of histBtns.slice(0, 2)) {
        if (results.length >= MAX_PAGES) break;

        await histBtn.click().catch(() => {});
        // Aguarda API timeline carregar
        await page.waitForLoadState('networkidle', { timeout: 12_000 }).catch(() => {});
        await page.waitForTimeout(1200);

        const timelineLabel = uniqueLabel(`${projectLabel}_ciclo_timeline`);
        const p3 = await screenshot(page, timelineLabel);
        addResult(`${projectUrl}#timeline`, `${projectName} — Timeline do Ciclo`, p3, 'ok');
        console.log(`    ✓ Timeline: ${timelineLabel}`);

        // Fecha a timeline antes do próximo ciclo
        const closeBtns = await page.$$('button[title="Ocultar histórico"]').catch(() => []);
        if (closeBtns.length > 0) await closeBtns[0].click().catch(() => {});
        await page.waitForTimeout(400);
      }

      // Recolhe o ativo antes do próximo
      const collapseBtn = await page.$('button:has-text("Ocultar")').catch(() => null);
      if (collapseBtn) await collapseBtn.click().catch(() => {});
      await page.waitForTimeout(300);
    }
  }
}

// ─── Visitar uma URL (BFS core) ───────────────────────────────────────────────

async function visit(page, url, depth, queue) {
  if (visited.has(url))            return;
  if (results.length >= MAX_PAGES) return;
  if (depth > MAX_DEPTH)           return;
  if (isStatic(url))               return;

  visited.add(url);

  const routeLabel = uniqueLabel(getRouteLabel(url));
  console.log(`\n[${results.length + 1}/${MAX_PAGES}] depth=${depth}  ${url}`);

  try {
    await page.goto(url, { waitUntil: 'domcontentloaded', timeout: 30_000 });
    await page.waitForLoadState('networkidle', { timeout: 8000 }).catch(() => {});
    await page.waitForTimeout(700);

    // Detecta redirecionamento para login (sessão expirou)
    if (page.url().includes('/login') && !url.includes('/login')) {
      console.warn('  ↩ Redirecionado para /login — reautenticando...');
      await login(page); // já lança erro se falhar
      await page.goto(url, { waitUntil: 'domcontentloaded', timeout: 30_000 });
      await page.waitForLoadState('networkidle', { timeout: 8000 }).catch(() => {});
      await page.waitForTimeout(700);
    }

    await expandMenus(page);

    const pageTitle = await page.title().catch(() => routeLabel);
    const p         = await screenshot(page, routeLabel);
    addResult(url, pageTitle, p, 'ok');

    // Captura abas (ex.: Dossiê tem "Ciclo Atual", "Histórico", "Vínculos"...)
    await captureTabs(page, url, routeLabel);

    // Coleta links para BFS (antes de modificar estado da página)
    const links   = await collectLinks(page);
    const details = await collectDetailUrls(page);
    const newUrls = [...new Set([...links, ...details])].filter(u => !visited.has(u) && !isStatic(u));
    for (const newUrl of newUrls) queue.push({ url: newUrl, depth: depth + 1 });

    // Abre e captura formulário "Novo" (por último — pode abrir modal)
    await captureNewButton(page, url);

  } catch (err) {
    const msg = err.message?.slice(0, 200) || String(err);
    console.error(`\n[ERRO FATAL] ${url}\n  ${msg.slice(0, 120)}`);
    addResult(url, routeLabel, null, 'error', msg);
    throw err; // para o script no primeiro erro
  }
}

// ─── Salvar resultados (JSON + Markdown) ─────────────────────────────────────

function saveResults() {
  fs.writeFileSync(JSON_OUT, JSON.stringify(results, null, 2), 'utf-8');

  const ok  = results.filter(r => r.status === 'ok').length;
  const err = results.filter(r => r.status === 'error').length;
  const esc = s => (s || '').replace(/\|/g, '\\|').replace(/\n/g, ' ');

  const rows = results.map((r, i) => {
    const route = esc(r.url.replace(BASE_URL, '') || '/');
    const title = esc(r.title);
    const link  = r.print ? `[📷](${r.print})` : '—';
    const st    = r.status === 'ok' ? '✅' : '❌';
    return `| ${i + 1} | ${st} | \`${route}\` | ${title} | ${link} |`;
  }).join('\n');

  const md = [
    '# Mapa de Telas — Gestão Base Instalada',
    '',
    '> Gerado por `scripts/capturar-telas.js`',
    `> **Data:** ${new Date().toLocaleString('pt-BR')}`,
    `> **BASE_URL:** ${BASE_URL}`,
    `> **Total:** ${results.length} | ✅ ${ok} capturadas | ❌ ${err} erros`,
    '',
    '| # | Status | Rota | Título | Print |',
    '|---|--------|------|--------|-------|',
    rows,
    '',
  ].join('\n');

  fs.writeFileSync(MD_OUT, md, 'utf-8');
  console.log(`\n  [JSON] ${JSON_OUT}`);
  console.log(`  [MD]   ${MD_OUT}`);
  console.log(`  [IMG]  ${PRINTS_DIR}  (${ok} prints)`);
}

// ─── Main ─────────────────────────────────────────────────────────────────────

(async () => {
  ensureDirs();

  const line = '═'.repeat(50);
  console.log(line);
  console.log('  Captura de Telas — Gestão Base Instalada');
  console.log(line);
  console.log(`  BASE_URL   ${BASE_URL}`);
  console.log(`  DOC_USER   ${DOC_USER || '(não definido)'}`);
  console.log(`  MAX_PAGES  ${MAX_PAGES}  |  MAX_DEPTH  ${MAX_DEPTH}`);
  console.log(`  OUTPUT     ${OUT_DIR}`);
  console.log(line + '\n');

  const browser = await chromium.launch({
    headless: true,
    args: ['--no-sandbox', '--disable-dev-shm-usage'],
  });
  const ctx = await browser.newContext({
    viewport:          { width: 1440, height: 900 },
    locale:            'pt-BR',
    ignoreHTTPSErrors: true,
    acceptDownloads:   false,
  });
  const page = await ctx.newPage();
  page.on('download', d => d.cancel().catch(() => {}));

  // ── Fase 0: Exemplos na tela "Solicitar Acesso" (sem login real) ───────────
  await captureExampleForms(page);

  // ── Fase 1: Login real com DOC_USER / DOC_PASSWORD ─────────────────────────
  console.log('\n── Fase 1: Login ───────────────────────────────────');
  await login(page);

  // ── Fase 2: Seed da fila com rotas conhecidas ──────────────────────────────
  console.log('\n── Fase 2: Rotas conhecidas ────────────────────────');
  const queue = [];
  for (const r of [...PUBLIC_ROUTES, ...PROTECTED_ROUTES]) {
    const u = normalize(r);
    if (u && !visited.has(u)) queue.push({ url: u, depth: 0 });
  }
  console.log(`  ${queue.length} rotas na fila inicial.`);

  // ── Fase 3: BFS por todas as telas ────────────────────────────────────────
  console.log('\n── Fase 3: BFS ─────────────────────────────────────');
  while (queue.length > 0 && results.length < MAX_PAGES) {
    const { url, depth } = queue.shift();
    await visit(page, url, depth, queue);
  }

  // ── Fase 4: Base Instalada — projetos, ativos e timelines ─────────────────
  await captureBaseInstaladaDeep(page);

  await browser.close();
  saveResults();

  const ok  = results.filter(r => r.status === 'ok').length;
  const err = results.filter(r => r.status === 'error').length;
  console.log('\n' + line);
  console.log(`  ✓ ${ok} telas capturadas${err ? `   ✗ ${err} erro(s)` : ''}`);
  console.log(line);

  process.exit(err > 0 ? 1 : 0);
})().catch(err => {
  console.error('\n══════════════════════════════════════════════════');
  console.error(' SCRIPT INTERROMPIDO NO PRIMEIRO ERRO');
  console.error('══════════════════════════════════════════════════');
  console.error(` Motivo: ${err.message?.slice(0, 200) || err}`);
  if (results.length > 0) {
    console.error(` Salvando ${results.length} resultado(s) parciais...`);
    try { saveResults(); } catch (_) {}
  }
  console.error('══════════════════════════════════════════════════');
  process.exit(1);
});
