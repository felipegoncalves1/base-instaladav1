/**
 * Testes de guarda: varrem o código-fonte e reprovam o que sai do padrão, sem
 * depender de revisão manual. Exceções só com motivo, em listas que só diminuem.
 */
import { describe, expect, it } from 'vitest';
import legacyApi from '../../eslint.legacy-api.json';

const sources = import.meta.glob(['../**/*.{ts,tsx}', '!../tests/**', '!../**/__tests__/**', '!../**/*.test.{ts,tsx}'], {
  query: '?raw',
  import: 'default',
  eager: true,
}) as Record<string, string>;

/** "../pages/Clientes.tsx" → "src/pages/Clientes.tsx" */
const files = Object.entries(sources).map(([key, text]) => ({ path: key.replace(/^\.\.\//, 'src/'), text }));

const IMPORTS_API = /from\s+['"](?:\.{1,2}\/)+(?:.*\/)?services\/api['"]|from\s+['"]axios['"]/;
const isApiLayer = (path: string) =>
  path.startsWith('src/services/') || /Service\.ts$/.test(path) || path === 'src/context/AuthContext.tsx';

describe('camada de services', () => {
  it('a varredura encontrou o código-fonte', () => {
    expect(files.length).toBeGreaterThan(50);
  });

  it('telas e componentes não chamam a API direto (fora da lista de pendências)', () => {
    const offenders = files
      .filter(f => !isApiLayer(f.path) && !legacyApi.files.includes(f.path) && IMPORTS_API.test(f.text))
      .map(f => f.path);
    expect(offenders, 'mova a chamada para um service em src/services').toEqual([]);
  });

  it('a lista de pendências só diminui: arquivo que já não chama a API sai dela', () => {
    const resolved = legacyApi.files.filter(path => {
      const file = files.find(f => f.path === path);
      return !file || !IMPORTS_API.test(file.text);
    });
    expect(resolved, 'tire estes arquivos de eslint.legacy-api.json').toEqual([]);
  });
});

describe('cores do tema', () => {
  /** Cor fixa só onde o resultado não pode acompanhar o tema (com o motivo). */
  const FIXED_COLOR_EXCEPTIONS: Record<string, string> = {
    'src/components/profile/PreferencesDialog.tsx': 'miniaturas mostram o resultado independentemente do tema atual',
    'src/layouts/AuthenticatedLayout.tsx': 'marca TECHUB sobre o menu: branco fixo (bg-white é a superfície, que escurece)',
  };

  it('sem cor hexadecimal em className (use os tokens: slate-*, bg-white, *-fg/bg/border, bg-ink)', () => {
    const offenders = files
      .filter(f => !FIXED_COLOR_EXCEPTIONS[f.path])
      .filter(f => /\b(?:bg|text|border|fill|stroke|ring|from|to|via|outline|shadow)-\[#[0-9a-fA-F]{3,8}\]/.test(f.text))
      .map(f => f.path);
    expect(offenders).toEqual([]);
  });
});

describe('padrões de interação', () => {
  it('sem window.confirm/alert (use ConfirmDialog e notify)', () => {
    const offenders = files.filter(f => /window\.(confirm|alert)\(|(^|[^.\w])alert\(/.test(f.text)).map(f => f.path);
    expect(offenders).toEqual([]);
  });

  it('só o Toast fala com o sonner (o resto usa notify)', () => {
    const offenders = files
      .filter(f => f.path !== 'src/components/ui/Toast.tsx' && /from\s+['"]sonner['"]/.test(f.text))
      .map(f => f.path);
    expect(offenders).toEqual([]);
  });

  it('recusa da API em formulário vai para os campos (applyApiErrors), não só para o erro geral', () => {
    const offenders = files
      .filter(f => /setError\(\s*'root',\s*\{\s*message:\s*(?:apiErrorMessage\(|apiError\(|err\?\.response)/.test(f.text))
      .map(f => f.path);
    expect(offenders).toEqual([]);
  });
});
